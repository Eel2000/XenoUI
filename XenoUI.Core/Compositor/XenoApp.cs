using XenoUI.Core.Compositor.Widgets;
using XenoUI.Core.Pillars;

namespace XenoUI.Core.Compositor;

/// <summary>
/// Base class for all XenoUI applications. Developers inherit this,
/// register pages in OnStart(), and navigate between them.
/// The framework handles engine lifecycle, platform bootstrapping,
/// page management, and re-rendering.
/// </summary>
public abstract class XenoApp
{
    // ── Engine lifecycle (set by platform XenoView) ─────────────
    internal XenoEngine? Engine { get; set; }
    internal int RootEntityId { get; set; } = -1;
    internal Action? OnRebuildRequested { get; set; }

    // ── Page registry + navigation stack ────────────────────────
    private readonly Dictionary<Type, XenoPage> _pages = new();
    private readonly List<XenoPage> _navStack = new();

    /// <summary>The page currently being displayed.</summary>
    public XenoPage? ActivePage => _navStack.Count > 0 ? _navStack[^1] : null;

    /// <summary>
    /// Whether the application has a previous XenoUI page to return to.
    /// Platform hosts use this to decide whether a native back action should
    /// be consumed by XenoUI or delegated to the operating system.
    /// </summary>
    public bool CanGoBack => _navStack.Count > 1;

    // ── Lifecycle ───────────────────────────────────────────────

    /// <summary>
    /// Called once at startup after the engine is bound.
    /// Register pages and set initial page here.
    /// </summary>
    public virtual void OnStart() { }

    /// <summary>
    /// Register a page type. Instantiated once, reused on navigation.
    /// Page state survives across navigations (e.g. counter values persist).
    /// </summary>
    protected void Page<TPage>() where TPage : XenoPage, new()
    {
        var page = new TPage();
        page.App = this;
        _pages[typeof(TPage)] = page;
    }

    // ── Navigation ──────────────────────────────────────────────

    /// <summary>Push a page onto the navigation stack and rebuild UI.</summary>
    public void Navigate<TPage>() where TPage : XenoPage
    {
        if (!_pages.TryGetValue(typeof(TPage), out var page))
            throw new InvalidOperationException(
                $"Page {typeof(TPage).Name} not registered. Call Page<{typeof(TPage).Name}>() in OnStart().");

        _navStack.Add(page);
        Rebuild();
    }

    /// <summary>Pop the current page and return to the previous one. No-op on root.</summary>
    public void GoBack()
    {
        TryGoBack();
    }

    /// <summary>
    /// Attempts to pop the current page. Returns <see langword="true"/> only
    /// when XenoUI consumed the back action; the platform may perform its
    /// default behavior when this returns <see langword="false"/>.
    /// </summary>
    public bool TryGoBack()
    {
        if (!CanGoBack) return false;

        _navStack.RemoveAt(_navStack.Count - 1);
        Rebuild();
        return true;
    }

    // ── Core contract ───────────────────────────────────────────

    /// <summary>
    /// Renders the active page. Override for custom chrome (tab bars, drawers, etc.)
    /// wrapping the active page content.
    /// </summary>
    public virtual XenoComponent Body() =>
        ActivePage?.Body() ?? Compose.Column();

    // ── Rebuild pipeline ────────────────────────────────────────

    /// <summary>
    /// Triggers a full re-build: reset ECS → re-call Body() → invalidate platform.
    /// Called by XenoPage.Rebuild(), Navigate(), GoBack().
    /// </summary>
    internal void Rebuild()
    {
        if (Engine == null) return;

        RootEntityId = Engine.SynchronizeTree(() =>
        {
            // 1. Reset ECS — clear all slabs in-place (buffers reused, zero realloc)
            Engine.Reset();

            // 2. Re-bind engine and rebuild the entity tree atomically relative to rendering
            Compose.Mount(Engine);
            return (int)Body();
        });

        // 3. Request platform redraw
        OnRebuildRequested?.Invoke();
    }

    /// <summary>
    /// Called once by platform XenoView at startup.
    /// Triggers OnStart() → page registration → initial Build.
    /// </summary>
    internal int InitialBuild()
    {
        OnStart();
        RootEntityId = Engine!.SynchronizeTree(() =>
        {
            Compose.Mount(Engine);
            return (int)Body();
        });
        return RootEntityId;
    }

    /// <summary>Disconnects platform callbacks and releases the app's engine binding.</summary>
    internal void Detach()
    {
        OnRebuildRequested = null;
        Engine = null;
        RootEntityId = -1;
    }
}
