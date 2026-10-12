using System.Diagnostics;
using System.Reflection;
using System.Runtime;
using System.Security.Cryptography;
using System.Text;

namespace XenoUI.PreviewServer;

/// <summary>
/// Compile → load → discover → render → unload, for the previews declared in
/// the edited document. Identical inputs return the previous images untouched.
/// </summary>
internal sealed class PreviewService : IDisposable
{
    /// <summary>A preview that takes longer is assumed stuck (infinite loop).</summary>
    private static readonly TimeSpan RenderTimeout = TimeSpan.FromSeconds(10);

    private readonly PreviewCompiler _compiler;
    private readonly RuntimeLocator _locator;
    private RuntimeLoadContext? _runtimeContext;
    private readonly string _outDir;
    private readonly Dictionary<string, string> _images = new(StringComparer.Ordinal);
    private string? _lastHash, _lastFile;
    private float _lastScale;
    private PreviewResponse? _lastResponse;
    private bool _keepImages;
    private int _sequence;

    public PreviewService(string outDir)
    {
        _outDir = outDir;
        Directory.CreateDirectory(_outDir);
        _compiler = new PreviewCompiler();
        _locator = new RuntimeLocator(_compiler);
    }

    public PreviewResponse Handle(PreviewRequest request)
    {
        if (string.IsNullOrEmpty(request.File) || !Path.IsPathFullyQualified(request.File))
            return new PreviewResponse { Id = request.Id, Status = "error", Message = "An absolute file path is required." };
        if (!request.File.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            return new PreviewResponse { Id = request.Id, Status = "not-xeno", Message = "Not a C# document." };

        var project = XenoProject.Locate(request.File);
        if (project == null)
            return new PreviewResponse { Id = request.Id, Status = "not-xeno",
                Message = "This document does not belong to a Xeno.SDK project." };

        var compileClock = Stopwatch.StartNew();
        CompiledProject compiled;
        RuntimeLoadContext runtime;
        string? previous = _lastFile == request.File && _lastScale == request.Scale ? _lastHash : null;
        try
        {
            runtime = Runtime(project);
            compiled = _compiler.Compile(project, runtime.Runtime, request.File, request.Text, previous);
        }
        catch (Exception error)
        {
            return new PreviewResponse { Id = request.Id, Status = "error", Project = project.Path, Message = error.Message };
        }
        compileClock.Stop();

        if (!compiled.Success)
            return new PreviewResponse
            {
                Id = request.Id, Status = "compile-error", Project = project.Path,
                Runtime = runtime.Runtime.Description, Message = runtime.Runtime.Warning,
                Diagnostics = compiled.Diagnostics, CompileMilliseconds = compileClock.ElapsedMilliseconds,
                // Keep showing the last good images, as Android Studio does.
                Previews = _lastResponse?.Project == project.Path ? _lastResponse.Previews : [],
            };

        if (compiled.Unchanged && _lastResponse != null)
            return _lastResponse with { Id = request.Id, Status = "unchanged", CompileMilliseconds = compileClock.ElapsedMilliseconds };

        var renderClock = Stopwatch.StartNew();
        var previews = RenderAll(runtime, compiled, request.Scale);
        renderClock.Stop();

        var response = new PreviewResponse
        {
            Id = request.Id,
            Status = previews.Count == 0 ? "no-previews" : "ok",
            Project = project.Path,
            Runtime = runtime.Runtime.Description,
            Previews = previews,
            CompileMilliseconds = compileClock.ElapsedMilliseconds,
            RenderMilliseconds = renderClock.ElapsedMilliseconds,
            Message = previews.Count == 0
                ? "Add [Preview] to a static method returning XenoComponent, or to a XenoPage."
                : runtime.Runtime.Warning,
        };
        (_lastHash, _lastFile, _lastScale) = (compiled.Hash, request.File, request.Scale);
        _lastResponse = response;
        return response;
    }

    /// <summary>
    /// The runtime context is kept while its identity is unchanged (warm JIT); a new
    /// framework state or package version replaces and unloads it.
    /// </summary>
    private RuntimeLoadContext Runtime(XenoProject project)
    {
        var runtime = _locator.Resolve(project);
        if (_runtimeContext?.Runtime.Identity == runtime.Identity) return _runtimeContext;
        _runtimeContext?.Unload();
        _runtimeContext = null;
        _lastResponse = null; // previews of another runtime are not comparable
        return _runtimeContext = new RuntimeLoadContext(runtime);
    }

    private List<PreviewResult> RenderAll(RuntimeLoadContext runtime, CompiledProject compiled, float scale)
    {
        var results = new List<PreviewResult>();
        var context = new PreviewLoadContext(runtime);
        try
        {
            using (var image = new MemoryStream(compiled.Image, writable: false))
            {
                var assembly = context.LoadFromStream(image);
                foreach (var type in SafeTypes(assembly).Where(t => compiled.DocumentTypes.Contains(t.FullName ?? "")))
                foreach (var entry in runtime.Bridge.Discover(type))
                    results.Add(RenderOne(runtime.Bridge, entry, assembly, scale));
            }
        }
        finally
        {
            context.Unload();
        }
        Trim();
        TrackUnloaded(context);
        return results;
    }

    /// <summary>Contexts kept alive by previewed code (timers, pending requests) beyond which we restart.</summary>
    private const int MaxLeakedContexts = 20;
    private readonly List<WeakReference> _unloaded = new();

    /// <summary>
    /// True once too many unloaded preview contexts are still alive: the caller exits
    /// after answering and the extension starts a fresh server on the next change.
    /// </summary>
    public bool ShouldRecycle { get; private set; }

    private void TrackUnloaded(PreviewLoadContext context)
    {
        _unloaded.Add(new WeakReference(context));
        _unloaded.RemoveAll(reference => !reference.IsAlive);
        if (_unloaded.Count > MaxLeakedContexts)
        {
            Console.Error.WriteLine($"{_unloaded.Count} preview contexts could not be unloaded; recycling the server.");
            ShouldRecycle = true;
        }
    }

    private PreviewResult RenderOne(RendererBridge bridge, PreviewEntryInfo entry, Assembly assembly, float scale)
    {
        PreviewImageInfo? image = null;
        Exception? failure = null;
        var worker = new Thread(() =>
        {
            try { image = bridge.Render(entry, assembly, scale); }
            catch (Exception error) { failure = error is TargetInvocationException { InnerException: { } inner } ? inner : error; }
        }, 16 * 1024 * 1024)
        {
            IsBackground = true,
            Name = "Preview " + entry.Name,
        };
        worker.Start();
        if (!worker.Join(RenderTimeout))
        {
            // A thread cannot be aborted: report, then let the extension restart us.
            Console.Error.WriteLine($"Preview {entry.Key} did not finish in {RenderTimeout.TotalSeconds}s; exiting.");
            Console.Error.Flush();
            Environment.Exit(3);
        }

        if (failure != null || image == null)
            return new PreviewResult { Key = entry.Key, Name = entry.Name, Group = entry.Group,
                Error = $"{failure?.GetType().Name}: {failure?.Message}" };
        var result = new PreviewResult
        {
            Key = entry.Key,
            Name = entry.Name,
            Group = entry.Group,
            Width = image.Width,
            Height = image.Height,
            PixelWidth = image.PixelWidth,
            PixelHeight = image.PixelHeight,
            RenderMilliseconds = (long)image.Elapsed.TotalMilliseconds,
            Error = image.Error == null ? null : $"{image.Error.GetType().Name}: {image.Error.Message}",
            Hint = image.Hint,
        };
        if (image.Png == null) return result;
        return result with { Image = Store(entry.Key, image.Png) };
    }

    /// <summary>
    /// A new file per change: WPF caches images by URI. The previous file of the
    /// same preview is deleted, so the folder holds one PNG per visible preview.
    /// </summary>
    private string Store(string key, byte[] png)
    {
        string stem = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(key)))[..12];
        string path = Path.Combine(_outDir, $"{stem}-{++_sequence}.png");
        File.WriteAllBytes(path, png);
        if (_images.TryGetValue(key, out var previous) && previous != path)
            TryDelete(previous);
        _images[key] = path;
        return path;
    }

    private static IEnumerable<Type> SafeTypes(Assembly assembly)
    {
        try { return assembly.GetTypes(); }
        catch (ReflectionTypeLoadException error) { return error.Types.OfType<Type>(); }
    }

    /// <summary>Collects the unloaded context and returns memory to the OS between renders.</summary>
    private static void Trim()
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    public void KeepImages() => _keepImages = true;

    public void Dispose()
    {
        if (_keepImages) return;
        try { Directory.Delete(_outDir, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
