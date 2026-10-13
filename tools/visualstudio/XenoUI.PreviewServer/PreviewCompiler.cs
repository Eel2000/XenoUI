using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace XenoUI.PreviewServer;

/// <summary>Result of an in-memory compilation of one project.</summary>
internal sealed record CompiledProject(byte[] Image, string Hash,
    IReadOnlySet<string> DocumentTypes, IReadOnlyList<PreviewDiagnostic> Diagnostics, bool Success)
{
    /// <summary>Inputs are identical to the hash passed as <c>unchangedHash</c>: nothing was emitted.</summary>
    public bool Unchanged => Success && Image.Length == 0;
}

/// <summary>
/// Compiles a XenoUI project with Roslyn, in memory, against the project's own
/// XenoUI runtime (see <see cref="RuntimeLocator"/>). Syntax trees and metadata
/// references are cached so that a keystroke re-parses one file and re-emits one
/// small assembly.
/// </summary>
internal sealed class PreviewCompiler
{
    /// <summary>Third-party dependencies of XenoUI.Core, shipped with the server.</summary>
    private static readonly string[] DependencyAssemblies =
        ["SkiaSharp", "SkiaSharp.HarfBuzz", "HarfBuzzSharp", "Topten.RichTextKit"];

    private readonly Dictionary<string, (DateTime Stamp, string? Text, SyntaxTree Tree)> _trees =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly Lazy<IReadOnlyList<MetadataReference>> _framework = new(LoadFrameworkReferences);
    private readonly Lazy<IReadOnlyList<ISourceGenerator>> _generators = new(LoadFrameworkGenerators);
    // Incremental: generator outputs are reused for files that did not change.
    private readonly Dictionary<string, GeneratorDriver> _drivers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, MetadataReference> _dependencies = new(StringComparer.OrdinalIgnoreCase);
    private string? _runtimeIdentity;
    private List<MetadataReference> _runtimeReferences = [];
    private CSharpParseOptions _parse = CSharpParseOptions.Default
        .WithLanguageVersion(LanguageVersion.Latest) // the SDK default, so previews compile what the build compiles
        .WithPreprocessorSymbols("XENO_PREVIEW", "NET", "NET10_0", "NET10_0_OR_GREATER");

    public CompiledProject Compile(XenoProject project, XenoRuntime runtime, string document,
        string? unsavedText, string? unchangedHash = null)
    {
        var files = project.SourceFiles().ToList();
        if (!files.Contains(document, StringComparer.OrdinalIgnoreCase)) files.Add(document);
        var trees = new List<SyntaxTree>(files.Count + 1);
        var hash = new IncrementalHashBuilder();
        foreach (string file in files)
        {
            var tree = Parse(file, string.Equals(file, document, StringComparison.OrdinalIgnoreCase) ? unsavedText : null);
            if (tree == null) continue;
            trees.Add(tree);
            hash.Add(file).Add(tree.GetText().ToString());
        }
        string usings = string.Join('\n', project.GlobalUsings());
        trees.Add(CSharpSyntaxTree.ParseText(usings, _parse, "XenoPreview.GlobalUsings.g.cs"));
        hash.Add(usings).Add(runtime.Identity);

        var resources = new List<ResourceDescription>();
        foreach (var (file, logicalName) in project.Assets())
        {
            resources.Add(new ResourceDescription(logicalName, () => File.OpenRead(file), isPublic: true));
            hash.Add(logicalName).Add(File.GetLastWriteTimeUtc(file).Ticks.ToString());
        }

        string inputs = hash.Finish();
        if (inputs == unchangedHash)
            return new CompiledProject([], inputs, new HashSet<string>(), [], true);

        var compilation = CSharpCompilation.Create(
            $"{project.Name}.Preview.{Guid.NewGuid():N}", trees, References(project, runtime),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: project.Nullable ? NullableContextOptions.Enable : NullableContextOptions.Disable,
                optimizationLevel: OptimizationLevel.Debug,
                allowUnsafe: true,
                concurrentBuild: false)); // one core: the IDE keeps the rest

        if (_generators.Value.Count > 0)
        {
            if (!_drivers.TryGetValue(project.Path, out var driver))
                driver = CSharpGeneratorDriver.Create(_generators.Value, parseOptions: _parse);
            driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var generated, out _);
            _drivers[project.Path] = driver;
            compilation = (CSharpCompilation)generated;
        }

        var documentTree = trees.First(t => string.Equals(t.FilePath, document, StringComparison.OrdinalIgnoreCase));
        var documentTypes = DeclaredTypes(compilation, documentTree);

        using var image = new MemoryStream();
        var result = compilation.Emit(image, manifestResources: resources);
        var diagnostics = result.Diagnostics
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Take(50)
            .Select(d =>
            {
                var span = d.Location.GetMappedLineSpan();
                return new PreviewDiagnostic(span.Path, span.StartLinePosition.Line + 1,
                    span.StartLinePosition.Character + 1, d.Id, d.GetMessage());
            }).ToList();
        return new CompiledProject(image.ToArray(), inputs, documentTypes, diagnostics, result.Success);
    }

    private SyntaxTree? Parse(string file, string? unsavedText)
    {
        DateTime stamp;
        try { stamp = File.GetLastWriteTimeUtc(file); }
        catch (IOException) { return null; }
        if (_trees.TryGetValue(file, out var cached) && cached.Stamp == stamp && cached.Text == unsavedText)
            return cached.Tree;
        string text;
        if (unsavedText != null) text = unsavedText;
        else
        {
            try { text = File.ReadAllText(file); }
            catch (IOException) { return cached.Tree; }
        }
        var tree = CSharpSyntaxTree.ParseText(SourceText.From(text, Encoding.UTF8), _parse, file);
        _trees[file] = (stamp, unsavedText, tree);
        return tree;
    }

    /// <summary>Reflection names of the types declared in the edited document, nested types included.</summary>
    private static HashSet<string> DeclaredTypes(CSharpCompilation compilation, SyntaxTree tree)
    {
        var model = compilation.GetSemanticModel(tree);
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var declaration in tree.GetRoot().DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
        {
            if (model.GetDeclaredSymbol(declaration) is not INamedTypeSymbol symbol) continue;
            var parts = new Stack<string>();
            for (var type = symbol; type != null; type = type.ContainingType)
                parts.Push(type.MetadataName);
            string ns = symbol.ContainingNamespace is { IsGlobalNamespace: false } n ? n.ToDisplayString() + "." : "";
            names.Add(ns + string.Join('+', parts));
        }
        return names;
    }

    private IEnumerable<MetadataReference> References(XenoProject project, XenoRuntime runtime)
    {
        if (_runtimeIdentity != runtime.Identity)
        {
            _runtimeReferences = runtime.Assemblies
                .Select(a => (MetadataReference)MetadataReference.CreateFromImage(a.Image, filePath: a.Name + ".dll"))
                .ToList();
            _runtimeIdentity = runtime.Identity;
        }
        return Dependencies().Concat(_runtimeReferences.Where((_, i) =>
            project.Media || runtime.Assemblies[i].Name != "XenoUI.Media"));
    }

    private IEnumerable<MetadataReference> Dependencies()
    {
        foreach (var reference in _framework.Value) yield return reference;
        foreach (string name in DependencyAssemblies)
        {
            if (!_dependencies.TryGetValue(name, out var reference))
            {
                // Reference assembly first, as the SDK compiles; implementation as a fallback.
                string path = Path.Combine(AppContext.BaseDirectory, "ref", name + ".dll");
                if (!File.Exists(path)) path = Path.Combine(AppContext.BaseDirectory, name + ".dll");
                if (!File.Exists(path)) continue;
                _dependencies[name] = reference = MetadataReference.CreateFromFile(path);
            }
            yield return reference;
        }
    }

    /// <summary>
    /// Compiles one XenoUI library (Core, StandardLibrary, Media) of a checkout, as its
    /// .csproj does: implicit usings, nullable, unsafe, framework source generators.
    /// </summary>
    public (byte[]? Image, IReadOnlyList<string> Errors) CompileLibrary(string name,
        IReadOnlyList<string> files, IReadOnlyList<(string Name, byte[] Image)> dependencies)
    {
        var trees = files.Select(file => CSharpSyntaxTree.ParseText(
                SourceText.From(File.ReadAllText(file), Encoding.UTF8), _parse, file))
            .Append(CSharpSyntaxTree.ParseText(string.Join('\n', new[]
                { "System", "System.Collections.Generic", "System.IO", "System.Linq", "System.Net.Http",
                  "System.Threading", "System.Threading.Tasks" }.Select(ns => $"global using global::{ns};")),
                _parse, name + ".GlobalUsings.g.cs"))
            .ToList();
        var references = Dependencies().Concat(dependencies.Select(d =>
            (MetadataReference)MetadataReference.CreateFromImage(d.Image, filePath: d.Name + ".dll")));
        CSharpCompilation compilation = CSharpCompilation.Create(name, trees, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable,
                optimizationLevel: OptimizationLevel.Release,
                allowUnsafe: true,
                concurrentBuild: false));
        if (_generators.Value.Count > 0)
        {
            CSharpGeneratorDriver.Create(_generators.Value, parseOptions: _parse)
                .RunGeneratorsAndUpdateCompilation(compilation, out var generated, out _);
            compilation = (CSharpCompilation)generated;
        }
        using var image = new MemoryStream();
        var result = compilation.Emit(image);
        var errors = result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d => d.ToString()).ToList();
        return (result.Success ? image.ToArray() : null, errors);
    }

    /// <summary>
    /// Reference assemblies of the running .NET (packs/Microsoft.NETCore.App.Ref),
    /// falling back to the implementation assemblies of the runtime itself.
    /// </summary>
    private static IReadOnlyList<MetadataReference> LoadFrameworkReferences()
    {
        string? refDir = FrameworkRefPack() is { } pack
            ? Path.Combine(pack, "ref", $"net{Environment.Version.Major}.0") : null;
        IEnumerable<string> files = refDir != null
            ? Directory.GetFiles(refDir, "*.dll")
            : ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
                .Where(f => Path.GetFileName(f).StartsWith("System.", StringComparison.Ordinal) ||
                            Path.GetFileName(f) is "mscorlib.dll" or "netstandard.dll");
        return files.Select(f => (MetadataReference)MetadataReference.CreateFromFile(f)).ToList();
    }

    /// <summary>
    /// Source generators of the shared framework (System.Text.Json, Regex,
    /// LibraryImport, logging), as the SDK runs them in a normal build.
    /// </summary>
    private static IReadOnlyList<ISourceGenerator> LoadFrameworkGenerators()
    {
        string? analyzers = FrameworkRefPack() is { } pack ? Path.Combine(pack, "analyzers", "dotnet", "cs") : null;
        if (analyzers == null || !Directory.Exists(analyzers)) return [];
        var loader = new GeneratorAssemblyLoader();
        var generators = new List<ISourceGenerator>();
        foreach (string file in Directory.GetFiles(analyzers, "*.dll"))
        {
            try { generators.AddRange(new Microsoft.CodeAnalysis.Diagnostics.AnalyzerFileReference(file, loader).GetGenerators(LanguageNames.CSharp)); }
            catch (Exception error) { Console.Error.WriteLine($"Generator {Path.GetFileName(file)} skipped: {error.Message}"); }
        }
        return generators;
    }

    /// <summary>packs/Microsoft.NETCore.App.Ref/&lt;newest matching version&gt; of the running dotnet.</summary>
    private static string? FrameworkRefPack()
    {
        var version = Environment.Version;
        var dotnetRoot = new DirectoryInfo(RuntimeEnvironment.GetRuntimeDirectory()).Parent?.Parent?.Parent;
        var refPack = dotnetRoot == null ? null : new DirectoryInfo(Path.Combine(dotnetRoot.FullName, "packs", "Microsoft.NETCore.App.Ref"));
        if (refPack is not { Exists: true }) return null;
        return refPack.GetDirectories($"{version.Major}.*")
            .OrderByDescending(d => Version.TryParse(d.Name.Split('-')[0], out var v) ? v : new Version())
            .Select(d => d.FullName)
            .FirstOrDefault(d => Directory.Exists(Path.Combine(d, "ref", $"net{version.Major}.0")));
    }

    private sealed class GeneratorAssemblyLoader : Microsoft.CodeAnalysis.IAnalyzerAssemblyLoader
    {
        public void AddDependencyLocation(string fullPath) { }
        public Assembly LoadFromPath(string fullPath) => AssemblyLoadContext.Default.LoadFromAssemblyPath(fullPath);
    }

    private sealed class IncrementalHashBuilder
    {
        private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        public IncrementalHashBuilder Add(string value)
        {
            _hash.AppendData(Encoding.UTF8.GetBytes(value));
            _hash.AppendData([0]);
            return this;
        }
        public string Finish() => Convert.ToHexString(_hash.GetHashAndReset());
    }
}

