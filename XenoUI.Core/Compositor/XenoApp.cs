using XenoUI.Core.Compositor.Widgets;
using XenoUI.Core.Components.Primary;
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
        internal RetainedSceneHandle Scene = RetainedSceneHandle.None;
        internal NavigationArguments? Arguments;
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
    private NavigationEntry? _committedEntry;
    private XenoUI.Core.NativeTunnel.IWindowMetricsCapability? _windowMetrics;

    private NavigationStack ActiveStack => _scaffold?.ActiveStack as NavigationStack ?? _defaultStack;
    /// <summary>True when the active stack holds a pushed page that Back would pop.</summary>
    internal bool CanPopPage => ActiveStack.Entries.Count > 1;
    private NavigationEntry? ActiveEntry => ActiveStack.Entries.Count == 0
        ? null : ActiveStack.Entries[^1];
    public XenoPage? ActivePage => ActiveStack.Entries.Count == 0 ? null : ActiveStack.Entries[^1].Page;
    public bool CanGoBack => _scaffold?.IsDrawerOpen == true || _scaffold?.HasPendingDrawerNavigation == true || ActiveStack.Entries.Count > 1
        || _scaffold?.CanGoBackAtRoot == true;

    private XenoUI.Core.Components.Enums.FlowDirection _flowDirection;

    /// <summary>
    /// Reading direction of every scene. <c>Inherit</c> (the default) follows the
    /// device locale through <see cref="XenoUI.Core.NativeTunnel.ILayoutDirectionCapability"/>,
    /// and is left-to-right on hosts that do not report one. Subtrees can still
    /// override it with <c>.FlowDirection(...)</c>.
    /// </summary>
    public XenoUI.Core.Components.Enums.FlowDirection FlowDirection
    {
        get => _flowDirection;
        set
        {
            if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
            _flowDirection = value;
            ApplyFlowDirection();
        }
    }

    /// <summary>The direction scenes are laid out with once <see cref="FlowDirection"/> is resolved.</summary>
    public bool IsRightToLeft => ResolveFlowDirection() == XenoUI.Core.Components.Enums.FlowDirection.RightToLeft;

    private XenoUI.Core.Components.Enums.FlowDirection ResolveFlowDirection() =>
        _flowDirection != XenoUI.Core.Components.Enums.FlowDirection.Inherit ? _flowDirection :
        Native.Get<XenoUI.Core.NativeTunnel.ILayoutDirectionCapability>()?.IsRightToLeft == true
            ? XenoUI.Core.Components.Enums.FlowDirection.RightToLeft
            : XenoUI.Core.Components.Enums.FlowDirection.LeftToRight;

    private void ApplyFlowDirection() => Engine?.SetFlowDirection(ResolveFlowDirection());
    private void OnLocaleDirectionChanged(bool _) => ApplyFlowDirection();

    public virtual void OnStart() { }

    /// <summary>
    /// True when this instance only hosts design-time previews (Visual Studio
    /// "XenoUI Preview"): it was constructed, <see cref="OnStart"/> never ran,
    /// there is no engine, navigation or device, and native services are stand-ins.
    /// Test it to skip network or other side effects in code previews reach.
    /// </summary>
    public bool IsPreview { get; private set; }

    /// <summary>
    /// Called instead of <see cref="OnStart"/> when the app hosts previews. Prepare
    /// here the state your pages read (sample data, models) — without network or
    /// navigation. <c>Native</c> already exposes the preview services (UI dispatcher,
    /// window metrics, layout direction, clipboard); media and keyboard are absent.
    /// </summary>
    protected virtual void OnPreview() { }

    /// <summary>Design-time host: no engine, no start, navigation disabled; see <see cref="IsPreview"/>.</summary>
    internal void AttachForPreview()
    {
        IsPreview = true;
        _controlThreadId = Environment.CurrentManagedThreadId;
        OnPreview();
    }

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
        bool scaffoldReducedMotion = scaffold.ReducedMotion;
        var motion = Native.Get<XenoUI.Core.NativeTunnel.IMotionPreferencesCapability>();
        scaffold.ReducedMotion = scaffoldReducedMotion || motion?.ReducedMotion == true;
        if (motion != null)
            motion.Changed += reduced => scaffold.ReducedMotion = scaffoldReducedMotion || reduced;
        _windowMetrics = Native.Get<XenoUI.Core.NativeTunnel.IWindowMetricsCapability>();
        if (_windowMetrics != null)
        {
            _windowMetrics.Changed -= OnWindowMetricsChanged;
            _windowMetrics.Changed += OnWindowMetricsChanged;
            if (_windowMetrics.Current.Width > 0)
                scaffold.UpdateWindowWidth(_windowMetrics.Current.Width);
            scaffold.UpdateSafeAreaBottom(_windowMetrics.Current.SafeAreaBottom);
        }
    }

    public void Navigate<TPage>() where TPage : XenoPage => Navigate<TPage>(new NavigationOptions());
    public void Navigate<TPage>(NavTransition transition, NavTransition? popTransition = null)
        where TPage : XenoPage =>
        Navigate<TPage>(new NavigationOptions { Transition = transition, PopTransition = popTransition });

    public void Navigate<TPage>(NavigationOptions options) where TPage : XenoPage
    {
        ArgumentNullException.ThrowIfNull(options);
        if (IsPreview) return; // previews are static: nowhere to navigate to
        XenoPage target = ResolvePage(typeof(TPage));
        NavigateCore(target, options, null);
    }

    /// <summary>Typed payload owned by this stack entry; restored when returning to it.</summary>
    public void Navigate<TPage, TArguments>(TArguments arguments, NavigationOptions? options = null)
        where TPage : XenoPage<TArguments>
    {
        if (IsPreview) return;
        NavigateCore(ResolvePage(typeof(TPage)), options ?? new NavigationOptions(),
            new NavigationArguments<TArguments>(arguments));
    }

    public void Navigate<TPage, TArguments>(TArguments arguments, NavTransition transition,
        NavTransition? popTransition = null) where TPage : XenoPage<TArguments> =>
        Navigate<TPage, TArguments>(arguments,
            new NavigationOptions { Transition = transition, PopTransition = popTransition });

    private void NavigateCore(XenoPage target, NavigationOptions options, NavigationArguments? arguments)
    {
        if (MarshalToControlThread(() => NavigateCore(target, options, arguments))) return;
        ResolveInteractiveBack();
        arguments?.Apply(target);
        var stack = ActiveStack;
        XenoPage? source = stack.Entries.Count == 0 ? null : stack.Entries[^1].Page;
        NavTransition forward = ResolveTransition(source?.GetType(), target.GetType(), options.Transition);
        NavTransition pop = options.PopTransition ?? forward.Reversed();
        var entry = new NavigationEntry { Page = target, ForwardTransition = forward, PopTransition = pop,
            Arguments = arguments };
        stack.Entries.Add(entry);
        if (!_isStarting)
        {
            if (_scaffold == null) PresentNavigation(target, forward);
            else PresentRetainedNavigation(entry, target, forward, destroyOutgoing: false);
        }
    }

    public void GoBack()
    {
        if (IsPreview) return;
        if (!MarshalToControlThread(GoBack)) TryGoBack();
    }
    public void OpenNavigationDrawer()
    {
        if (!IsPreview) _scaffold?.OpenDrawer();
    }


    // ─── Interactive back ──────────────────────────────────────────

    private sealed class InteractiveBack
    {
        internal required NavigationStack Stack;
        internal required NavigationEntry Outgoing;
        internal required NavigationEntry Target;
        internal bool RebuildDeferred;
    }

    private InteractiveBack? _interactiveBack;

    /// <summary>True between <see cref="BeginInteractiveBack"/> and <see cref="EndInteractiveBack"/>.</summary>
    public bool IsInteractiveBackActive => _interactiveBack != null;

    /// <summary>
    /// Starts a pop whose transition follows <see cref="UpdateInteractiveBack"/>
    /// instead of the clock. False (nothing started) when the pop cannot be
    /// scrubbed: no previous page, an open drawer or an instant transition; the
    /// caller should fall back to <see cref="TryGoBack"/>.
    /// </summary>
    public bool BeginInteractiveBack()
    {
        if (IsPreview || Engine == null || _isStarting) return false;
        if (IsOffControlThread)
            throw new InvalidOperationException("BeginInteractiveBack must run on the UI thread.");
        ResolveInteractiveBack();
        if (_scaffold?.IsDrawerOpen == true || _scaffold?.HasPendingDrawerNavigation == true) return false;
        var stack = ActiveStack;
        if (stack.Entries.Count <= 1) return false;
        var outgoing = stack.Entries[^1];
        if (outgoing.PopTransition.Duration <= TimeSpan.Zero) return false;
        stack.Entries.RemoveAt(stack.Entries.Count - 1);
        var targetEntry = stack.Entries[^1];
        var target = targetEntry.Page;
        targetEntry.Arguments?.Apply(target);
        _interactiveBack = new InteractiveBack { Stack = stack, Outgoing = outgoing, Target = targetEntry };
        if (_scaffold == null) PresentNavigation(target, outgoing.PopTransition, scrub: true);
        else PresentRetainedNavigation(targetEntry, target, outgoing.PopTransition,
            destroyOutgoing: true, outgoing.Scene, scrub: true);
        return true;
    }

    /// <summary>Sets the pop progress, 0 (outgoing page fully shown) to 1 (previous page shown).</summary>
    public void UpdateInteractiveBack(float progress)
    {
        if (_interactiveBack == null) return;
        Engine?.SetNavigationScrubProgress(progress);
    }

    /// <summary>
    /// Releases the gesture. Commit completes the pop (the entry is gone for good);
    /// cancel restores the stack, the page arguments and the retained scenes as
    /// they were before <see cref="BeginInteractiveBack"/>.
    /// </summary>
    public void EndInteractiveBack(bool commit)
    {
        var pending = _interactiveBack;
        if (pending == null) return;
        _interactiveBack = null;
        var engine = Engine;
        if (engine == null || _disposed) return;
        if (commit)
        {
            // Implicit lazy states composed for the popped entry die with it.
            engine.ReleaseCompositionOwner(pending.Outgoing);
            if (!engine.EndNavigationScrub(commit: true))
                CommitNavigation(pending.Target.Page);
        }
        else
        {
            pending.Stack.Entries.Add(pending.Outgoing);
            pending.Outgoing.Arguments?.Apply(pending.Outgoing.Page);
            if (!engine.EndNavigationScrub(commit: false))
            {
                // The transition was already torn down; the outgoing scene is gone
                // only when the engine replaced it, so rebuild what is active.
                Rebuild();
            }
            else
            {
                if (_scaffold != null) _scaffold.ActiveScene.Scene = pending.Outgoing.Scene;
                RootEntityId = engine.ActiveSceneHandle.Root.Id;
            }
            OnRebuildRequested?.Invoke();
        }
        if (pending.RebuildDeferred) Rebuild();
    }

    // Programmatic navigation while a finger is down ends the gesture first.
    private void ResolveInteractiveBack()
    {
        if (_interactiveBack != null) EndInteractiveBack(commit: false);
    }

    public bool TryGoBack()
    {
        if (IsPreview) return false;
        if (IsOffControlThread)
            throw new InvalidOperationException(
                "TryGoBack must run on the UI thread; use GoBack() from other threads.");
        ResolveInteractiveBack();
        if (_scaffold?.TryCloseDrawer() == true) return true;
        var stack = ActiveStack;
        if (stack.Entries.Count <= 1) return _scaffold?.TryGoBackAtRoot() == true;
        var outgoing = stack.Entries[^1];
        stack.Entries.RemoveAt(stack.Entries.Count - 1);
        // Implicit lazy states composed for the popped entry die with it.
        Engine?.ReleaseCompositionOwner(outgoing);
        var targetEntry = stack.Entries[^1];
        var target = targetEntry.Page;
        targetEntry.Arguments?.Apply(target);
        if (!_isStarting)
        {
            if (_scaffold == null) PresentNavigation(target, outgoing.PopTransition);
            else PresentRetainedNavigation(targetEntry, target, outgoing.PopTransition,
                destroyOutgoing: true, outgoing.Scene);
        }
        return true;
    }

    // Navigation stacks and the committed page are owned by the thread that built
    // the app. Hosts with a UI dispatcher get calls from other threads (thread-pool
    // continuations, timers) re-posted to it instead of racing a tap.
    private int _controlThreadId;

    private bool IsOffControlThread => _controlThreadId != 0 &&
        Engine?.ControlDispatcher != null &&
        Environment.CurrentManagedThreadId != _controlThreadId;

    private bool MarshalToControlThread(Action action)
    {
        if (!IsOffControlThread) return false;
        Engine!.ControlDispatcher!.Post(action);
        return true;
    }

    public virtual XenoComponent Body()
    {
        return ActivePage?.Body() ?? Compose.Column();
    }

    internal void Rebuild()
    {
        if (Engine == null) return;
        // Typically called after an await without a synchronization context.
        if (MarshalToControlThread(Rebuild)) return;
        if (_interactiveBack != null)
        {
            // Replacing the tree would end the scrubbed transition under the finger.
            _interactiveBack.RebuildDeferred = true;
            return;
        }
        RootEntityId = Engine.ReplaceActiveTree(() => Body(), ActiveEntry);
        if (_scaffold != null)
        {
            ActiveEntry!.Scene = Engine.ActiveSceneHandle;
            _scaffold.ActiveScene.Scene = Engine.ActiveSceneHandle;
        }
        OnRebuildRequested?.Invoke();
    }

    internal int InitialBuild()
    {
        _controlThreadId = Environment.CurrentManagedThreadId;
        // Before OnStart: pages composed there already measure in the final direction.
        if (Native.Get<XenoUI.Core.NativeTunnel.ILayoutDirectionCapability>() is { } locale)
        {
            locale.Changed -= OnLocaleDirectionChanged;
            locale.Changed += OnLocaleDirectionChanged;
        }
        ApplyFlowDirection();
        _isStarting = true;
        try
        {
            OnStart();
            _scaffold?.EnsureInitialDestination();
        }
        finally { _isStarting = false; }

        if (ActivePage == null)
            throw new InvalidOperationException("OnStart() must navigate to an initial page or configure a NavigationScaffold.");
        if (_scaffold == null)
        {
            RootEntityId = Engine!.ReplaceTree(() => Body(), ActiveEntry);
        }
        else
        {
            var content = Engine!.MountRetainedScene(() => Body(), interactive: true,
                owner: ActiveEntry);
            ActiveEntry!.Scene = content;
            _scaffold.ActiveScene.Scene = content;
            _scaffold.ActiveScene.IsInteractive = true;
            _scaffold.ActiveScene.LifecycleState = DestinationLifecycleState.Active;
            RootEntityId = Engine.ActivateRetainedScene(RetainedSceneHandle.None,
                content, NavTransitions.None, static () => { });
            var chrome = Engine.MountRetainedScene(() => _scaffold.BuildChrome(), interactive: true,
                owner: _scaffold);
            _scaffold.SetChromeScene(chrome);
            Engine.AttachScaffoldChrome(chrome, _scaffold.ContentInset);
            _scaffold.InitializeChromeSelection();
        }
        _started = true;
        ActivePage.OnActivated();
        _committedPage = ActivePage;
        _committedEntry = ActiveEntry;
        return RootEntityId;
    }

    internal void SelectScaffoldDestination(int index, NavigationReselectionBehavior behavior)
    {
        if (IsPreview) return;
        if (_scaffold == null) return;
        ResolveInteractiveBack();
        if (!_scaffold.Select(index, behavior, out int previousIndex, out bool popToRoot)) return;
        XenoPage target = ActivePage!;
        if (popToRoot)
        {
            PopActiveScaffoldStackToRoot();
            return;
        }
        ActiveEntry!.Arguments?.Apply(target);

        var outgoing = _scaffold.SceneAt(previousIndex);
        var incoming = _scaffold.SceneAt(index);
        if (!incoming.IsMounted)
        {
            incoming.Scene = Engine!.MountRetainedScene(() => target.Body(), interactive: false,
                owner: ActiveEntry);
            ActiveEntry!.Scene = incoming.Scene;
        }
        outgoing.IsInteractive = false;
        outgoing.LifecycleState = DestinationLifecycleState.Inactive;
        incoming.IsInteractive = true;
        incoming.LifecycleState = DestinationLifecycleState.Active;
        _scaffold.AnimateChromeSelection(previousIndex, index);
        NavTransition transition = _scaffold.ResolveDestinationTransition(previousIndex, index);
        RootEntityId = Engine!.ActivateRetainedScene(outgoing.Scene, incoming.Scene,
            transition, NavigationCommit(target));
        OnRebuildRequested?.Invoke();
    }

    internal void SetWindowWidth(float logicalWidth)
    {
        if (_scaffold?.UpdateWindowWidth(logicalWidth) == true && _started && Engine != null)
        {
            var chrome = Engine.ReplaceScaffoldChrome(() => _scaffold.BuildChrome(),
                _scaffold.ContentInset, _scaffold.ChromeTransition);
            _scaffold.SetChromeScene(chrome);
            _scaffold.InitializeChromeSelection();
            OnRebuildRequested?.Invoke();
        }
    }

    internal void RebuildScaffoldChrome(NavTransition? transition = null,
        XenoEngine.ChromeBackdrop backdrop = XenoEngine.ChromeBackdrop.None)
    {
        if (_scaffold == null || !_started || Engine == null) return;
        var chrome = Engine.ReplaceScaffoldChrome(() => _scaffold.BuildChrome(),
            _scaffold.ContentInset, transition ?? _scaffold.ChromeTransition,
            backdrop);
        _scaffold.SetChromeScene(chrome);
        _scaffold.InitializeChromeSelection();
        OnRebuildRequested?.Invoke();
    }

    internal void NotifyScaffoldControlStateChanged() => OnRebuildRequested?.Invoke();

    private void OnWindowMetricsChanged(XenoUI.Core.NativeTunnel.NativeWindowMetrics metrics)
    {
        if (_scaffold == null) return;
        // A new safe area changes the bar's padding: one rebuild covers both.
        bool insetChanged = _scaffold.UpdateSafeAreaBottom(metrics.SafeAreaBottom);
        bool modeChanged = _scaffold.UpdateWindowWidth(metrics.Width);
        if (modeChanged) RebuildScaffoldChrome();
        else if (insetChanged) RebuildScaffoldChrome(NavTransitions.None);
    }

    internal void HandleForeground()
    {
        if (_disposed || _foreground) return;
        _foreground = true;
        Engine?.SetHostVisible(true);
        OnForeground();
    }

    internal void HandleBackground()
    {
        if (_disposed || !_foreground) return;
        _scaffold?.CancelPendingDrawerNavigation();
        Engine?.HandlePointerCancel();
        Engine?.SetHostVisible(false);
        _foreground = false;
        OnBackground();
    }

    internal void HandleLowMemory()
    {
        if (_disposed) return;
        Engine?.TrimRenderCaches();
        OnLowMemory();
    }

    internal void Detach()
    {
        if (_disposed) return;
        _scaffold?.CancelPendingDrawerNavigation();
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

    private void PresentNavigation(XenoPage target, NavTransition transition, bool scrub = false)
    {
        if (Engine == null) return;
        RootEntityId = Engine.TransitionTo(() => Body(), transition, NavigationCommit(target),
            ActiveEntry, scrub);
        if (_scaffold != null)
        {
            ActiveEntry!.Scene = Engine.ActiveSceneHandle;
            _scaffold.ActiveScene.Scene = Engine.ActiveSceneHandle;
        }
        OnRebuildRequested?.Invoke();
    }

    private void PresentRetainedNavigation(NavigationEntry incomingEntry, XenoPage target,
        NavTransition transition, bool destroyOutgoing,
        RetainedSceneHandle explicitOutgoing = default, bool scrub = false)
    {
        if (Engine == null || _scaffold == null) return;
        RetainedSceneHandle outgoing = explicitOutgoing.IsValid
            ? explicitOutgoing : _scaffold.ActiveScene.Scene;
        if (!incomingEntry.Scene.IsValid)
            incomingEntry.Scene = Engine.MountRetainedScene(() => target.Body(), interactive: false,
                owner: incomingEntry);
        _scaffold.ActiveScene.Scene = incomingEntry.Scene;
        RootEntityId = Engine.ActivateRetainedScene(outgoing, incomingEntry.Scene,
            transition, NavigationCommit(target), destroyOutgoing, scrub);
        OnRebuildRequested?.Invoke();
    }

    private void PopActiveScaffoldStackToRoot()
    {
        if (Engine == null || _scaffold == null) return;
        var stack = ActiveStack;
        if (stack.Entries.Count <= 1) return;
        NavigationEntry outgoing = stack.Entries[^1];
        NavigationEntry root = stack.Entries[0];
        root.Arguments?.Apply(root.Page);
        for (int i = 1; i < stack.Entries.Count - 1; i++)
        {
            Engine.DestroyRetainedScene(stack.Entries[i].Scene);
            Engine.ReleaseCompositionOwner(stack.Entries[i]);
        }
        Engine.ReleaseCompositionOwner(outgoing);
        stack.Entries.RemoveRange(1, stack.Entries.Count - 1);
        _scaffold.ActiveScene.Scene = root.Scene;
        RootEntityId = Engine.ActivateRetainedScene(outgoing.Scene, root.Scene,
            outgoing.PopTransition, NavigationCommit(root.Page), destroyOutgoing: true);
        OnRebuildRequested?.Invoke();
    }

    private void CommitNavigation(XenoPage target)
    {
        if (_disposed || !ReferenceEquals(ActivePage, target)) return;
        if (ReferenceEquals(_committedPage, target) && ReferenceEquals(_committedEntry, ActiveEntry)) return;
        _committedPage?.OnDeactivated();
        target.OnActivated();
        _committedPage = target;
        _committedEntry = ActiveEntry;
    }

    private Action NavigationCommit(XenoPage target)
    {
        // Captured on the cold path. Deferred GL completions must not activate
        // a popped entry, including two entries sharing one persistent page.
        var entry = ActiveEntry;
        return () =>
        {
            if (!_disposed && ReferenceEquals(ActiveEntry, entry)) CommitNavigation(target);
        };
    }

    private NavTransition ResolveTransition(Type? source, Type target, NavTransition? operation)
    {
        if (operation != null) return operation;
        if (source != null && _pairTransitions.TryGetValue((source, target), out var pair)) return pair;
        if (_pageTransitions.TryGetValue(target, out var page)) return page;
        return NavTransitions.PlatformDefault;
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
