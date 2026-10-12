using System.Diagnostics;
using System.Reflection;
using System.Runtime;
using System.Security.Cryptography;
using System.Text;
using XenoUI.Core.Preview;

namespace XenoUI.PreviewServer;

/// <summary>
/// Compile → load → discover → render → unload, for the previews declared in
/// the edited document. Identical inputs return the previous images untouched.
/// </summary>
internal sealed class PreviewService : IDisposable
{
    /// <summary>A preview that takes longer is assumed stuck (infinite loop).</summary>
    private static readonly TimeSpan RenderTimeout = TimeSpan.FromSeconds(10);

    private readonly PreviewCompiler _compiler = new();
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
        string? previous = _lastFile == request.File && _lastScale == request.Scale ? _lastHash : null;
        try { compiled = _compiler.Compile(project, request.File, request.Text, previous); }
        catch (Exception error)
        {
            return new PreviewResponse { Id = request.Id, Status = "error", Project = project.Path, Message = error.Message };
        }
        compileClock.Stop();

        if (!compiled.Success)
            return new PreviewResponse
            {
                Id = request.Id, Status = "compile-error", Project = project.Path,
                Diagnostics = compiled.Diagnostics, CompileMilliseconds = compileClock.ElapsedMilliseconds,
                // Keep showing the last good images, as Android Studio does.
                Previews = _lastResponse?.Project == project.Path ? _lastResponse.Previews : [],
            };

        if (compiled.Unchanged && _lastResponse != null)
            return _lastResponse with { Id = request.Id, Status = "unchanged", CompileMilliseconds = compileClock.ElapsedMilliseconds };

        var renderClock = Stopwatch.StartNew();
        var previews = RenderAll(compiled, request.Scale);
        renderClock.Stop();

        var response = new PreviewResponse
        {
            Id = request.Id,
            Status = previews.Count == 0 ? "no-previews" : "ok",
            Project = project.Path,
            Previews = previews,
            CompileMilliseconds = compileClock.ElapsedMilliseconds,
            RenderMilliseconds = renderClock.ElapsedMilliseconds,
            Message = previews.Count == 0 ? "Add [Preview] to a static method returning XenoComponent, or to a XenoPage." : null,
        };
        (_lastHash, _lastFile, _lastScale) = (compiled.Hash, request.File, request.Scale);
        _lastResponse = response;
        return response;
    }

    private List<PreviewResult> RenderAll(CompiledProject compiled, float scale)
    {
        var results = new List<PreviewResult>();
        var context = new PreviewLoadContext();
        try
        {
            using (var image = new MemoryStream(compiled.Image, writable: false))
            {
                var assembly = context.LoadFromStream(image);
                foreach (var type in SafeTypes(assembly).Where(t => compiled.DocumentTypes.Contains(t.FullName ?? "")))
                foreach (var entry in PreviewRenderer.Discover(type))
                    results.Add(RenderOne(entry, assembly, scale));
            }
        }
        finally
        {
            context.Unload();
        }
        Trim();
        return results;
    }

    private PreviewResult RenderOne(PreviewEntry entry, Assembly assembly, float scale)
    {
        PreviewImage? image = null;
        var worker = new Thread(() => image = PreviewRenderer.Render(entry, assembly, scale), 16 * 1024 * 1024)
        {
            IsBackground = true,
            Name = "Preview " + entry.DisplayName,
        };
        worker.Start();
        if (!worker.Join(RenderTimeout))
        {
            // A thread cannot be aborted: report, then let the extension restart us.
            Console.Error.WriteLine($"Preview {entry.Key} did not finish in {RenderTimeout.TotalSeconds}s; exiting.");
            Console.Error.Flush();
            Environment.Exit(3);
        }

        var result = new PreviewResult
        {
            Key = entry.Key,
            Name = entry.DisplayName,
            Group = entry.Attribute.Group,
            Width = image!.Width,
            Height = image.Height,
            PixelWidth = image.PixelWidth,
            PixelHeight = image.PixelHeight,
            RenderMilliseconds = (long)image.Elapsed.TotalMilliseconds,
            Error = image.Error == null ? null : $"{image.Error.GetType().Name}: {image.Error.Message}",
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
