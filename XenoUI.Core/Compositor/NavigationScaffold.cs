using XenoUI.Core.Components.Enums;
using XenoUI.Core.Components.Primary;
using XenoUI.Core.Compositor.Widgets;

namespace XenoUI.Core.Compositor;

public enum NavigationMode : byte { Automatic, BottomBar, Rail, Drawer }
public enum WindowSizeClass : byte { Compact, Medium, Expanded }
public enum NavigationReselectionBehavior : byte { PreserveStack, PopToRoot }
public enum NavigationRootBackBehavior : byte { PlatformDefault, Exit, ReturnToInitialDestination, PreviousDestination }
public enum FloatingActionButtonPlacement : byte { BottomEnd, BottomCenter }
public enum DrawerSlideDirection : byte { FromLeft, FromRight, FromTop, FromBottom }

public static class DrawerTransitions
{
    public static NavTransition Open(DrawerSlideDirection direction = DrawerSlideDirection.FromLeft,
        int duration = 300)
    {
        var (x, y) = Offset(direction);
        return NavTransition.Create()
            .Enter(scene => scene.TranslateX(x, 0, NavEasing.Emphasized)
                .TranslateY(y, 0, NavEasing.Emphasized).Opacity(0.72f, 1, NavEasing.EaseOut))
            .Exit(scene => scene.Opacity(1, 0, NavEasing.EaseOut))
            .Duration(duration).Build();
    }

    public static NavTransition Close(DrawerSlideDirection direction = DrawerSlideDirection.FromLeft,
        int duration = 260)
    {
        var (x, y) = Offset(direction);
        return NavTransition.Create()
            .Enter(scene => scene.Opacity(0, 1, NavEasing.EaseOut))
            .Exit(scene => scene.TranslateX(0, x, NavEasing.Emphasized)
                .TranslateY(0, y, NavEasing.Emphasized).Opacity(1, 0.72f, NavEasing.EaseIn))
            .Duration(duration).Build();
    }

    private static (float X, float Y) Offset(DrawerSlideDirection direction) => direction switch
    {
        DrawerSlideDirection.FromRight => (1, 0),
        DrawerSlideDirection.FromTop => (0, -1),
        DrawerSlideDirection.FromBottom => (0, 1),
        _ => (-1, 0)
    };
}

public static class NavigationFab
{
    public static XenoComponent Standard(IconDef icon, Action onClick,
        uint background = 0xFF6D28D9, uint foreground = 0xFFFFFFFF) =>
        Compose.Box(56, 56, Compose.Icon(icon, 21).TextColor(foreground))
            .Background(background).CornerRadius(19).Elevation(8)
            .CenterContent().Clickable(onClick);

    public static XenoComponent Extended(IconDef icon, string label, Action onClick,
        uint background = 0xFF6D28D9, uint foreground = 0xFFFFFFFF) =>
        Compose.Row(
                Compose.Icon(icon, 19).TextColor(foreground),
                Compose.Text(label, 14).TextColor(foreground))
            .Gap(10).Padding(20, 15).Background(background)
            .CornerRadius(19).Elevation(8).CrossAxis(CrossAxisAlignment.Center)
            .Clickable(onClick);
}

public sealed record NavigationDestination(Type PageType, string Label, IconDef Icon,
    string? Badge = null, NavTransition? Transition = null,
    NavigationSelectionTransition? SelectionTransition = null)
{
    public static NavigationDestination For<TPage>(string label, IconDef icon,
        string? badge = null, NavTransition? transition = null,
        NavigationSelectionTransition? selectionTransition = null)
        where TPage : XenoPage => new(typeof(TPage), label, icon, badge, transition,
            selectionTransition);
}

internal readonly record struct NavigationChromeItemHandles(EntityHandle Surface,
    EntityHandle Indicator, EntityHandle Icon, EntityHandle Label, EntityHandle Badge);

public readonly struct NavigationPresentationContext
{
    private readonly XenoApp _app;
    private readonly NavigationScaffoldState _state;
    public IReadOnlyList<NavigationDestination> Destinations { get; }
    public int SelectedIndex { get; }
    public NavigationMode Mode { get; }
    public WindowSizeClass WindowSizeClass { get; }
    public XenoPage ActivePage { get; }

    internal NavigationPresentationContext(XenoApp app, NavigationScaffoldState state,
        IReadOnlyList<NavigationDestination> destinations, int selectedIndex,
        NavigationMode mode, WindowSizeClass sizeClass, XenoPage activePage)
    {
        _app = app;
        _state = state;
        Destinations = destinations;
        SelectedIndex = selectedIndex;
        Mode = mode;
        WindowSizeClass = sizeClass;
        ActivePage = activePage;
    }

    public void Select(int index, NavigationReselectionBehavior behavior = NavigationReselectionBehavior.PreserveStack) =>
        _state.SelectFromChrome(index, behavior);

    public bool IsDrawerOpen => _state.IsDrawerOpen;

    /// <summary>The scaffold's non-destination bar button, if any.</summary>
    public NavigationAction? CenterAction => _state.CenterAction;
    /// <summary>Row slot of <see cref="CenterAction"/>; -1 places it in the middle of the bar's items.</summary>
    public int CenterActionPosition => _state.CenterActionPosition;
    /// <summary>Bottom area covered by a home indicator or gesture bar, in logical units.</summary>
    public float SafeAreaBottom => _state.SafeAreaBottom;
    /// <summary>Top area under the status bar or a notch, in logical units; a top bar pads by it.</summary>
    public float SafeAreaTop => _state.SafeAreaTop;
    /// <summary>True when scenes are laid out right-to-left.</summary>
    public bool IsRightToLeft => _app.IsRightToLeft;
    public void InvokeCenterAction() => _state.CenterAction?.OnTap();

    /// <summary>
    /// Insets content by this entity's height instead of the whole bar slot, so a
    /// raised button or decoration above the bar overlaps the content.
    /// </summary>
    public XenoComponent ReserveBottomBarBounds(XenoComponent surface)
    {
        _state.ReserveBottomBarBounds(surface);
        return surface;
    }

    /// <summary>
    /// Selection transition for the items this slot registered. It overrides the
    /// mode-level transitions; per-pair and per-destination ones still win.
    /// </summary>
    public void UseSelectionTransition(NavigationSelectionTransition transition) =>
        _state.UseChromeSelectionTransition(transition);

    public void OpenDrawer() => _state.OpenDrawer();
    public void CloseDrawer() => _state.CloseDrawer();
    public void ToggleDrawer() => _state.ToggleDrawer();

    public XenoComponent RegisterItem(int index, XenoComponent surface,
        XenoComponent icon = default, XenoComponent label = default,
        XenoComponent indicator = default, XenoComponent badge = default)
    {
        _state.RegisterChromeItem(index, surface, indicator, icon, label, badge);
        return surface;
    }

    public XenoComponent RegisterFab(XenoComponent fab, params int[] visibleDestinations)
    {
        _state.RegisterFab(fab, visibleDestinations);
        return fab;
    }

    public XenoComponent RegisterSharedIndicator(XenoComponent indicator)
    {
        _state.RegisterSharedIndicator(indicator);
        return indicator;
    }
}

/// <summary>
/// Persistent state for adaptive primary navigation. Destination stacks are
/// created once and are never recreated when the presentation mode changes.
/// UI slots execute only while a scene is composed.
/// </summary>
public sealed class NavigationScaffoldState
{
    private const string DefaultIconFont = "Font Awesome 5 Free-Solid-900";
    private readonly NavigationDestination[] _destinations;
    private readonly Dictionary<(Type From, Type To), (NavTransition Forward, NavTransition Backward)>
        _destinationTransitions = new();
    private readonly Dictionary<(Type From, Type To), NavigationSelectionTransition>
        _selectionTransitions = new();
    private object[]? _stacks;
    private ScaffoldSceneHost? _host;
    private NavigationChromeItemHandles[]? _chromeItems;
    private EntityHandle _fabHandle = EntityHandle.None;
    private EntityHandle _sharedIndicatorHandle = EntityHandle.None;
    private int _reservedBottomBar = -1;
    private NavigationSelectionTransition? _chromeSelectionTransition;
    private float _safeAreaBottom;
    private bool[]? _fabVisible;
    // Registrations of the bottom bar kept visible under an open modal drawer.
    // They are applied separately so they never replace the drawer's own.
    private NavigationChromeItemHandles[]? _underlayItems;
    private bool[]? _underlayFabVisible;
    private EntityHandle _underlayFab = EntityHandle.None;
    private EntityHandle _underlayIndicator = EntityHandle.None;
    private NavigationSelectionTransition? _underlayTransition;
    private Func<Type, object>? _createStack;
    private XenoApp? _app;
    private int _selectedIndex;
    private readonly List<int> _destinationHistory = new();
    private NavigationRootBackBehavior _platformRootBackBehavior = NavigationRootBackBehavior.Exit;
    private bool _isDrawerOpen;
    private int _pendingDestination = -1;
    private NavigationReselectionBehavior _pendingBehavior;
    private long _selectionReadyAt;
    internal bool HasPendingDrawerNavigation => _pendingDestination >= 0;
    public bool DrawerGesturesEnabled { get; init; } = true;
    public DrawerSlideDirection DrawerDirection { get; init; } = DrawerSlideDirection.FromLeft;
    public float DrawerEdgeWidth { get; init; } = 24;
    /// <summary>Pause after the closing animation, before committing a menu selection.</summary>
    public TimeSpan DrawerNavigationDelay { get; init; } = TimeSpan.FromMilliseconds(80);
    private WindowSizeClass _windowSizeClass = WindowSizeClass.Compact;
    private NavTransition _destinationTransition = NavTransitions.FadeThrough();
    private NavTransition _chromeTransition = NavTransitions.ScaleFade(180);
    private NavigationSelectionTransition _selectionTransition =
        NavigationSelectionTransitions.FadeScale();
    private Func<NavigationPresentationContext, XenoComponent>? _drawer;
    private NavTransition _drawerOpenTransition = DrawerTransitions.Open();
    private NavTransition _drawerCloseTransition = DrawerTransitions.Close();

    public NavigationScaffoldState(params NavigationDestination[] destinations)
    {
        if (destinations is not { Length: > 0 })
            throw new ArgumentException("At least one navigation destination is required.", nameof(destinations));
        _destinations = (NavigationDestination[])destinations.Clone();
        if (_destinations.Select(x => x.PageType).Distinct().Count() != _destinations.Length)
            throw new ArgumentException("Navigation destination page types must be unique.", nameof(destinations));
    }

    public IReadOnlyList<NavigationDestination> Destinations => _destinations;
    public int SelectedIndex => _selectedIndex;
    public bool IsDrawerOpen => _isDrawerOpen;
    public NavigationMode Mode { get; init; } = NavigationMode.Automatic;
    /// <summary>Allows a modal drawer opened explicitly alongside BottomBar or Rail.</summary>
    public bool EnableModalDrawer { get; init; }
    public int InitialDestinationIndex { get; init; }
    public NavigationRootBackBehavior RootBackBehavior { get; init; } = NavigationRootBackBehavior.PlatformDefault;
    public NavigationReselectionBehavior ReselectionBehavior { get; init; } = NavigationReselectionBehavior.PreserveStack;
    public NavTransition DestinationTransition
    {
        get => _destinationTransition;
        init => _destinationTransition = value ?? throw new ArgumentNullException(nameof(value));
    }
    /// <summary>Compatibility alias for <see cref="DestinationTransition"/>.</summary>
    public NavTransition Transition
    {
        get => _destinationTransition;
        init => _destinationTransition = value ?? throw new ArgumentNullException(nameof(value));
    }
    /// <summary>
    /// Animates custom BottomBar, Rail, Drawer and FAB replacements when their
    /// cold-path presentation is rebuilt. The transition is compiled once and
    /// evaluated as numeric tracks by the renderer.
    /// </summary>
    public NavTransition ChromeTransition
    {
        get => _chromeTransition;
        init => _chromeTransition = value ?? throw new ArgumentNullException(nameof(value));
    }
    public NavigationSelectionTransition SelectionTransition
    {
        get => _selectionTransition;
        init => _selectionTransition = value ?? throw new ArgumentNullException(nameof(value));
    }
    public NavigationSelectionTransition? BottomBarSelectionTransition { get; init; }
    public NavigationSelectionTransition? RailSelectionTransition { get; init; }
    public NavigationSelectionTransition? DrawerSelectionTransition { get; init; }
    public NavTransition DrawerOpenTransition
    {
        get => _drawerOpenTransition;
        init => _drawerOpenTransition = value ?? throw new ArgumentNullException(nameof(value));
    }
    public NavTransition DrawerCloseTransition
    {
        get => _drawerCloseTransition;
        init => _drawerCloseTransition = value ?? throw new ArgumentNullException(nameof(value));
    }
    public bool ReducedMotion { get; set; }
    /// <summary>Hides bottom navigation and its FAB while IME is visible, without rebuilding either scene.</summary>
    public bool HideBottomBarWhenKeyboardVisible { get; init; } = true;
    public Func<NavigationPresentationContext, XenoComponent>? BottomBar { get; init; }

    /// <summary>
    /// Top app bar owned by the scaffold: fixed above the page (it never scrolls with it), beside
    /// the rail, under the drawer, and rebuilt whenever the active page changes. The slot reads
    /// <see cref="NavigationPresentationContext.ActivePage"/> to decide its content; returning
    /// <see cref="XenoComponent.None"/> shows no bar for that page, and the page then uses the full height.
    /// </summary>
    public Func<NavigationPresentationContext, XenoComponent>? TopBar { get; init; }
    internal bool HasTopBar => TopBar != null;

    internal XenoComponent BuildTopBar()
    {
        var app = _app ?? throw new InvalidOperationException("NavigationScaffold is not attached.");
        var context = new NavigationPresentationContext(app, this, _destinations,
            _selectedIndex, EffectiveMode, _windowSizeClass, app.ActivePage!);
        return TopBar!(context);
    }
    public Func<NavigationPresentationContext, XenoComponent>? NavigationRail { get; init; }
    public Func<NavigationPresentationContext, XenoComponent>? Drawer
    {
        get => _drawer;
        init => _drawer = value;
    }
    /// <summary>Compatibility alias. Drawers are modal overlays in V1.</summary>
    public Func<NavigationPresentationContext, XenoComponent>? PermanentDrawer
    {
        get => _drawer;
        init => _drawer = value;
    }
    public Func<NavigationPresentationContext, XenoComponent>? FloatingActionButton { get; init; }
    public FloatingActionButtonPlacement FabPlacement { get; init; } =
        FloatingActionButtonPlacement.BottomEnd;
    /// <summary>Gap in logical pixels between the FAB row and the top of the
    /// bottom-bar slot, including its margins/padding. Applied only in BottomBar mode.</summary>
    public float FabBottomBarGap { get; init; } = 16;

    /// <summary>
    /// A bar button that runs an action rather than selecting a destination. The
    /// default bottom bar becomes <see cref="NavigationBars.Docked"/> when it is set.
    /// </summary>
    public NavigationAction? CenterAction { get; init; }
    /// <summary>Row slot of <see cref="CenterAction"/>; -1 (default) is the middle.</summary>
    public int CenterActionPosition { get; init; } = -1;
    /// <summary>Appearance of the default docked bar used with <see cref="CenterAction"/>.</summary>
    public DockedNavigationBarStyle? DockedBarStyle { get; init; }
    public float SafeAreaBottom => _safeAreaBottom;
    private float _safeAreaTop;
    public float SafeAreaTop => _safeAreaTop;

    internal bool UpdateSafeAreaTop(float inset)
    {
        inset = float.IsFinite(inset) ? Math.Max(0, inset) : 0;
        if (Math.Abs(inset - _safeAreaTop) < 0.5f) return false;
        _safeAreaTop = inset;
        return true;
    }

    internal object? ActiveStack => _stacks?[_selectedIndex];
    internal DestinationSceneRecord ActiveScene => _host!.Destinations[_selectedIndex];
    internal NavTransition? ActiveDestinationTransition => _destinations[_selectedIndex].Transition;
    public WindowSizeClass WindowSizeClass => _windowSizeClass;
    public NavigationMode EffectiveMode => Mode != NavigationMode.Automatic ? Mode : _windowSizeClass switch
    {
        WindowSizeClass.Compact => NavigationMode.BottomBar,
        WindowSizeClass.Medium => NavigationMode.Rail,
        _ => NavigationMode.Drawer
    };

    public void SelectDestination(int index,
        NavigationReselectionBehavior behavior = NavigationReselectionBehavior.PreserveStack)
    {
        if (_app == null) throw new InvalidOperationException("NavigationScaffold is not attached.");
        SelectFromChrome(index, behavior);
    }

    public void OpenDrawer()
    {
        CancelPendingDrawerNavigation();
        SetDrawerOpen(true);
    }
    public void CloseDrawer() => SetDrawerOpen(false);
    public void ToggleDrawer()
    {
        if (_isDrawerOpen) CloseDrawer(); else OpenDrawer();
    }

    internal void SelectFromChrome(int index, NavigationReselectionBehavior behavior)
    {
        if ((uint)index >= (uint)_destinations.Length) throw new ArgumentOutOfRangeException(nameof(index));
        if (HasPendingDrawerNavigation) return;
        if (_isDrawerOpen)
        {
            _pendingDestination = index;
            _pendingBehavior = behavior;
            Volatile.Write(ref _selectionReadyAt, 0);
            CloseDrawer();
            if (_app!.Engine?.IsChromeTransitionActive != true && DrawerNavigationDelay == TimeSpan.Zero)
                CommitPendingDrawerNavigation();
            return;
        }
        _app!.SelectScaffoldDestination(index, behavior);
    }

    internal void AdvancePendingDrawerNavigation(long now, bool closing)
    {
        if (IsPendingDrawerNavigationReady(now, closing)) CommitPendingDrawerNavigation();
    }

    // Numeric scheduler work only; structural navigation runs on the control thread.
    // Called from the render thread too: the deadline is published once with a
    // compare-exchange so it never races the control thread resetting it.
    internal bool IsPendingDrawerNavigationReady(long now, bool closing)
    {
        if (!HasPendingDrawerNavigation || closing) return false;
        long readyAt = Volatile.Read(ref _selectionReadyAt);
        if (readyAt == 0)
        {
            long candidate = now + (long)(DrawerNavigationDelay.TotalSeconds * System.Diagnostics.Stopwatch.Frequency);
            readyAt = Interlocked.CompareExchange(ref _selectionReadyAt, candidate, 0);
            if (readyAt == 0) readyAt = candidate;
        }
        return now >= readyAt;
    }

    private void CommitPendingDrawerNavigation()
    {
        int index = _pendingDestination;
        var behavior = _pendingBehavior;
        CancelPendingDrawerNavigation();
        if (_app?.Engine != null)
        {
            _app.SelectScaffoldDestination(index, behavior);
            _app.NotifyScaffoldControlStateChanged();
        }
    }

    internal void CancelPendingDrawerNavigation()
    {
        _pendingDestination = -1;
        Volatile.Write(ref _selectionReadyAt, 0);
    }
    internal void OpenDrawerForGesture()
    {
        CancelPendingDrawerNavigation();
        _isDrawerOpen = true;
        _app?.RebuildScaffoldChrome(NavTransitions.None);
    }
    internal void CloseDrawerAfterGesture()
    {
        _isDrawerOpen = false;
        _app?.RebuildScaffoldChrome(NavTransitions.None);
    }

    internal bool TryCloseDrawer()
    {
        if (HasPendingDrawerNavigation)
        {
            CancelPendingDrawerNavigation();
            _app?.NotifyScaffoldControlStateChanged();
            return true;
        }
        if (!_isDrawerOpen) return false;
        CloseDrawer();
        return true;
    }

    private NavigationRootBackBehavior EffectiveRootBackBehavior =>
        RootBackBehavior != NavigationRootBackBehavior.PlatformDefault ? RootBackBehavior :
        _platformRootBackBehavior;

    internal bool CanGoBackAtRoot => EffectiveRootBackBehavior switch
    {
        NavigationRootBackBehavior.ReturnToInitialDestination => _selectedIndex != InitialDestinationIndex,
        NavigationRootBackBehavior.PreviousDestination => _destinationHistory.Count > 0,
        _ => false
    };

    internal bool TryGoBackAtRoot()
    {
        if (!CanGoBackAtRoot) return false;
        int target = InitialDestinationIndex;
        if (EffectiveRootBackBehavior == NavigationRootBackBehavior.PreviousDestination)
        {
            target = _destinationHistory[^1];
            _destinationHistory.RemoveAt(_destinationHistory.Count - 1);
        }
        // Back consumes history rather than recording another forward selection.
        _returningToDestination = true;
        try { _app!.SelectScaffoldDestination(target, NavigationReselectionBehavior.PreserveStack); }
        finally { _returningToDestination = false; }
        return true;
    }

    private bool _returningToDestination;

    /// <summary>Overrides the primary-navigation transition for one ordered pair.</summary>
    public void TransitionFromTo<TFrom, TTo>(NavTransition forward, NavTransition backward)
        where TFrom : XenoPage where TTo : XenoPage
    {
        ArgumentNullException.ThrowIfNull(forward);
        ArgumentNullException.ThrowIfNull(backward);
        _destinationTransitions[(typeof(TFrom), typeof(TTo))] = (forward, backward);
        _destinationTransitions[(typeof(TTo), typeof(TFrom))] = (backward, forward);
    }

    public void SelectionTransitionFromTo<TFrom, TTo>(
        NavigationSelectionTransition transition)
        where TFrom : XenoPage where TTo : XenoPage
    {
        ArgumentNullException.ThrowIfNull(transition);
        _selectionTransitions[(typeof(TFrom), typeof(TTo))] = transition;
    }

    internal void Attach(XenoApp app, Func<Type, object> createStack, Func<Type, XenoPage> resolvePage)
    {
        if (!float.IsFinite(FabBottomBarGap) || FabBottomBarGap < 0)
            throw new ArgumentOutOfRangeException(nameof(FabBottomBarGap));
        if (DrawerNavigationDelay < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(DrawerNavigationDelay));
        if (!float.IsFinite(DrawerEdgeWidth) || DrawerEdgeWidth <= 0) throw new ArgumentOutOfRangeException(nameof(DrawerEdgeWidth));
        if (!Enum.IsDefined(DrawerDirection)) throw new ArgumentOutOfRangeException(nameof(DrawerDirection));
        if ((uint)InitialDestinationIndex >= (uint)_destinations.Length)
            throw new ArgumentOutOfRangeException(nameof(InitialDestinationIndex));
        if (CenterActionPosition < -1 || CenterActionPosition > _destinations.Length)
            throw new ArgumentOutOfRangeException(nameof(CenterActionPosition));
        if (!Enum.IsDefined(RootBackBehavior))
            throw new ArgumentOutOfRangeException(nameof(RootBackBehavior));
        if (_app != null && !ReferenceEquals(_app, app))
            throw new InvalidOperationException("This NavigationScaffoldState is already attached to another app.");
        if (_app == null) _selectedIndex = InitialDestinationIndex;
        _app = app;
        _platformRootBackBehavior = app.Native.Get<XenoUI.Core.NativeTunnel.INavigationPlatformCapability>()?
            .ReturnsToInitialDestination == true
            ? NavigationRootBackBehavior.ReturnToInitialDestination : NavigationRootBackBehavior.Exit;
        _createStack = createStack;
        _stacks ??= new object[_destinations.Length];
        _host ??= new ScaffoldSceneHost(Enumerable.Range(0, _destinations.Length)
            .Select(index => new DestinationSceneRecord(index, _destinations[index].PageType))
            .ToArray());
        _chromeItems ??= new NavigationChromeItemHandles[_destinations.Length];
        _fabVisible ??= new bool[_destinations.Length];
        for (int i = 0; i < _destinations.Length; i++) resolvePage(_destinations[i].PageType);
    }

    internal void EnsureInitialDestination() => EnsureStack(_selectedIndex);

    internal bool Select(int index, NavigationReselectionBehavior behavior, out int previousIndex,
        out bool popToRoot)
    {
        previousIndex = _selectedIndex;
        popToRoot = false;
        if ((uint)index >= (uint)_destinations.Length)
            throw new ArgumentOutOfRangeException(nameof(index));
        if (index == _selectedIndex)
        {
            var effective = behavior == NavigationReselectionBehavior.PreserveStack ? ReselectionBehavior : behavior;
            if (effective != NavigationReselectionBehavior.PopToRoot) return false;
            popToRoot = true;
            return true;
        }
        EnsureStack(index);
        if (!_returningToDestination && EffectiveRootBackBehavior == NavigationRootBackBehavior.PreviousDestination)
        {
            // Unique MRU history is bounded by destination count, never by tap count.
            _destinationHistory.Remove(index);
            _destinationHistory.Remove(previousIndex);
            _destinationHistory.Add(previousIndex);
        }
        _selectedIndex = index;
        _host!.PreviousDestinationId = previousIndex;
        _host.ActiveDestinationId = index;
        return true;
    }

    internal DestinationSceneRecord SceneAt(int index) => _host!.Destinations[index];
    internal void SetChromeScene(RetainedSceneHandle scene) => _host!.SharedScaffoldChromeScene = scene;

    internal NavTransition ResolveDestinationTransition(int from, int to)
    {
        Type source = _destinations[from].PageType;
        Type target = _destinations[to].PageType;
        if (_destinationTransitions.TryGetValue((source, target), out var pair))
            return pair.Forward;
        NavTransition selected = _destinations[to].Transition ?? _destinationTransition;
        return to >= from ? selected : selected.Reversed();
    }

    /// <summary>
    /// Rebuilds the bar, rail or drawer slot on the UI thread, for slots that read
    /// app state such as a theme or language. Pages and stacks are untouched.
    /// </summary>
    public void RefreshChrome() => _app?.RebuildScaffoldChrome();

    internal bool UpdateSafeAreaBottom(float inset)
    {
        inset = float.IsFinite(inset) ? Math.Max(0, inset) : 0;
        if (Math.Abs(inset - _safeAreaBottom) < 0.5f) return false;
        _safeAreaBottom = inset;
        return true;
    }

    internal bool UpdateWindowWidth(float width)
    {
        WindowSizeClass next = width < 600 ? WindowSizeClass.Compact :
            width < 840 ? WindowSizeClass.Medium : WindowSizeClass.Expanded;
        if (next == _windowSizeClass) return false;
        var before = EffectiveMode;
        _windowSizeClass = next;
        if (EffectiveMode != NavigationMode.Drawer && !EnableModalDrawer) _isDrawerOpen = false;
        return before != EffectiveMode;
    }

    internal float ContentInset => EffectiveMode switch
    {
        NavigationMode.Rail => 92,
        _ => 0
    };
    internal XenoComponent BuildChrome()
    {
        var app = _app ?? throw new InvalidOperationException("NavigationScaffold is not attached.");
        app.Engine!.ConfigureDrawer(this);
        app.Engine!.ConfigureScaffoldKeyboardChrome(
            HideBottomBarWhenKeyboardVisible && EffectiveMode == NavigationMode.BottomBar && !_isDrawerOpen);
        ClearChromeRegistrations();
        app.Engine.ConfigureScaffoldContent(EffectiveMode, ContentOverlaysNavigationBar);
        var context = new NavigationPresentationContext(app, this, _destinations,
            _selectedIndex, _isDrawerOpen ? NavigationMode.Drawer : EffectiveMode, _windowSizeClass, app.ActivePage!);
        if (_isDrawerOpen) return BuildDrawerOpenChrome(context);
        if (EffectiveMode == NavigationMode.BottomBar)
        {
            var bar = BuildContentBottomBar(context);
            var row = FloatingActionButton == null ? XenoComponent.None :
                BuildFabRow(context).Margin(Spacing.Only(right: 20, bottom: FabBottomBarGap));
            return Compose.Column(Compose.Spacer(), row, bar)
                .CrossAxis(CrossAxisAlignment.Stretch);
        }
        XenoComponent body = EffectiveMode switch
        {
            NavigationMode.Rail => Compose.Row(BuildRail(context), Compose.Spacer())
                .CrossAxis(CrossAxisAlignment.Stretch),
            NavigationMode.Drawer => BuildDrawerOverlay(context),
            _ => BuildDrawerOverlay(context)
        };
        if (FloatingActionButton == null) return body;
        var fabRow = BuildFabRow(context);
        return Compose.ZStack(body, Compose.Column(
                Compose.Spacer(),
                fabRow.CrossAxis(CrossAxisAlignment.End))
            .Padding(Spacing.Only(right: 20, bottom: 20))
            .CrossAxis(CrossAxisAlignment.Stretch))
            .CrossAxis(CrossAxisAlignment.Stretch);
    }

    /// <summary>
    /// With a bottom bar, a modal drawer opens over the bar: the scrim dims it
    /// instead of exposing the host background where the bar was (a flat grey
    /// block). The bar is rebuilt beneath the scrim with its own registrations.
    /// </summary>
    private XenoComponent BuildDrawerOpenChrome(in NavigationPresentationContext drawerContext)
    {
        if (EffectiveMode != NavigationMode.BottomBar) return BuildDrawerOverlay(drawerContext);
        var app = _app!;
        var barContext = new NavigationPresentationContext(app, this, _destinations,
            _selectedIndex, EffectiveMode, _windowSizeClass, app.ActivePage!);
        var drawerItems = _chromeItems;
        var drawerFabVisible = _fabVisible;
        _chromeItems = new NavigationChromeItemHandles[_destinations.Length];
        _fabVisible = new bool[_destinations.Length];
        XenoComponent bar, row;
        try
        {
            bar = BuildContentBottomBar(barContext);
            row = FloatingActionButton == null ? XenoComponent.None :
                BuildFabRow(barContext).Margin(Spacing.Only(right: 20, bottom: FabBottomBarGap));
        }
        finally
        {
            _underlayItems = _chromeItems;
            _underlayFabVisible = _fabVisible;
            _underlayFab = _fabHandle;
            _underlayIndicator = _sharedIndicatorHandle;
            _underlayTransition = _chromeSelectionTransition;
            _chromeItems = drawerItems;
            _fabVisible = drawerFabVisible;
            _fabHandle = EntityHandle.None;
            _sharedIndicatorHandle = EntityHandle.None;
            _chromeSelectionTransition = null;
        }
        var underlay = Compose.Column(Compose.Spacer(), row, bar)
            .CrossAxis(CrossAxisAlignment.Stretch);
        return Compose.ZStack(underlay, BuildDrawerOverlay(drawerContext))
            .CrossAxis(CrossAxisAlignment.Stretch);
    }

    private XenoComponent BuildFabRow(in NavigationPresentationContext context)
    {
        var fab = FloatingActionButton!(context);
        return (FabPlacement == FloatingActionButtonPlacement.BottomCenter
            ? Compose.Row(Compose.Spacer(), fab, Compose.Spacer())
            : Compose.Row(Compose.Spacer(), fab)).CrossAxis(CrossAxisAlignment.End);
    }

    /// <summary>Opt in to edge-to-edge content behind the bottom navigation bar.</summary>
    public bool ContentOverlaysNavigationBar { get; init; }

    private XenoComponent BuildContentBottomBar(in NavigationPresentationContext context)
    {
        var bar = BuildBottomBar(context);
        _app!.Engine!.RegisterScaffoldBottomBar(_reservedBottomBar >= 0 ? _reservedBottomBar : bar.Id);
        return bar;
    }

    internal void AnimateChromeSelection(int previousIndex, int selectedIndex)
    {
        var engine = _app?.Engine;
        if (engine == null || _chromeItems == null) return;
        var transition = ResolveSelectionTransition(previousIndex, selectedIndex);
        bool fabVisible = _fabVisible != null && _fabVisible[selectedIndex];
        engine.BeginNavigationSelection(_chromeItems[previousIndex],
            _chromeItems[selectedIndex], _sharedIndicatorHandle, _fabHandle,
            fabVisible, transition,
            ReducedMotion);
    }

    internal void InitializeChromeSelection()
    {
        var engine = _app?.Engine;
        if (engine == null || _chromeItems == null) return;
        var transition = ResolveSelectionTransition(_selectedIndex, _selectedIndex);
        bool fabVisible = _fabVisible != null && _fabVisible[_selectedIndex];
        for (int i = 0; i < _chromeItems.Length; i++)
            engine.ApplyNavigationSelectionState(_chromeItems[i], _sharedIndicatorHandle,
                _fabHandle,
                i == _selectedIndex, fabVisible, transition);
        InitializeUnderlaySelection();
    }

    private void InitializeUnderlaySelection()
    {
        var engine = _app?.Engine;
        if (engine == null || _underlayItems == null) return;
        Type page = _destinations[_selectedIndex].PageType;
        var transition = _selectionTransitions.TryGetValue((page, page), out var pair) ? pair
            : _destinations[_selectedIndex].SelectionTransition is { } destination ? destination
            : _underlayTransition ?? BottomBarSelectionTransition ?? _selectionTransition;
        bool fabVisible = _underlayFabVisible != null && _underlayFabVisible[_selectedIndex];
        for (int i = 0; i < _underlayItems.Length; i++)
            engine.ApplyNavigationSelectionState(_underlayItems[i], _underlayIndicator,
                _underlayFab, i == _selectedIndex, fabVisible, transition);
    }

    internal NavigationSelectionTransition ResolveSelectionTransition(int from, int to)
    {
        Type source = _destinations[from].PageType;
        Type target = _destinations[to].PageType;
        if (_selectionTransitions.TryGetValue((source, target), out var pair)) return pair;
        if (_destinations[to].SelectionTransition is { } destination) return destination;
        if (_chromeSelectionTransition != null) return _chromeSelectionTransition;
        return (_isDrawerOpen ? NavigationMode.Drawer : EffectiveMode) switch
        {
            NavigationMode.BottomBar when BottomBarSelectionTransition != null =>
                BottomBarSelectionTransition,
            NavigationMode.Rail when RailSelectionTransition != null => RailSelectionTransition,
            NavigationMode.Drawer when DrawerSelectionTransition != null =>
                DrawerSelectionTransition,
            _ => _selectionTransition
        };
    }

    internal void RegisterChromeItem(int index, XenoComponent surface,
        XenoComponent indicator, XenoComponent icon, XenoComponent label,
        XenoComponent badge)
    {
        if ((uint)index >= (uint)_destinations.Length)
            throw new ArgumentOutOfRangeException(nameof(index));
        var engine = _app?.Engine ?? throw new InvalidOperationException(
            "Chrome handles can only be registered while the scaffold is composed.");
        // XenoComponent.None converts to id 0: never let an absent slot target
        // whichever entity happens to own slab index 0.
        _chromeItems![index] = new NavigationChromeItemHandles(
            HandleOf(engine, surface), HandleOf(engine, indicator),
            HandleOf(engine, icon), HandleOf(engine, label),
            HandleOf(engine, badge));
    }

    internal void RegisterFab(XenoComponent fab, int[] visibleDestinations)
    {
        var engine = _app?.Engine ?? throw new InvalidOperationException(
            "The FAB can only be registered while the scaffold is composed.");
        _fabHandle = HandleOf(engine, fab);
        Array.Clear(_fabVisible!);
        if (visibleDestinations.Length == 0)
        {
            Array.Fill(_fabVisible!, true);
            return;
        }
        for (int i = 0; i < visibleDestinations.Length; i++)
        {
            int destination = visibleDestinations[i];
            if ((uint)destination >= (uint)_destinations.Length)
                throw new ArgumentOutOfRangeException(nameof(visibleDestinations));
            _fabVisible![destination] = true;
        }
    }

    internal void ReserveBottomBarBounds(XenoComponent surface)
    {
        if (_app?.Engine == null) throw new InvalidOperationException(
            "Bar bounds can only be reserved while the scaffold is composed.");
        _reservedBottomBar = surface.IsNone ? -1 : surface.Id;
    }

    internal void UseChromeSelectionTransition(NavigationSelectionTransition transition) =>
        _chromeSelectionTransition = transition ?? throw new ArgumentNullException(nameof(transition));

    internal void RegisterSharedIndicator(XenoComponent indicator)
    {
        var engine = _app?.Engine ?? throw new InvalidOperationException(
            "The shared indicator can only be registered while the scaffold is composed.");
        _sharedIndicatorHandle = HandleOf(engine, indicator);
    }

    private void ClearChromeRegistrations()
    {
        if (_chromeItems != null) Array.Clear(_chromeItems);
        if (_fabVisible != null) Array.Clear(_fabVisible);
        _fabHandle = EntityHandle.None;
        _sharedIndicatorHandle = EntityHandle.None;
        _reservedBottomBar = -1;
        _chromeSelectionTransition = null;
        _underlayItems = null;
        _underlayFabVisible = null;
        _underlayFab = EntityHandle.None;
        _underlayIndicator = EntityHandle.None;
        _underlayTransition = null;
    }

    private XenoComponent BuildBottomBar(in NavigationPresentationContext context)
    {
        if (BottomBar != null) return BottomBar(context);
        if (CenterAction != null) return NavigationBars.Docked(context, DockedBarStyle);
        var items = new XenoComponent[_destinations.Length];
        for (int i = 0; i < items.Length; i++)
            items[i] = BuildItem(i, vertical: true, drawer: false, expand: true);
        return Compose.Row(items).Height(72 + _safeAreaBottom)
            .Padding(Spacing.Only(8, 7, 8, 7 + _safeAreaBottom)).Gap(4)
            .Background(0xFFFFFFFF).CrossAxis(CrossAxisAlignment.Stretch);
    }

    private XenoComponent BuildRail(in NavigationPresentationContext context)
    {
        if (NavigationRail != null) return NavigationRail(context);
        var items = new XenoComponent[_destinations.Length + 1];
        items[0] = Compose.Icon(new IconDef("\uf1b2", DefaultIconFont), 24)
            .TextColor(0xFF6D28D9).Margin(Spacing.Only(bottom: 16));
        for (int i = 0; i < _destinations.Length; i++)
            items[i + 1] = BuildItem(i, vertical: true, drawer: false, expand: false);
        return Compose.Column(items).Width(92).Padding(10, 18).Gap(8)
            .Background(0xFFFFFFFF).CrossAxis(CrossAxisAlignment.Stretch);
    }

    private XenoComponent BuildDrawer(in NavigationPresentationContext context)
    {
        if (_drawer != null) return _drawer(context);
        var items = new XenoComponent[_destinations.Length + 1];
        items[0] = Compose.Column(
            Compose.Text("XenoUI", 22).TextColor(0xFF211047),
            Compose.Text("Navigation", 12).TextColor(0xFF6B7280)).Gap(3)
            .Margin(Spacing.Only(bottom: 18));
        for (int i = 0; i < _destinations.Length; i++)
            items[i + 1] = BuildItem(i, vertical: false, drawer: true, expand: false);
        return Compose.Column(items).Width(280).Padding(18, 24).Gap(8)
            .Background(0xFFF8F7FC).CrossAxis(CrossAxisAlignment.Stretch);
    }

    private XenoComponent BuildDrawerOverlay(in NavigationPresentationContext context)
    {
        if (!_isDrawerOpen)
        {
            var menu = Compose.Box(48, 48,
                    Compose.Icon(new IconDef("\uf0c9", DefaultIconFont), 20)
                        .TextColor(0xFFFFFFFF))
                .Background(0xFF211047).CornerRadius(15).Elevation(6)
                .CenterContent().Clickable(ToggleDrawer);
            return Compose.Column(
                    Compose.Row(menu, Compose.Spacer()),
                    Compose.Spacer())
                .Padding(Spacing.Only(left: 16, top: 16))
                .CrossAxis(CrossAxisAlignment.Stretch);
        }

        var scrim = Compose.Box().Background(0x66000000).Clickable(CloseDrawer)
            .AlignSelf(CrossAxisAlignment.Stretch);
        var panel = BuildDrawer(context);
        var drawerLayer = (DrawerDirection == DrawerSlideDirection.FromRight
                ? Compose.Row(Compose.Spacer(), panel) : Compose.Row(panel, Compose.Spacer()))
            .CrossAxis(CrossAxisAlignment.Stretch)
            .AlignSelf(CrossAxisAlignment.Stretch);
        _app!.Engine!.RegisterDrawerVisuals(panel, scrim);
        return Compose.ZStack(scrim, drawerLayer)
            .CrossAxis(CrossAxisAlignment.Stretch);
    }

    private void SetDrawerOpen(bool open)
    {
        if ((EffectiveMode != NavigationMode.Drawer && !EnableModalDrawer) || _isDrawerOpen == open) return;
        _isDrawerOpen = open;
        _app?.RebuildScaffoldChrome(open ? _drawerOpenTransition : _drawerCloseTransition,
            EffectiveMode != NavigationMode.BottomBar ? XenoUI.Core.Pillars.XenoEngine.ChromeBackdrop.None
                : open ? XenoUI.Core.Pillars.XenoEngine.ChromeBackdrop.Outgoing : XenoUI.Core.Pillars.XenoEngine.ChromeBackdrop.Incoming);
    }

    private XenoComponent BuildItem(int index, bool vertical, bool drawer, bool expand)
    {
        var destination = _destinations[index];
        bool selected = index == _selectedIndex;
        uint foreground = selected ? 0xFF5B21B6 : 0xFF6B7280;
        var icon = Compose.Icon(destination.Icon, drawer ? 20 : 22).TextColor(foreground);
        var label = Compose.Text(destination.Label, drawer ? 14 : 11).TextColor(foreground);
        var badge = destination.Badge == null ? XenoComponent.None
            : Compose.Text(destination.Badge, 10).TextColor(0xFFFFFFFF)
                .Background(0xFFDC2626).CornerRadius(10).Padding(7, 3);
        XenoComponent content = vertical
            ? Compose.Column(icon, label).Gap(3).CenterContent()
            : Compose.Row(icon, label, Compose.Spacer(), badge)
                .Gap(12).CrossAxis(CrossAxisAlignment.Center);
        var surface = content.FlexGrow(expand ? 1 : 0).Padding(drawer ? 14 : 7, drawer ? 12 : 5)
            .Background(selected ? 0xFFEDE9FE : 0x00FFFFFF).CornerRadius(16)
            .Clickable(() => SelectFromChrome(index, ReselectionBehavior));
        var engine = _app?.Engine;
        if (engine != null && _chromeItems != null)
            _chromeItems[index] = new NavigationChromeItemHandles(
                HandleOf(engine, surface), EntityHandle.None,
                HandleOf(engine, icon), HandleOf(engine, label),
                HandleOf(engine, badge));
        return surface;
    }

    private static EntityHandle HandleOf(XenoUI.Core.Pillars.XenoEngine engine, XenoComponent component) =>
        component.IsNone ? EntityHandle.None : engine.GetEntityHandle(component.Id);

    private void EnsureStack(int index) =>
        _stacks![index] ??= _createStack!(_destinations[index].PageType);
}

/// <summary>Cold-path metadata for one mounted primary destination.</summary>
internal sealed class DestinationSceneRecord
{
    internal DestinationSceneRecord(int destinationId, Type rootPageType)
    {
        DestinationId = destinationId;
        RootPageType = rootPageType;
    }

    internal int DestinationId { get; }
    internal int StackId => DestinationId;
    internal Type RootPageType { get; }
    internal RetainedSceneHandle Scene { get; set; } = RetainedSceneHandle.None;
    internal bool IsMounted => Scene.IsValid;
    internal bool IsInteractive { get; set; }
    internal DestinationLifecycleState LifecycleState { get; set; } = DestinationLifecycleState.Unmounted;
    internal SceneVisualState VisualState = SceneVisualState.Identity;
    internal float LastViewportWidth;
    internal float LastViewportHeight;
}

internal enum DestinationLifecycleState : byte { Unmounted, Inactive, Active }

/// <summary>
/// Cold-path owner of persistent primary destinations and the shared scaffold
/// chrome. Frame code consumes only the engine's dense scene records.
/// </summary>
internal sealed class ScaffoldSceneHost
{
    internal ScaffoldSceneHost(DestinationSceneRecord[] destinations) =>
        Destinations = destinations;

    internal int ActiveDestinationId;
    internal int PreviousDestinationId = -1;
    internal DestinationSceneRecord[] Destinations { get; }
    internal RetainedSceneHandle SharedScaffoldChromeScene = RetainedSceneHandle.None;
}
