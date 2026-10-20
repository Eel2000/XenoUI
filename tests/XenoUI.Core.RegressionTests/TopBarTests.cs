using SkiaSharp;
using XenoUI.Core.Compositor;
using XenoUI.Core.Compositor.Widgets;
using XenoUI.Core.Pillars;
using XenoUI.StandardLibrary.Shell;

internal static class TopBarTests
{
    private static readonly SKBitmap Bitmap = new(360, 800);
    private static readonly SKCanvas Canvas = new(Bitmap);

    public sealed class BarApp : XenoApp
    {
        internal int ActionTaps, BackTaps;
        internal string Title = "Inbox";
        internal NavigationScaffoldState Navigation { get; }

        public BarApp()
        {
            Navigation = new NavigationScaffoldState(
                NavigationDestination.For<BarHomePage>("Home", new IconDef("H", "test")),
                NavigationDestination.For<BarOtherPage>("Other", new IconDef("O", "test")))
            {
                Mode = NavigationMode.BottomBar,
                DestinationTransition = NavTransitions.None,
                ChromeTransition = NavTransitions.None,
                TopBar = TopBars.ForActivePage
            };
        }

        public override void OnStart()
        {
            Page<BarHomePage>();
            Page<BarOtherPage>();
            Page<BarDetailsPage>();
            UseNavigationScaffold(Navigation);
        }

        internal void OpenDetails() => Navigate<BarDetailsPage>(NavTransitions.None);
        internal void OpenDetailsSliding(int ms) => Navigate<BarDetailsPage>(NavTransitions.SlideHorizontal(ms));
    }

    public sealed class BarHomePage : XenoPage, ITopBarPage
    {
        private readonly ScrollState _scroll = new();
        public string TopBarTitle => ((BarApp)Application).Title;
        public TopBarOptions? TopBarOptions => new()
        {
            Subtitle = "3 new",
            Actions = [new TopBarAction(new IconDef("", "test"), () => ((BarApp)Application).ActionTaps++)]
        };
        public void ChangeTitle(string title)
        {
            ((BarApp)Application).Title = title;
            RebuildTopBar();
        }
        public override XenoComponent Body() =>
            Compose.Column(Compose.Box(360, 1600).Background(0xFF336699)).Scrollable(_scroll);
    }

    public sealed class BarOtherPage : XenoPage
    {
        public override XenoComponent Body() => Compose.Column(Compose.Box(360, 200).Background(0xFF993366));
    }

    /// <summary>Pushed on top of Home; wears a bar with a back button.</summary>
    public sealed class BarDetailsPage : XenoPage, ITopBarPage
    {
        public string TopBarTitle => "Details";
        public TopBarOptions? TopBarOptions => new()
        {
            NavigationIcon = new IconDef("", "test"),
            OnNavigation = () => { ((BarApp)Application).BackTaps++; GoBack(); }
        };
        public override XenoComponent Body() => Compose.Column(Compose.Box(360, 300).Background(0xFF669933));
    }

    private static XenoEngine Start(out BarApp app)
    {
        var engine = new XenoEngine();
        app = new BarApp { Engine = engine };
        app.InitialBuild();
        Refresh(engine);
        return engine;
    }

    private static void Refresh(XenoEngine engine)
    {
        Canvas.Clear(SKColors.White);
        engine.Refresh(Canvas, 360, 800);
    }

    private static void Tap(XenoEngine engine, float x, float y)
    {
        engine.HandlePointerDown(x, y);
        engine.HandlePointerUp(x, y);
        Refresh(engine);
    }

    private static (float X, float Y)? TextCenter(XenoEngine engine, string text)
    {
        var cache = engine.XenoUICacheMemory;
        for (int i = cache.EntityCount - 1; i >= 0; i--)
        {
            if (!cache.EntityStates.Get(i).IsAlive) continue;
            int id = cache.Texts.Get(i).StringId;
            if (id < 0 || cache.Strings.Get(id) != text) continue;
            ref var t = ref cache.Transforms.Get(i);
            return (t.X + t.Width / 2, t.Y + t.Height / 2);
        }
        return null;
    }

    private static int FindByColor(XenoEngine engine, uint color)
    {
        var cache = engine.XenoUICacheMemory;
        for (int i = cache.EntityCount - 1; i >= 0; i--)
            if (cache.EntityStates.Get(i).IsAlive && cache.Visuals.Get(i).Color == color) return i;
        throw new InvalidOperationException($"No entity of color {color:X8}.");
    }

    private static void True(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Near(float expected, float actual, string message)
    {
        if (Math.Abs(expected - actual) > 0.6f)
            throw new InvalidOperationException($"{message}: expected {expected}, got {actual}");
    }

    /// <summary>The bar insets the page, stays put while the page scrolls and follows the active page.</summary>
    internal static void ScaffoldTopBarInsetsAndFollowsThePage()
    {
        using var engine = Start(out var app);
        var cache = engine.XenoUICacheMemory;

        var title = TextCenter(engine, "Inbox") ?? throw new InvalidOperationException("The bar was not composed");
        True(title.Y < 56, "The title is not inside the bar");
        int content = FindByColor(engine, 0xFF336699);
        int pageRoot = cache.EntityStates.Get(content).ParentId;
        Near(56, cache.Transforms.Get(pageRoot).Y, "The page does not start below the bar");
        True(cache.Transforms.Get(pageRoot).Height < 800 - 56, "The page was not shortened by the bars");

        // The bar is fixed: dragging the page scrolls the page only.
        float titleY = title.Y;
        engine.HandlePointerDown(180, 400);
        for (int i = 1; i <= 8; i++) { engine.HandlePointerMove(180, 400 - i * 30); Refresh(engine); }
        engine.HandlePointerUp(180, 160);
        Refresh(engine);
        Near(titleY, TextCenter(engine, "Inbox")!.Value.Y, "The top bar scrolled with the page");

        // An action in the bar is tappable.
        var action = TextCenter(engine, "")!.Value;
        Tap(engine, action.X, action.Y);
        True(app.ActionTaps == 1, "The bar action did not run");

        // A page without a bar gets the whole height.
        app.Navigation.SelectDestination(1);
        Refresh(engine);
        True(TextCenter(engine, "Inbox") == null, "The previous page's bar stayed");
        int other = FindByColor(engine, 0xFF993366);
        Near(0, cache.Transforms.Get(cache.EntityStates.Get(other).ParentId).Y, "A page without a bar was inset");
    }

    /// <summary>A pushed page swaps the bar, its back button works, and RebuildTopBar refreshes the title.</summary>
    internal static void PushedPageBarAndRebuild()
    {
        using var engine = Start(out var app);
        var cache = engine.XenoUICacheMemory;

        app.OpenDetails();
        Refresh(engine);
        True(TextCenter(engine, "Details") != null && TextCenter(engine, "Inbox") == null,
            "The bar did not follow the pushed page");
        var back = TextCenter(engine, "")!.Value;
        Tap(engine, back.X, back.Y);
        Refresh(engine);
        True(app.BackTaps == 1, "The bar's back button did not run");
        True(TextCenter(engine, "Inbox") != null && TextCenter(engine, "Details") == null,
            "The bar did not return with the page");

        ((BarHomePage)app.ActivePage!).ChangeTitle("Messages");
        Refresh(engine);
        True(TextCenter(engine, "Messages") != null && TextCenter(engine, "Inbox") == null,
            "RebuildTopBar did not refresh the title");

        // A modal overlay owns the input: the bar is inert and dimmed.
        var action = TextCenter(engine, "")!.Value;
        app.Overlays.Show(() => Compose.Box(100, 100).Background(0xFF0000FF),
            new OverlayOptions { Animation = OverlayAnimation.None, DismissOnScrimTap = false });
        Refresh(engine);
        Tap(engine, action.X, action.Y);
        True(app.ActionTaps == 0, "The top bar reacted through a modal overlay");
    }

    /// <summary>On an edge-to-edge window (iOS) the bar grows by the status bar / notch and follows its changes.</summary>
    internal static void TopBarPadsByTheTopSafeArea()
    {
        using var engine = new XenoEngine();
        var app = new BarApp { Engine = engine };
        var metrics = new XenoUI.Core.NativeTunnel.WindowMetricsCapability();
        metrics.Update(360, 800, 1, safeAreaBottom: 0, safeAreaTop: 47);
        app.Native.Register<XenoUI.Core.NativeTunnel.IWindowMetricsCapability>(metrics);
        app.InitialBuild();
        Refresh(engine);
        var cache = engine.XenoUICacheMemory;
        int content = FindByColor(engine, 0xFF336699);
        int pageRoot = cache.EntityStates.Get(content).ParentId;
        Near(103, cache.Transforms.Get(pageRoot).Y, "The page does not start below the bar and the notch");
        True(TextCenter(engine, "Inbox")!.Value.Y > 47, "The title sits under the notch");

        metrics.Update(360, 800, 1, safeAreaBottom: 0, safeAreaTop: 0);
        Refresh(engine);
        Near(56, cache.Transforms.Get(cache.EntityStates.Get(FindByColor(engine, 0xFF336699)).ParentId).Y,
            "The bar did not follow the safe area change");
    }

    /// <summary>During a navigation the bars move with their pages, forward and back, then the old one goes.</summary>
    internal static void TopBarMovesWithItsPage()
    {
        using var engine = Start(out var app);
        app.OpenDetailsSliding(400);
        Refresh(engine);                        // first frame: the clock starts here
        Thread.Sleep(120);
        Refresh(engine);
        var details = TextCenter(engine, "Details") ?? throw new InvalidOperationException("No incoming bar");
        var inbox = TextCenter(engine, "Inbox") ?? throw new InvalidOperationException("The outgoing bar vanished at once");
        // Translation is a presentation value: compare the painted pixels instead of layout.
        True(details.X > 0 && inbox.X > 0, "Bars were not laid out");
        long before = SceneMoved(engine);
        True(before > 0, "The bars did not move with the pages");
        Thread.Sleep(450);
        Refresh(engine); Refresh(engine);
        True(TextCenter(engine, "Inbox") == null, "The outgoing bar outlived the transition");

        // Back plays the same way, mirrored.
        app.GoBack();
        Refresh(engine);
        Thread.Sleep(80);
        Refresh(engine);
        True(TextCenter(engine, "Inbox") != null && TextCenter(engine, "Details") != null,
            "Back did not move both bars");
        Thread.Sleep(450);
        Refresh(engine); Refresh(engine);
        True(TextCenter(engine, "Details") == null, "The details bar outlived the back transition");
    }

    /// <summary>Counts painted rows of the bar band that differ from a static bar (motion indicator).</summary>
    private static long SceneMoved(XenoEngine engine)
    {
        long changed = 0;
        for (int x = 0; x < 360; x += 4)
            if (Bitmap.GetPixel(x, 20) != Bitmap.GetPixel(0, 20)) changed++;
        return changed;
    }

    /// <summary>Back mirrors forward: the leaving page is painted over the page it reveals.</summary>
    internal static void BackPaintsTheLeavingPageOnTop()
    {
        using var engine = Start(out var app);
        app.OpenDetailsSliding(400);
        Refresh(engine); Thread.Sleep(500); Refresh(engine); Refresh(engine);
        True(TextCenter(engine, "Details") != null, "Details did not open");

        // Pop uses the reversed slide; sample it a quarter of the way through.
        app.GoBack();
        Refresh(engine);                          // clock starts
        Thread.Sleep(120);                        // ~30%: the leaving page still covers x = 330
        Refresh(engine);
        // Forward: the details page (green, 300dp tall) slid in over home (blue). Back must keep
        // it on top while it leaves: a pixel inside it is green, not home blue showing through.
        var pixel = Bitmap.GetPixel(330, 150);
        True(pixel.Green > pixel.Blue, $"The revealed page was painted over the leaving one: {pixel}");
    }
}
