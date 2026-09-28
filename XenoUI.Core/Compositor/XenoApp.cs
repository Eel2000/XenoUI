using XenoUI.Core.Compositor.Widgets;
using XenoUI.Core.Pillars;

namespace XenoUI.Core.Compositor;

/// <summary>Application root, persistent page registry and navigation coordinator.</summary>
public abstract class XenoApp
{
    private sealed class NavigationEntry
    {
        internal required XenoPage Page;
        internal required NavTransition ForwardTransition;
        internal required NavTransition PopTransition;
    }

    private sealed class NavigationStack
    {
        internal readonly List<NavigationEntry> Entries = new();
    }

    public XenoUI.Core.NativeTunnel.NativeTunnel Native { get; } = new();
    internal XenoEngine? Engine { get; set; }
    internal int RootEntityId { get; set; } = -1;
    internal Action? OnRebuildRequested { get; set; }

    private readonly Dictionary<Type, XenoPage> _pages = new();
    private readonly Dictionary<Type, NavTransition> _pageTransitions = new();
    private readonly Dictionary<(Type Source, Type Target), NavTransition> _pairTransitions = new();
    private readonly NavigationStack _defaultStack = new();
    private NavigationScaffoldState? _scaffold;
    private bool _isStarting;
    private bool _started;
    private bool _foreground;
    private bool _disposed;
    private XenoPage? _committedPage;
    private XenoUI.Core.NativeTunnel.IWindowMetricsCapability? _windowMetrics;

    private NavigationStack ActiveStack => _scaffold?.ActiveStack as NavigationStack ?? _defaultStack;
    public XenoPage? ActivePage => ActiveStack.Entries.Count == 0 ? null : ActiveStack.Entries[^1].Page;
    public bool CanGoBack => ActiveStack.Entries.Count > 1;

    public virtual void OnStart() { }
    public virtual void OnForeground() { }
    public virtual void OnBackground() { }
    public virtual void OnLowMemory() { }
    public virtual void OnDispose() { }

    protected void Page<TPage>() where TPage : XenoPage, new()
    {
        var type = typeof(TPage);
        if (_pages.ContainsKey(type))
            throw new InvalidOperationException($"Page {type.Name} is already registered.");
        var page = new TPage { App = this };
        _pages.Add(type, page);
        page.OnCreate();
    }

    protected void TransitionFor<TPage>(NavTransition transition) where TPage : XenoPage =>
        _pageTransitions[typeof(TPage)] = transition ?? throw new ArgumentNullException(nameof(transition));

    protected void TransitionFromTo<TSource, TTarget>(NavTransition transition)
        where TSource : XenoPage where TTarget : XenoPage =>
        _pairTransitions[(typeof(TSource), typeof(TTarget))] =
            transition ?? throw new ArgumentNullException(nameof(transition));

    protected void UseNavigationScaffold(NavigationScaffoldState scaffold)
    {
        ArgumentNullException.ThrowIfNull(scaffold);
        if (_scaffold != null && !ReferenceEquals(_scaffold, scaffold))
            throw new InvalidOperationException("Only one NavigationScaffold can be attached to an app.");
        _scaffold = scaffold;
        scaffold.Attach(this, CreateScaffoldStack, ResolvePage);
        _windowMetrics = Native.Get<XenoUI.Core.NativeTunnel.IWindowMetricsCapability>();
        if (_windowMetrics != null)
        {
            _windowMetrics.Changed -= OnWindowMetricsChanged;
            _windowMetrics.Changed += OnWindowMetricsChanged;
            if (_windowMetrics.Current.Width > 0)
                scaffold.UpdateWindowWidth(_windowMetrics.Current.Width);
        }
    }

    public void Navigate<TPage>() where TPage : XenoPage => Navigate<TPage>(new NavigationOptions());
    public void Navigate<TPage>(NavTransition transition) where TPage : XenoPage =>
        Navigate<TPage>(new NavigationOptions { Transition = transition });

    public void Navigate<TPage>(NavigationOptions options) where TPage : XenoPage
    {
        ArgumentNullException.ThrowIfNull(options);
        XenoPage target = ResolvePage(typeof(TPage));
        var stack = ActiveStack;
        XenoPage? source = stack.Entries.Count == 0 ? null : stack.Entries[^1].Page;
        NavTransition forward = ResolveTransition(source?.GetType(), target.GetType(), options.Transition);
        NavTransition pop = options.PopTransition ?? forward.Reversed();
        stack.Entries.Add(new NavigationEntry { Page = target, ForwardTransition = forward, PopTransition = pop });
        if (!_isStarting) PresentNavigation(target, forward);
    }

    public void GoBack() => TryGoBack();

    public bool TryGoBack()
    {
        var stack = ActiveStack;
        if (stack.Entries.Count <= 1) return false;
        var outgoing = stack.Entries[^1];
        stack.Entries.RemoveAt(stack.Entries.Count - 1);
        var target = stack.Entries[^1].Page;
        if (!_isStarting) PresentNavigation(target, outgoing.PopTransition);
        return true;
    }

    public virtual XenoComponent Body()
    {
        var content = ActivePage?.Body() ?? Compose.Column();
        return _scaffold?.Build(content) ?? content;
    }

    internal void Rebuild()
    {
        if (Engine == null) return;
        RootEntityId = Engine.ReplaceActiveTree(() => Body());
        OnRebuildRequested?.Invoke();
    }

    internal int InitialBuild()
    {
        _isStarting = true;
        try
        {
            OnStart();
            _scaffold?.EnsureInitialDestination();
        }
        finally { _isStarting = false; }

        if (ActivePage == null)
            throw new InvalidOperationException("OnStart() must navigate to an initial page or configure a NavigationScaffold.");
        RootEntityId = Engine!.ReplaceTree(() => Body());
        _started = true;
        ActivePage.OnActivated();
        _committedPage = ActivePage;
        return RootEntityId;
    }

    internal void SelectScaffoldDestination(int index, NavigationReselectionBehavior behavior)
    {
        if (_scaffold == null) return;
        if (!_scaffold.Select(index, behavior)) return;
        XenoPage target = ActivePage!;
        PresentNavigation(target, _scaffold.Transition);
    }

    internal void SetWindowWidth(float logicalWidth)
    {
        if (_scaffold?.UpdateWindowWidth(logicalWidth) == true && _started) Rebuild();
    }

    private void OnWindowMetricsChanged(XenoUI.Core.NativeTunnel.NativeWindowMetrics metrics) =>
        SetWindowWidth(metrics.Width);

    internal void HandleForeground()
    {
        if (_disposed || _foreground) return;
        _foreground = true;
        OnForeground();
    }

    internal void HandleBackground()
    {
        if (_disposed || !_foreground) return;
        _foreground = false;
        OnBackground();
    }

    internal void HandleLowMemory() { if (!_disposed) OnLowMemory(); }

    internal void Detach()
    {
        if (_disposed) return;
        if (_foreground) HandleBackground();
        _committedPage?.OnDeactivated();
        foreach (var page in _pages.Values) page.OnDestroy();
        OnDispose();
        _disposed = true;
        if (_windowMetrics != null) _windowMetrics.Changed -= OnWindowMetricsChanged;
        _windowMetrics = null;
        OnRebuildRequested = null;
        Engine = null;
        RootEntityId = -1;
    }

    private void PresentNavigation(XenoPage target, NavTransition transition)
    {
        if (Engine == null) return;
        RootEntityId = Engine.TransitionTo(() => Body(), transition, () =>
        {
            if (!ReferenceEquals(_committedPage, target))
            {
                _committedPage?.OnDeactivated();
                target.OnActivated();
                _committedPage = target;
            }
        });
        OnRebuildRequested?.Invoke();
    }

    private NavTransition ResolveTransition(Type? source, Type target, NavTransition? operation)
    {
        if (operation != null) return operation;
        if (source != null && _pairTransitions.TryGetValue((source, target), out var pair)) return pair;
        if (_pageTransitions.TryGetValue(target, out var page)) return page;
        return _scaffold?.ActiveDestinationTransition ?? _scaffold?.Transition ??
            NavTransitions.PlatformDefault;
    }

    private XenoPage ResolvePage(Type type)
    {
        if (_pages.TryGetValue(type, out var page)) return page;
        throw new InvalidOperationException($"Page {type.Name} not registered. Call Page<{type.Name}>() in OnStart().");
    }

    private object CreateScaffoldStack(Type rootPage)
    {
        var stack = new NavigationStack();
        stack.Entries.Add(new NavigationEntry
        {
            Page = ResolvePage(rootPage), ForwardTransition = NavTransitions.None,
            PopTransition = NavTransitions.PlatformBack
        });
        return stack;
    }
}
