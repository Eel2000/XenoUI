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
    private XenoEngine? _engine;
    internal XenoEngine? Engine 
    { 
        get => _engine; 
        set 
        {
            _engine = value;
            if (_engine != null)
                _engine.RequestAppRebuild = Rebuild;
        } 
    }
    internal int RootEntityId { get; set; } = -1;
    internal Action? OnRebuildRequested { get; set; }

    // ── Page registry ───────────────────────────────────────────
    private readonly Dictionary<string, Func<XenoPage>> _pageFactories = new();

    private XenoPage? _activePageInstance;
    private string? _activeRoute;

    /// <summary>The page currently being displayed based on NavigationSystem.</summary>
    public XenoPage? ActivePage 
    {
        get
        {
            if (Engine == null) return null;
            string? topRoute = Engine.NavigationSystem.TopRoute;
            if (topRoute == null) return null;

            if (_activeRoute != topRoute || _activePageInstance == null)
            {
                _activeRoute = topRoute;
                if (_pageFactories.TryGetValue(topRoute, out var factory))
                {
                    _activePageInstance = factory();
                }
                else
                {
                    throw new InvalidOperationException($"Route {topRoute} is not registered.");
                }
            }
            return _activePageInstance;
        }
    }

    // ── Lifecycle ───────────────────────────────────────────────

    /// <summary>
    /// Called once at startup after the engine is bound.
    /// Register pages and set initial page here.
    /// </summary>
    public virtual void OnStart() { }

    /// <summary>
    /// Register a page type. Instantiated dynamically when navigated to.
    /// To persist state, use UseState or Scrollable keys.
    /// </summary>
    protected void Page<TPage>() where TPage : XenoPage, new()
    {
        _pageFactories[typeof(TPage).Name] = () => 
        {
            var page = new TPage();
            page.App = this;
            return page;
        };
    }

    // ── Navigation ──────────────────────────────────────────────

    /// <summary>Push a page onto the navigation stack and rebuild UI.</summary>
    public void Navigate<TPage>() where TPage : XenoPage
    {
        if (Engine == null) return;
        
        string routeName = typeof(TPage).Name;
        if (!_pageFactories.ContainsKey(routeName))
            throw new InvalidOperationException(
                $"Page {routeName} not registered. Call Page<{routeName}>() in OnStart().");

        Engine.NavigationSystem.Push(routeName);
        Rebuild();
    }

    /// <summary>Pop the current page and return to the previous one. No-op on root.</summary>
    public void GoBack()
    {
        if (Engine == null) return;
        Engine.NavigationSystem.Pop();
        Rebuild();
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
    /// Called by XenoPage.Rebuild(), Navigate(), GoBack(), and Engine micro-rebuilds.
    /// Returns the new RootEntityId.
    /// </summary>
    internal int Rebuild()
    {
        if (Engine == null) return -1;

        // 1. Reset ECS — clear all slabs in-place (buffers reused, zero realloc)
        Engine.Reset();

        // 2. Re-bind engine and rebuild the entity tree
        Compose.Mount(Engine);
        RootEntityId = Body();

        // 3. Request platform redraw
        OnRebuildRequested?.Invoke();

        return RootEntityId;
    }

    /// <summary>
    /// Called once by platform XenoView at startup.
    /// Triggers OnStart() → page registration → initial Build.
    /// </summary>
    internal int InitialBuild()
    {
        OnStart();
        Compose.Mount(Engine!);
        RootEntityId = Body();
        return RootEntityId;
    }
}
