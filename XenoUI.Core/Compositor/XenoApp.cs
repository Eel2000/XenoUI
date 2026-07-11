using System.Threading.Tasks;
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
            if (_engine != null)
                _engine.OnTick -= UpdateTransitions;

            _engine = value;
            if (_engine != null)
            {
                _engine.RequestAppRebuild = Rebuild;
                _engine.OnTick += UpdateTransitions;
            }
        } 
    }
    internal int RootEntityId { get; set; } = -1;
    internal Action? OnRebuildRequested { get; set; }

    // ── Page registry ───────────────────────────────────────────
    private readonly Dictionary<string, Func<XenoPage>> _pageFactories = new();

    private readonly List<XenoPage?> _pageStack = new();
    private readonly Dictionary<int, TaskCompletionSource<object?>> _navigationTasks = new();
    
    // ── Transition State ────────────────────────────────────────
    public XenoUI.Core.Hooks.State<float> TransitionProgress { get; } = XenoUI.Core.Hooks.Hooks.UseState(1.0f);
    public XenoPage? OutgoingPage { get; private set; }
    public bool IsPopping { get; private set; }

    /// <summary>The page currently being displayed based on NavigationSystem.</summary>
    public XenoPage? ActivePage 
    {
        get
        {
            if (Engine == null) return null;
            int targetSize = Engine.NavigationSystem.StackSize;
            if (targetSize == 0) return null;

            // Sync stack size if it grew (e.g. Restore from DB)
            while (_pageStack.Count < targetSize)
                _pageStack.Add(null);

            // Sync stack size if it shrank (e.g. GoBack popped)
            while (_pageStack.Count > targetSize)
                _pageStack.RemoveAt(_pageStack.Count - 1);

            int topIndex = targetSize - 1;
            
            // Instantiate on-demand if missing
            if (_pageStack[topIndex] == null)
            {
                string? topRoute = Engine.NavigationSystem.TopRoute;
                if (topRoute != null && _pageFactories.TryGetValue(topRoute, out var factory))
                {
                    _pageStack[topIndex] = factory();
                }
                else
                {
                    throw new InvalidOperationException($"Route {topRoute} is not registered.");
                }
            }

            return _pageStack[topIndex];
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

    /// <summary>Push a page onto the navigation stack, configure it, and rebuild UI.</summary>
    public void Navigate<TPage>(Action<TPage>? configure = null) where TPage : XenoPage, new()
    {
        if (Engine == null) return;
        
        string routeName = typeof(TPage).Name;
        if (!_pageFactories.TryGetValue(routeName, out var factory))
            throw new InvalidOperationException(
                $"Page {routeName} not registered. Call Page<{routeName}>() in OnStart().");

        OutgoingPage = ActivePage;
        IsPopping = false;
        TransitionProgress.Value = 0.0f;

        Engine.NavigationSystem.Push(routeName);

        // Pre-instantiate and configure the page before it becomes ActivePage
        var newPage = factory();
        if (newPage is TPage typedPage && configure != null)
        {
            configure(typedPage);
        }

        int targetSize = Engine.NavigationSystem.StackSize;
        while (_pageStack.Count < targetSize)
            _pageStack.Add(null);
            
        _pageStack[targetSize - 1] = newPage;

        Rebuild();
    }

    /// <summary>Push a page onto the navigation stack, configure it, and await a result when it pops.</summary>
    public Task<TResult?> NavigateForResult<TPage, TResult>(Action<TPage>? configure = null) where TPage : XenoPage, new()
    {
        Navigate(configure);
        
        if (Engine == null) return Task.FromResult<TResult?>(default);
        
        int stackIndex = Engine.NavigationSystem.StackSize - 1;
        var tcs = new TaskCompletionSource<object?>();
        _navigationTasks[stackIndex] = tcs;
        
        return tcs.Task.ContinueWith(t => t.Result is TResult result ? result : default);
    }

    /// <summary>Pop the current page and return to the previous one. No-op on root.</summary>
    public void GoBack() => GoBack(null);

    /// <summary>Pop the current page, passing a result to the caller.</summary>
    public void GoBack(object? result)
    {
        if (Engine == null) return;
        
        int stackIndex = Engine.NavigationSystem.StackSize - 1;
        if (_navigationTasks.Remove(stackIndex, out var tcs))
        {
            tcs.SetResult(result);
        }

        var currentTop = ActivePage;
        
        if (Engine.NavigationSystem.Pop())
        {
            OutgoingPage = currentTop;
            IsPopping = true;
            TransitionProgress.Value = 0.0f;
            
            _pageStack.RemoveAt(_pageStack.Count - 1);
            Rebuild();
        }
    }

    // ── Core contract ───────────────────────────────────────────

    /// <summary>
    /// Renders the active page and handles transitions. Uses a Scaffold to provide
    /// page-specific top/bottom bars and floating action buttons.
    /// </summary>
    public virtual XenoComponent Body()
    {
        if (ActivePage == null) return Compose.Column();

        var content = Compose.AnimatedContent(
            incoming: ActivePage,
            outgoing: OutgoingPage,
            progress: TransitionProgress.Value,
            isPopping: IsPopping
        );

        return Compose.Scaffold(
            content: content,
            topBar: ActivePage.TopBar(),
            bottomBar: ActivePage.BottomBar(),
            floatingActionButton: ActivePage.FloatingActionButton()
        );
    }

    // ── Rebuild pipeline ────────────────────────────────────────

    private void UpdateTransitions()
    {
        if (TransitionProgress.Value < 1.0f)
        {
            TransitionProgress.Value += 0.05f; // 20 frames for full transition
            if (TransitionProgress.Value >= 1.0f)
            {
                TransitionProgress.Value = 1.0f;
                OutgoingPage = null; // Free memory/stop rendering old page
                
                // Trigger a micro rebuild to flush the old page from the tree
                Rebuild();
            }
            
            Engine?.RequestAnimationFrame();
        }
    }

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
