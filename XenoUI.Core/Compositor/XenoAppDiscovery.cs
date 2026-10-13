namespace XenoUI.Core.Compositor;

/// <summary>
/// Discovers the developer's XenoApp subclass at startup via reflection.
/// Scans all loaded assemblies for a concrete class inheriting XenoApp.
/// One-time cost at boot — not per-frame.
/// </summary>
public static class XenoAppDiscovery
{
    /// <summary>
    /// Finds and instantiates the first concrete XenoApp subclass.
    /// Throws if none found or if multiple are found.
    /// </summary>
    public static XenoApp Find()
    {
        var appTypes = AppDomain.CurrentDomain.GetAssemblies()
            .SelectMany(a =>
            {
                try { return a.GetTypes(); }
                catch { return []; }
            })
            .Where(t => t.IsSubclassOf(typeof(XenoApp)) && !t.IsAbstract &&
                // XenoUI's own hosts (the preview stand-in) are never the developer's app.
                t.Assembly != typeof(XenoApp).Assembly)
            .ToList();

        return appTypes.Count switch
        {
            0 => throw new InvalidOperationException(
                "No XenoApp found. Create a class inheriting XenoApp and override OnStart()."),
            1 => (XenoApp)Activator.CreateInstance(appTypes[0])!,
            _ => throw new InvalidOperationException(
                $"Multiple XenoApp subclasses: {string.Join(", ", appTypes.Select(t => t.FullName))}. Only one is allowed.")
        };
    }
}
