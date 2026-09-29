using XenoUI.Core.Components.Enums;
using XenoUI.Core.Components.Primary;
using XenoUI.Core.Compositor.Widgets;

namespace XenoUI.Core.Compositor;

public enum NavigationMode : byte { Automatic, BottomBar, Rail, Drawer }
public enum WindowSizeClass : byte { Compact, Medium, Expanded }
public enum NavigationReselectionBehavior : byte { PreserveStack, PopToRoot }
public enum FloatingActionButtonPlacement : byte { BottomEnd, BottomCenter }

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
    string? Badge = null, NavTransition? Transition = null)
{
    public static NavigationDestination For<TPage>(string label, IconDef icon,
        string? badge = null, NavTransition? transition = null)
        where TPage : XenoPage => new(typeof(TPage), label, icon, badge, transition);
}

public readonly struct NavigationPresentationContext
{
    private readonly XenoApp _app;
    public IReadOnlyList<NavigationDestination> Destinations { get; }
    public int SelectedIndex { get; }
    public NavigationMode Mode { get; }
    public WindowSizeClass WindowSizeClass { get; }
    public XenoPage ActivePage { get; }

    internal NavigationPresentationContext(XenoApp app,
        IReadOnlyList<NavigationDestination> destinations, int selectedIndex,
        NavigationMode mode, WindowSizeClass sizeClass, XenoPage activePage)
    {
        _app = app;
        Destinations = destinations;
        SelectedIndex = selectedIndex;
        Mode = mode;
        WindowSizeClass = sizeClass;
        ActivePage = activePage;
    }

    public void Select(int index, NavigationReselectionBehavior behavior = NavigationReselectionBehavior.PreserveStack) =>
        _app.SelectScaffoldDestination(index, behavior);
}

/// <summary>
/// Persistent state for adaptive primary navigation. Destination stacks are
/// created once and are never recreated when the presentation mode changes.
/// UI slots execute only while a scene is composed.
/// </summary>
public sealed class NavigationScaffoldState
{
    private readonly record struct ChromeItemHandles(
        EntityHandle Surface, EntityHandle Icon, EntityHandle Label);

    private const string DefaultIconFont = "Font Awesome 5 Free-Solid-900";
    private readonly NavigationDestination[] _destinations;
    private readonly Dictionary<(Type From, Type To), (NavTransition Forward, NavTransition Backward)>
        _destinationTransitions = new();
    private object[]? _stacks;
    private ScaffoldSceneHost? _host;
    private ChromeItemHandles[]? _chromeItems;
    private Func<Type, object>? _createStack;
    private XenoApp? _app;
    private int _selectedIndex;
    private WindowSizeClass _windowSizeClass = WindowSizeClass.Compact;
    private NavTransition _destinationTransition = NavTransitions.FadeThrough();
    private NavTransition _chromeTransition = NavTransitions.ScaleFade(180);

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
    public NavigationMode Mode { get; init; } = NavigationMode.Automatic;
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
    public Func<NavigationPresentationContext, XenoComponent>? BottomBar { get; init; }
    public Func<NavigationPresentationContext, XenoComponent>? NavigationRail { get; init; }
    public Func<NavigationPresentationContext, XenoComponent>? PermanentDrawer { get; init; }
    public Func<NavigationPresentationContext, XenoComponent>? FloatingActionButton { get; init; }
    public FloatingActionButtonPlacement FabPlacement { get; init; } =
        FloatingActionButtonPlacement.BottomEnd;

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
        _app.SelectScaffoldDestination(index, behavior);
    }

    /// <summary>Overrides the primary-navigation transition for one ordered pair.</summary>
    public void TransitionFromTo<TFrom, TTo>(NavTransition forward, NavTransition backward)
        where TFrom : XenoPage where TTo : XenoPage
    {
        ArgumentNullException.ThrowIfNull(forward);
        ArgumentNullException.ThrowIfNull(backward);
        _destinationTransitions[(typeof(TFrom), typeof(TTo))] = (forward, backward);
        _destinationTransitions[(typeof(TTo), typeof(TFrom))] = (backward, forward);
    }

    internal void Attach(XenoApp app, Func<Type, object> createStack, Func<Type, XenoPage> resolvePage)
    {
        if (_app != null && !ReferenceEquals(_app, app))
            throw new InvalidOperationException("This NavigationScaffoldState is already attached to another app.");
        _app = app;
        _createStack = createStack;
        _stacks ??= new object[_destinations.Length];
        _host ??= new ScaffoldSceneHost(Enumerable.Range(0, _destinations.Length)
            .Select(index => new DestinationSceneRecord(index, _destinations[index].PageType))
            .ToArray());
        _chromeItems ??= new ChromeItemHandles[_destinations.Length];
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

    internal bool UpdateWindowWidth(float width)
    {
        WindowSizeClass next = width < 600 ? WindowSizeClass.Compact :
            width < 840 ? WindowSizeClass.Medium : WindowSizeClass.Expanded;
        if (next == _windowSizeClass) return false;
        var before = EffectiveMode;
        _windowSizeClass = next;
        return before != EffectiveMode;
    }

    internal float ContentInset => EffectiveMode switch
    {
        NavigationMode.Rail => 92,
        NavigationMode.Drawer => 280,
        _ => 0
    };
    internal bool RequiresChromeRecompositionForSelection => BottomBar != null ||
        NavigationRail != null || PermanentDrawer != null || FloatingActionButton != null;

    internal XenoComponent BuildChrome()
    {
        var app = _app ?? throw new InvalidOperationException("NavigationScaffold is not attached.");
        var context = new NavigationPresentationContext(app, _destinations,
            _selectedIndex, EffectiveMode, _windowSizeClass, app.ActivePage!);
        XenoComponent body = EffectiveMode switch
        {
            NavigationMode.Rail => Compose.Row(BuildRail(context), Compose.Spacer())
                .CrossAxis(CrossAxisAlignment.Stretch),
            NavigationMode.Drawer => Compose.Row(BuildDrawer(context), Compose.Spacer())
                .CrossAxis(CrossAxisAlignment.Stretch),
            _ => Compose.Column(Compose.Spacer(), BuildBottomBar(context))
                .CrossAxis(CrossAxisAlignment.Stretch)
        };
        if (FloatingActionButton == null) return body;
        var fab = FloatingActionButton(context);
        var fabRow = FabPlacement == FloatingActionButtonPlacement.BottomCenter
            ? Compose.Row(Compose.Spacer(), fab, Compose.Spacer())
            : Compose.Row(Compose.Spacer(), fab);
        return Compose.ZStack(body, Compose.Column(
                Compose.Spacer(),
                fabRow.CrossAxis(CrossAxisAlignment.End))
            .Padding(Spacing.Only(right: 20,
                bottom: EffectiveMode == NavigationMode.BottomBar ? 94 : 20))
            .CrossAxis(CrossAxisAlignment.Stretch))
            .CrossAxis(CrossAxisAlignment.Stretch);
    }

    internal void UpdateChromeSelection()
    {
        var engine = _app?.Engine;
        if (engine == null || _chromeItems == null || BottomBar != null ||
            NavigationRail != null || PermanentDrawer != null) return;
        for (int i = 0; i < _chromeItems.Length; i++)
        {
            bool selected = i == _selectedIndex;
            uint foreground = selected ? 0xFF5B21B6 : 0xFF6B7280;
            ref readonly var item = ref _chromeItems[i];
            if (engine.IsAlive(item.Surface)) engine.SetColor(item.Surface.Id,
                selected ? 0xFFEDE9FE : 0x00FFFFFF);
            if (engine.IsAlive(item.Icon))
            {
                engine.XenoUICacheMemory.Texts.Get(item.Icon.Id).TextColor = foreground;
                engine.MarkDirty(item.Icon.Id, LayoutDirtyFlags.Visual);
            }
            if (engine.IsAlive(item.Label))
            {
                engine.XenoUICacheMemory.Texts.Get(item.Label.Id).TextColor = foreground;
                engine.MarkDirty(item.Label.Id, LayoutDirtyFlags.Visual);
            }
        }
    }

    private XenoComponent BuildBottomBar(in NavigationPresentationContext context)
    {
        if (BottomBar != null) return BottomBar(context);
        var items = new XenoComponent[_destinations.Length];
        for (int i = 0; i < items.Length; i++)
            items[i] = BuildItem(i, vertical: true, drawer: false, expand: true);
        return Compose.Row(items).Height(72).Padding(8, 7).Gap(4)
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
        if (PermanentDrawer != null) return PermanentDrawer(context);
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

    private XenoComponent BuildItem(int index, bool vertical, bool drawer, bool expand)
    {
        var destination = _destinations[index];
        bool selected = index == _selectedIndex;
        uint foreground = selected ? 0xFF5B21B6 : 0xFF6B7280;
        var icon = Compose.Icon(destination.Icon, drawer ? 20 : 22).TextColor(foreground);
        var label = Compose.Text(destination.Label, drawer ? 14 : 11).TextColor(foreground);
        XenoComponent content = vertical
            ? Compose.Column(icon, label).Gap(3).CenterContent()
            : Compose.Row(icon, label, Compose.Spacer(), destination.Badge == null
                ? XenoComponent.None
                : Compose.Text(destination.Badge, 10).TextColor(0xFFFFFFFF)
                    .Background(0xFFDC2626).CornerRadius(10).Padding(7, 3))
                .Gap(12).CrossAxis(CrossAxisAlignment.Center);
        var surface = content.FlexGrow(expand ? 1 : 0).Padding(drawer ? 14 : 7, drawer ? 12 : 5)
            .Background(selected ? 0xFFEDE9FE : 0x00FFFFFF).CornerRadius(16)
            .Clickable(() => _app!.SelectScaffoldDestination(index, ReselectionBehavior));
        var engine = _app?.Engine;
        if (engine != null && _chromeItems != null)
            _chromeItems[index] = new ChromeItemHandles(engine.GetEntityHandle(surface),
                engine.GetEntityHandle(icon), engine.GetEntityHandle(label));
        return surface;
    }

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
