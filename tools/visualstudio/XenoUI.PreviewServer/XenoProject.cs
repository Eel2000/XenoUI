using System.Xml.Linq;

namespace XenoUI.PreviewServer;

/// <summary>
/// The XenoUI application project containing a document, read from the .csproj
/// text. MSBuild is deliberately not evaluated: no restore, no build, no process.
/// Only the settings that change how sources compile are honoured.
/// </summary>
internal sealed record XenoProject(string Path, string Directory, string Name,
    string? SdkVersion, bool? UseProjectReferences,
    bool XenoUsings, bool DotNetUsings, bool Media, bool DefaultAssets, bool Nullable,
    IReadOnlyList<(string Namespace, bool Static, string? Alias)> ExtraUsings,
    IReadOnlyList<string> RemovedUsings)
{
    private static readonly string[] IgnoredDirectories = ["bin", "obj", ".vs", "node_modules"];

    /// <summary>Nearest project above <paramref name="file"/> that uses Xeno.SDK.</summary>
    public static XenoProject? Locate(string file)
    {
        for (var dir = new DirectoryInfo(System.IO.Path.GetDirectoryName(file)!); dir != null; dir = dir.Parent)
        {
            var projects = dir.GetFiles("*.csproj");
            if (projects.Length == 0) continue;
            foreach (var project in projects)
                if (TryRead(project.FullName) is { } xeno) return xeno;
            return null; // the document belongs to a non-XenoUI project
        }
        return null;
    }

    private static XenoProject? TryRead(string path)
    {
        XDocument document;
        try { document = XDocument.Load(path); }
        catch (Exception) { return null; }
        var root = document.Root;
        if (root == null) return null;
        string sdk = (string?)root.Attribute("Sdk") ?? "";
        bool xeno = sdk.Contains("Xeno.SDK", StringComparison.OrdinalIgnoreCase) ||
            root.Elements().Any(e => e.Name.LocalName == "Import" &&
                ((string?)e.Attribute("Sdk") ?? "").Contains("Xeno.SDK", StringComparison.OrdinalIgnoreCase));
        if (!xeno) return null;

        string? Property(string name) => root.Descendants()
            .LastOrDefault(e => e.Name.LocalName == name && e.Parent?.Name.LocalName == "PropertyGroup" &&
                e.Attribute("Condition") == null)?.Value.Trim();
        bool Enabled(string name, bool fallback) => Property(name) is { } value
            ? !value.Equals("false", StringComparison.OrdinalIgnoreCase) &&
              !value.Equals("disable", StringComparison.OrdinalIgnoreCase)
            : fallback;

        var usings = root.Descendants().Where(e => e.Name.LocalName == "Using" &&
            e.Attribute("Condition") == null).ToList();
        var extra = usings.Where(e => e.Attribute("Include") != null)
            .Select(e => ((string)e.Attribute("Include")!,
                string.Equals((string?)e.Attribute("Static"), "true", StringComparison.OrdinalIgnoreCase),
                (string?)e.Attribute("Alias")))
            .ToList();
        var removed = usings.Where(e => e.Attribute("Remove") != null)
            .Select(e => (string)e.Attribute("Remove")!).ToList();

        string directory = System.IO.Path.GetDirectoryName(path)!;
        string? pinned = sdk.Split(';').Select(s => s.Trim())
            .FirstOrDefault(s => s.StartsWith("Xeno.SDK/", StringComparison.OrdinalIgnoreCase))?["Xeno.SDK/".Length..];
        bool? projectReferences = Property("XenoUseProjectReferences") is { } mode
            ? mode.Equals("true", StringComparison.OrdinalIgnoreCase) : null;
        return new XenoProject(path, directory, System.IO.Path.GetFileNameWithoutExtension(path),
            SdkVersion: pinned, UseProjectReferences: projectReferences,
            XenoUsings: Enabled("XenoEnableImplicitUsings", true),
            DotNetUsings: Enabled("ImplicitUsings", true), // Xeno.SDK enables them by default
            Media: Enabled("XenoEnableMedia", false),
            DefaultAssets: Enabled("XenoEnableDefaultAssets", true),
            Nullable: Enabled("Nullable", true),
            extra, removed);
    }

    /// <summary>Shared and preview-friendly sources: platform folders are excluded, as for no TFM.</summary>
    public IEnumerable<string> SourceFiles() =>
        EnumerateFiles(Directory, "*.cs").Where(file =>
        {
            string relative = System.IO.Path.GetRelativePath(Directory, file).Replace('\\', '/');
            return !relative.StartsWith("Platforms/", StringComparison.OrdinalIgnoreCase);
        });

    /// <summary>Files embedded as <c>XenoAsset/&lt;relative path&gt;</c>, as Xeno.SDK does.</summary>
    public IEnumerable<(string File, string LogicalName)> Assets()
    {
        if (!DefaultAssets) yield break;
        string assets = System.IO.Path.Combine(Directory, "Assets");
        if (!System.IO.Directory.Exists(assets)) yield break;
        foreach (var file in EnumerateFiles(assets, "*"))
        {
            if (file.EndsWith(".DS_Store", StringComparison.OrdinalIgnoreCase)) continue;
            yield return (file, "XenoAsset/" + System.IO.Path.GetRelativePath(assets, file).Replace('\\', '/'));
        }
    }

    public IEnumerable<string> GlobalUsings()
    {
        var lines = new List<string>();
        if (DotNetUsings)
            foreach (var ns in new[] { "System", "System.Collections.Generic", "System.IO", "System.Linq",
                         "System.Net.Http", "System.Threading", "System.Threading.Tasks" })
                lines.Add($"global using global::{ns};");
        if (XenoUsings)
        {
            lines.Add("global using global::XenoUI.Core.Compositor;");
            lines.Add("global using global::XenoUI.Core.Compositor.Widgets;");
            lines.Add("global using global::XenoUI.Core.Components.Enums;");
            lines.Add("global using static global::XenoUI.Core.Compositor.Compose;");
            lines.Add("global using static global::XenoUI.Core.Hooks.Hooks;");
            lines.Add("global using global::XenoUI.StandardLibrary.Controls;");
            lines.Add("global using global::XenoUI.StandardLibrary.Overlays;");
            lines.Add("global using global::XenoUI.StandardLibrary.Shell;");
            lines.Add("global using static global::XenoUI.StandardLibrary.Controls.Widgets;");
        }
        foreach (var (ns, isStatic, alias) in ExtraUsings)
        {
            if (RemovedUsings.Contains(ns)) continue;
            lines.Add(alias != null ? $"global using {alias} = global::{ns};"
                : isStatic ? $"global using static global::{ns};" : $"global using global::{ns};");
        }
        return lines.Where(line => !RemovedUsings.Any(r => line.EndsWith($"::{r};", StringComparison.Ordinal)));
    }

    internal static IEnumerable<string> EnumerateFiles(string root, string pattern)
    {
        if (!System.IO.Directory.Exists(root)) yield break;
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            string dir = pending.Pop();
            string[] files, children;
            try
            {
                files = System.IO.Directory.GetFiles(dir, pattern);
                children = System.IO.Directory.GetDirectories(dir);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            foreach (var file in files) yield return file;
            foreach (var child in children)
            {
                string name = System.IO.Path.GetFileName(child);
                if (!name.StartsWith('.') && !IgnoredDirectories.Contains(name, StringComparer.OrdinalIgnoreCase))
                    pending.Push(child);
            }
        }
    }
}
