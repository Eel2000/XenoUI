using SkiaSharp;
using XenoUI.Core.Compositor;
using XenoUI.Core.Compositor.Widgets;
using XenoUI.Core.Components.Enums;
using XenoUI.Core.NativeTunnel;
using XenoUI.Core.Pillars;

internal static class DockedBarTests
{
    // 360×800 viewport, 64dp bar, 58dp button centred on the bar's top edge
    // (y = 736), five equal slots of (360 - 16) / 5 = 68.8dp.
    private const float BarTop = 736, SlotWidth = 68.8f;
    private static float SlotCenter(int slot) => 8 + SlotWidth * (slot + 0.5f);

    /// <summary>The action takes the middle slot, runs on tap and never becomes the selection.</summary>
    internal static void CenterActionIsNotADestination()
    {
        using var engine = new XenoEngine();
        var app = new DockedApp { Engine = engine };
        app.InitialBuild();
        Refresh(engine);

        Tap(engine, 180, BarTop - 24);   // the part of the button above the bar
        Equal(1, app.ActionTaps, "Raised part of the button did not run the action");
        Equal(0, app.Navigation.SelectedIndex, "The action changed the selection");
        Tap(engine, 180, BarTop + 32);   // inside the cradle, below the button
        Equal(1, app.ActionTaps, "The cradle around the button is a touch target");
        Equal(0, app.Navigation.SelectedIndex, "The cradle selected a destination");

        int[] expected = { 0, 1, -1, 2, 3 };
        for (int slot = 0; slot < 5; slot++)
        {
            if (expected[slot] < 0) continue;
            Tap(engine, SlotCenter(slot), 790);
            Equal(expected[slot], app.Navigation.SelectedIndex, $"Slot {slot} selected the wrong destination");
        }
        Equal(1, app.ActionTaps, "A destination tap ran the action");
        Equal(0xFFF5B301u, LabelColor(engine, "حسابي"), "The selected label was not tinted");
        Equal(DockedNavigationBarStyle.Default.UnselectedColor, LabelColor(engine, "الرئيسية"),
            "The previously selected label kept its tint");

        // Content ends at the bar's top edge; the raised button overlaps it.
        Near(BarTop, engine.XenoUICacheMemory.Transforms.Get(app.RootEntityId).Height,
            "Content was inset by the raised button");

        for (int i = 0; i < 30; i++) Refresh(engine);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++) Refresh(engine);
        Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before, "The shaped bar allocated on stable frames");
    }

    /// <summary>In right-to-left the first destination is on the right; the action stays centred.</summary>
    internal static void DockedBarMirrors()
    {
        using var engine = new XenoEngine();
        var app = new DockedApp { Engine = engine, FlowDirection = FlowDirection.RightToLeft };
        app.InitialBuild();
        Refresh(engine);
        int[] expected = { 3, 2, -1, 1, 0 };
        for (int slot = 0; slot < 5; slot++)
        {
            if (expected[slot] < 0) continue;
            Tap(engine, SlotCenter(slot), 790);
            Equal(expected[slot], app.Navigation.SelectedIndex, $"RTL slot {slot} selected the wrong destination");
        }
        Tap(engine, 180, BarTop - 24);
        Equal(1, app.ActionTaps, "The centred action moved in RTL");
    }

    /// <summary>The bar pads its content by the safe area and follows its changes.</summary>
    internal static void SafeAreaPadsTheBar()
    {
        using var engine = new XenoEngine();
        var app = new DockedApp { Engine = engine };
        var metrics = new WindowMetricsCapability();
        metrics.Update(360, 800, 1, safeAreaBottom: 34);
        app.Native.Register<IWindowMetricsCapability>(metrics);
        app.InitialBuild();
        Refresh(engine);
        Near(800 - 64 - 34, engine.XenoUICacheMemory.Transforms.Get(app.RootEntityId).Height,
            "The safe area was not added under the bar");
        Tap(engine, SlotCenter(1), 800 - 34 - 20);
        Equal(1, app.Navigation.SelectedIndex, "Items are not above the safe area");

        metrics.Update(360, 800, 1, safeAreaBottom: 0);
        Refresh(engine);
        Near(BarTop, engine.XenoUICacheMemory.Transforms.Get(app.RootEntityId).Height,
            "The bar did not follow a new safe area");
        Equal(1, app.Navigation.SelectedIndex, "Rebuilding the bar lost the selection");
    }

    /// <summary>A shape is the touch area: the notch and a custom outline exclude their cut-outs.</summary>
    internal static void ShapesDefineTouchArea()
    {
        using var engine = new XenoEngine();
        int notched = 0, triangle = 0;
        engine.ReplaceTree(() => Compose.Column(
            Compose.Box(200, 100).Background(0xFF000000)
                .Shape(XenoShapes.TopNotch(30, topCornerRadius: 12)).Clickable(() => notched++),
            Compose.Box(200, 100).Background(0xFF000000)
                .Shape(XenoShape.Create((path, w, h) =>
                {
                    path.MoveTo(0, h);
                    path.LineTo(w / 2, 0);
                    path.LineTo(w, h);
                    path.Close();
                })).Clickable(() => triangle++)));
        Refresh(engine);
        Tap(engine, 100, 10);            // inside the notch
        Tap(engine, 2, 2);               // outside the rounded corner
        Equal(0, notched, "The notch or the corner received a tap");
        Tap(engine, 20, 60);
        Equal(1, notched, "The bar body did not receive a tap");
        Tap(engine, 10, 110);            // top-left corner, outside the triangle
        Equal(0, triangle, "The custom outline did not exclude its corner");
        Tap(engine, 100, 180);
        Equal(1, triangle, "The custom outline did not receive a tap");
        Throws(() => XenoShapes.TopNotch(-1), "A negative notch radius was accepted");
        Throws(() => XenoShapes.TopNotch(10, notchCenterX: 2), "A notch outside the bar was accepted");
    }

    private sealed class DockedApp : XenoApp
    {
        internal int ActionTaps;
        public NavigationScaffoldState Navigation { get; private set; } = null!;
        public override void OnStart()
        {
            Page<PageA>(); Page<PageB>(); Page<PageC>(); Page<PageD>();
            Navigation = new NavigationScaffoldState(
                NavigationDestination.For<PageA>("الرئيسية", new IconDef("A", "test")),
                NavigationDestination.For<PageB>("الأقسام", new IconDef("B", "test")),
                NavigationDestination.For<PageC>("المفضلة", new IconDef("C", "test")),
                NavigationDestination.For<PageD>("حسابي", new IconDef("D", "test")))
            {
                Mode = NavigationMode.BottomBar,
                DestinationTransition = NavTransitions.None,
                ChromeTransition = NavTransitions.None,
                CenterAction = new NavigationAction(new IconDef("+", "test"), () => ActionTaps++),
                DockedBarStyle = new DockedNavigationBarStyle
                    { SelectedColor = 0xFFF5B301, AnimateSelection = false }
            };
            UseNavigationScaffold(Navigation);
        }
    }
    public sealed class PageA : XenoPage { public override XenoComponent Body() => Compose.Column(); }
    public sealed class PageB : XenoPage { public override XenoComponent Body() => Compose.Column(); }
    public sealed class PageC : XenoPage { public override XenoComponent Body() => Compose.Column(); }
    public sealed class PageD : XenoPage { public override XenoComponent Body() => Compose.Column(); }

    private static readonly SKBitmap Bitmap = new(360, 800);
    private static readonly SKCanvas Canvas = new(Bitmap);
    private static void Refresh(XenoEngine engine) => engine.Refresh(Canvas, 360, 800);
    private static void Tap(XenoEngine engine, float x, float y)
    {
        engine.HandlePointerDown(x, y);
        engine.HandlePointerUp(x, y);
        Refresh(engine);
    }
    private static uint LabelColor(XenoEngine engine, string label)
    {
        var cache = engine.XenoUICacheMemory;
        for (int id = 0; id < cache.EntityCount; id++)
        {
            ref var text = ref cache.Texts.Get(id);
            if (cache.EntityStates.Get(id).IsAlive && text.StringId >= 0 && cache.Strings.Get(text.StringId) == label)
                return text.TextColor;
        }
        throw new InvalidOperationException($"Label {label} not found");
    }
    private static void Near(float expected, float actual, string message) =>
        Check(Math.Abs(expected - actual) < 0.01f, $"{message} (expected {expected}, got {actual})");
    private static void Equal<T>(T expected, T actual, string message) =>
        Check(EqualityComparer<T>.Default.Equals(expected, actual), $"{message} (expected {expected}, got {actual})");
    private static void Throws(Action action, string message)
    {
        try { action(); }
        catch (ArgumentOutOfRangeException) { return; }
        throw new InvalidOperationException(message);
    }
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
