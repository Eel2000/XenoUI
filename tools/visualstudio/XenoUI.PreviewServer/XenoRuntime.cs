using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;

namespace XenoUI.PreviewServer;

/// <summary>
/// The XenoUI runtime a project is written against: XenoUI.Core, StandardLibrary
/// and Media as raw images. Previews compile and render against it, never against
/// the copy bundled with the server, so new framework APIs are visible at once.
/// </summary>
internal sealed record XenoRuntime(string Description, string Identity,
    IReadOnlyList<(string Name, byte[] Image)> Assemblies, string? Warning);

/// <summary>
/// Finds the runtime of a project, in order:
/// <list type="number">
/// <item>a XenoUI checkout above the project (contributors, SampleApp): compiled
/// in memory from its sources and cached until they change;</item>
/// <item>the packages of the project's Xeno.SDK version in the NuGet cache;</item>
/// <item>the runtime bundled with the server, with a visible warning.</item>
/// </list>
/// </summary>
internal sealed class RuntimeLocator(PreviewCompiler compiler)
{
    private static readonly string[] Libraries = ["XenoUI.Core", "XenoUI.StandardLibrary", "XenoUI.Media"];
    private readonly Dictionary<string, XenoRuntime> _sourceCache = new(StringComparer.Ordinal);

    public XenoRuntime Resolve(XenoProject project)
    {
        if (project.UseProjectReferences != false && FindCheckout(project.Directory) is { } checkout)
            return FromSources(checkout);
        if (SdkVersion(project) is { } version && FromPackages(version) is { } packaged)
            return packaged;
        return Bundled(SdkVersion(project));
    }

    // ─── 1. Sources of a XenoUI checkout ─────────────────────────────

    private static string? FindCheckout(string directory)
    {
        for (var dir = new DirectoryInfo(directory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "XenoUI.Core", "XenoUI.Core.csproj")))
                return dir.FullName;
        return null;
    }

    private XenoRuntime FromSources(string checkout)
    {
        var sources = Libraries.ToDictionary(name => name,
            name => XenoProject.EnumerateFiles(Path.Combine(checkout, name), "*.cs").Order(StringComparer.Ordinal).ToList());
        // Stamps, not contents: a framework edit is a save away, and hashing every
        // file on each keystroke would cost more than it saves.
        string identity = "source:" + Hash(sources.SelectMany(pair => pair.Value)
            .Select(file => $"{file}|{File.GetLastWriteTimeUtc(file).Ticks}|{new FileInfo(file).Length}"));
        if (_sourceCache.TryGetValue(identity, out var cached)) return cached;

        var images = new List<(string, byte[])>();
        foreach (string name in Libraries)
        {
            if (sources[name].Count == 0) continue;
            var (image, errors) = compiler.CompileLibrary(name, sources[name], images);
            if (image == null)
                throw new InvalidOperationException($"{name} (sources {checkout}) does not compile:\n" +
                    string.Join('\n', errors.Take(5)));
            images.Add((name, image));
        }
        var runtime = new XenoRuntime($"sources {checkout}", identity, images, null);
        _sourceCache.Clear(); // one checkout state at a time
        _sourceCache[identity] = runtime;
        return runtime;
    }

    // ─── 2. NuGet packages of the project's SDK version ──────────────

    private static XenoRuntime? FromPackages(string version)
    {
        string root = Environment.GetEnvironmentVariable("NUGET_PACKAGES") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
        var images = new List<(string, byte[])>();
        foreach (string name in Libraries)
        {
            string dll = Path.Combine(root, name.ToLowerInvariant(), version.ToLowerInvariant(), "lib", "net10.0", name + ".dll");
            if (File.Exists(dll)) images.Add((name, File.ReadAllBytes(dll)));
            else if (name == "XenoUI.Core") return null; // not restored yet
        }
        return new XenoRuntime($"packages {version}", "package:" + version, images, null);
    }

    // ─── 3. Bundled fallback ─────────────────────────────────────────

    private static XenoRuntime Bundled(string? wanted)
    {
        var images = Libraries
            .Select(name => (name, Path.Combine(AppContext.BaseDirectory, name + ".dll")))
            .Where(item => File.Exists(item.Item2))
            .Select(item => (item.name, File.ReadAllBytes(item.Item2)))
            .ToList();
        string core = Path.Combine(AppContext.BaseDirectory, "XenoUI.Core.dll");
        string bundled = File.Exists(core)
            ? System.Diagnostics.FileVersionInfo.GetVersionInfo(core).ProductVersion?.Split('+')[0] ?? "?" : "?";
        string warning = wanted == null
            ? $"Version de Xeno.SDK introuvable : aperçu rendu avec le runtime embarqué {bundled}."
            : $"Xeno.SDK {wanted} n’est pas restauré (lancez un build ou dotnet restore) : aperçu rendu avec le runtime embarqué {bundled}.";
        return new XenoRuntime($"embarqué {bundled}", "bundled:" + bundled, images, warning);
    }

    /// <summary>Sdk="Xeno.SDK/x.y.z" on the project, else msbuild-sdks in the nearest global.json.</summary>
    private static string? SdkVersion(XenoProject project)
    {
        if (project.SdkVersion is { } pinned) return pinned;
        for (var dir = new DirectoryInfo(project.Directory); dir != null; dir = dir.Parent)
        {
            string file = Path.Combine(dir.FullName, "global.json");
            if (!File.Exists(file)) continue;
            try
            {
                using var json = JsonDocument.Parse(File.ReadAllText(file),
                    new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                if (json.RootElement.TryGetProperty("msbuild-sdks", out var sdks) &&
                    sdks.TryGetProperty("Xeno.SDK", out var version))
                    return version.GetString();
            }
            catch (JsonException) { }
            return null; // the nearest global.json wins, as for the .NET SDK
        }
        return null;
    }

    private static string Hash(IEnumerable<string> lines) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(string.Join('\n', lines))))[..16];
}

/// <summary>
/// Hosts one runtime. Kept while the runtime identity is unchanged, so its code is
/// JIT-compiled once; SkiaSharp and the BCL come from the server's default context.
/// </summary>
internal sealed class RuntimeLoadContext : AssemblyLoadContext
{
    private readonly Dictionary<string, Assembly> _assemblies = new(StringComparer.OrdinalIgnoreCase);

    public RuntimeLoadContext(XenoRuntime runtime) : base("XenoRuntime", isCollectible: true)
    {
        Runtime = runtime;
        foreach (var (name, image) in runtime.Assemblies)
            _assemblies[name] = LoadFromStream(new MemoryStream(image, writable: false));
        Bridge = new RendererBridge(_assemblies.TryGetValue("XenoUI.Core", out var core)
            ? core : throw new InvalidOperationException("XenoUI.Core is missing from " + runtime.Description));
    }

    public XenoRuntime Runtime { get; }
    public RendererBridge Bridge { get; }

    public Assembly? Find(AssemblyName name) =>
        name.Name != null && _assemblies.TryGetValue(name.Name, out var assembly) ? assembly : null;

    protected override Assembly? Load(AssemblyName assemblyName) => Find(assemblyName);
}

/// <summary>One compiled preview assembly; XenoUI resolves to the runtime context.</summary>
internal sealed class PreviewLoadContext(RuntimeLoadContext runtime) : AssemblyLoadContext("XenoPreview", isCollectible: true)
{
    protected override Assembly? Load(AssemblyName assemblyName) => runtime.Find(assemblyName);
}

/// <summary>
/// Calls XenoUI.Core.Preview.PreviewRenderer of the loaded runtime by reflection:
/// the server itself never binds to a XenoUI version.
/// </summary>
internal sealed class RendererBridge
{
    private readonly MethodInfo _discover, _render;

    public RendererBridge(Assembly core)
    {
        var renderer = core.GetType("XenoUI.Core.Preview.PreviewRenderer") ?? throw new NotSupportedException(
            $"This XenoUI runtime ({core.GetName().Version}) has no [Preview] support; use Xeno.SDK 0.1.0-preview.3 or later.");
        var entry = core.GetType("XenoUI.Core.Preview.PreviewEntry")!;
        _discover = renderer.GetMethod("Discover", [typeof(Type)])!;
        _render = renderer.GetMethod("Render", [entry, typeof(Assembly), typeof(float)])!;
    }

    public IEnumerable<PreviewEntryInfo> Discover(Type type)
    {
        foreach (object entry in (System.Collections.IEnumerable)_discover.Invoke(null, [type])!)
        {
            object attribute = Get<object>(entry, "Attribute");
            yield return new PreviewEntryInfo(entry, Get<string>(entry, "Key"),
                Get<string>(entry, "DisplayName"), Get<string?>(attribute, "Group"));
        }
    }

    public PreviewImageInfo Render(PreviewEntryInfo entry, Assembly assets, float scale)
    {
        object image = _render.Invoke(null, [entry.Handle, assets, scale])!;
        return new PreviewImageInfo(Get<byte[]?>(image, "Png"), Get<int>(image, "PixelWidth"),
            Get<int>(image, "PixelHeight"), Get<float>(image, "Width"), Get<float>(image, "Height"),
            Get<TimeSpan>(image, "Elapsed"), Get<Exception?>(image, "Error"),
            image.GetType().GetProperty("Hint")?.GetValue(image) as string);
    }

    private static T Get<T>(object target, string property) =>
        (T)target.GetType().GetProperty(property)!.GetValue(target)!;
}

internal sealed record PreviewEntryInfo(object Handle, string Key, string Name, string? Group);

internal sealed record PreviewImageInfo(byte[]? Png, int PixelWidth, int PixelHeight,
    float Width, float Height, TimeSpan Elapsed, Exception? Error, string? Hint);
