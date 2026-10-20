using XenoUI.Core.Components.Primary;
using XenoUI.Core.Components.Enums;
using XenoUI.Core.Doddb;
using XenoUI.Core.Memory;
using XenoUI.Core.Pillars;
using XenoUI.Core.Compositor;
using XenoUI.Core.Hooks;
using XenoUI.Core.Text;
using XenoUI.Core.NativeTunnel;

// Lightweight executable regression suite. Run using dotnet run, not dotnet test.
if (args.Contains("--startup-probe"))
{
    StartupBenchmark.Probe();
    return 0;
}
if (args.Contains("--benchmark-startup"))
{
    StartupBenchmark.Run();
    return 0;
}
if (args.Contains("--benchmark"))
{
    RuntimeBenchmark.Run();
    return 0;
}

var tests = new (string Name, Action Run)[]
{
    ("GPU cache recovery preserves ECS scenes, navigation, editing and scroll without recomposition", FrameworkContractsTests.GraphicsRecoveryRetainsUi),
    ("Native video placement follows layout, coalesces without allocation and refuses unsupported ancestors", FrameworkContractsTests.NativeVideoPlacement),
    ("Native lifecycle runs on the host control thread, not the renderer", FrameworkContractsTests.NativeLifecycleDispatch),
    ("Queued navigation commits reject popped entries and disposed applications", FrameworkContractsTests.StaleLifecycleDispatch),
    ("A scale/fade cross-fade keeps the outgoing page as an opaque backdrop", FrameworkContractsTests.CrossFadeKeepsTheOutgoingPageAsBackdrop),
    ("An open modal drawer keeps the bottom bar under its scrim", FrameworkContractsTests.OpenDrawerKeepsTheBottomBarUnderTheScrim),
    ("Android IME overlap accounts for native resize and safe area", FrameworkContractsTests.AndroidViewportOverlap),
    ("Editors preserve their background on press while buttons retain feedback", FrameworkContractsTests.EditorPressFeedback),
    ("Empty single and multiline placeholders survive long press and double tap", FrameworkContractsTests.EmptyEditorLongPress),
    ("Selection toolbar paints independently of caret and allocates zero on stable frames", FrameworkContractsTests.SelectionToolbarPaint),
    ("Display paragraphs wrap, reflow and allocate zero bytes on stable frames", FrameworkContractsTests.Wrapping),
    ("Row text respects siblings, line limits, font bounds and newlines", FrameworkContractsTests.RowAndLimits),
    ("Measured custom bottom bar reserves content through resize and drawer opening", FrameworkContractsTests.ScaffoldInsets),
    ("RTL rows mirror order, start padding and margins, and switch back exactly", RtlLayoutTests.RowMirrors),
    ("RTL alignment, flex and stacks follow start and end", RtlLayoutTests.AlignmentMirrors),
    ("RTL hit-testing reaches the child drawn under the finger", RtlLayoutTests.HitTestingFollowsMirror),
    ("App direction mirrors scenes, shapes Arabic text and allocates zero on stable frames", RtlLayoutTests.RootDirectionAndText),
    ("DSL hooks and option factories match their constructors", DslFactoryTests.FactoriesMatchConstructors),
    ("Docked center action runs on tap, keeps the selection and insets content by the bar only", DockedBarTests.CenterActionIsNotADestination),
    ("Docked bar mirrors destinations in RTL and keeps its action centred", DockedBarTests.DockedBarMirrors),
    ("Docked bar pads its content by the safe area and follows its changes", DockedBarTests.SafeAreaPadsTheBar),
    ("Notched and custom shapes define the touch area", DockedBarTests.ShapesDefineTouchArea),
    ("Component previews render device-wide and wrap their content", PreviewTests.ComponentWrapsContent),
    ("Previews honour devices and pages and report developer failures", PreviewTests.PagesDevicesAndFailures),
    ("Page previews attach to their app object without starting it", PreviewTests.PagesAttachToTheirAppWithoutStartingIt),
    ("Page preview failures explain the fix", PreviewTests.PagePreviewFailuresExplainTheFix),
    ("Modal overlays own the input, scrim dismisses and the panel swallows taps", OverlayTests.ModalBlocksThePageAndScrimDismisses),
    ("Non-modal overlays let touches through and dismiss themselves", OverlayTests.NonModalAutoDismissLetsTouchesThrough),
    ("Back dismisses the top overlay and non-dismissible modals swallow it", OverlayTests.BackDismissesTopOverlay),
    ("Overlay slide and custom animations start off-edge and settle in place", OverlayTests.SlideAnimationRunsFromTheEdge),
    ("Anchored popups follow the tapped element and flip above at the bottom", OverlayTests.AnchoredPopupFollowsTheTappedElement),
    ("Swiping a panel follows the finger, springs back early and dismisses when pulled far", OverlayTests.SwipeDismissesOrSpringsBack),
    ("Horizontal swipes dismiss non-modal overlays and other directions are ignored", OverlayTests.HorizontalSwipeAndIgnoredDirections),
    ("Anchored popups follow their anchor when it moves", OverlayTests.AnchoredPopupFollowsItsAnchor),
    ("Scaffold top bar insets the page, stays fixed while it scrolls and follows the active page", TopBarTests.ScaffoldTopBarInsetsAndFollowsThePage),
    ("Top bar pads by the top safe area and follows its changes", TopBarTests.TopBarPadsByTheTopSafeArea),
    ("Top bars move with their pages forward and back, then the old one goes", TopBarTests.TopBarMovesWithItsPage),
    ("Back paints the leaving page over the page it reveals", TopBarTests.BackPaintsTheLeavingPageOnTop),
    ("Measured text width matches the drawn width at fractional densities", TextMetricsTests.MeasuredWidthMatchesDrawnWidth),
    ("Pushed pages swap the top bar, its back works and RebuildTopBar refreshes it", TopBarTests.PushedPageBarAndRebuild),
    ("Standard overlay widgets render and run their actions", OverlayWidgetTests.WidgetsRenderAndBehave),
    ("Overlay groups replace and shown overlays allocate zero on stable frames", OverlayTests.GroupReplacesAndFramesStayFree),
    ("Configurable FAB gap follows custom bar heights and rejects invalid values", FrameworkContractsTests.FabSpacing),
    ("Typed navigation restores per-entry payloads on persistent pages", FrameworkContractsTests.TypedNavigation),
    ("Right drawer drag allocates zero bytes after acquisition and disabled gestures leave it closed", () =>
    {
        using var engine = new XenoEngine();
        var app = new ScaffoldTestApp(modalDrawer: true, drawerDirection: DrawerSlideDirection.FromRight) { Engine = engine };
        app.InitialBuild();
        Equal(new NativeDrawerGesturePolicy(true, 24, true), engine.DrawerGesturePolicy);
        using var bitmap = new SkiaSharp.SKBitmap(360, 800);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.Refresh(canvas, 360, 800);
        engine.HandlePointerDown(355, 400);
        engine.HandlePointerMove(300, 400);
        engine.Refresh(canvas, 360, 800);
        for (int i = 0; i < 100; i++) engine.HandlePointerMove(250 + i % 2, 400);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) engine.HandlePointerMove(200 + i % 2, 400);
        Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        for (int i = 0; i < 100; i++) engine.Refresh(canvas, 360, 800);
        before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++) engine.Refresh(canvas, 360, 800);
        Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        engine.HandlePointerUp(100, 400);
        Thread.Sleep(350);
        engine.Refresh(canvas, 360, 800);
        Equal(true, app.Navigation.IsDrawerOpen);
        engine.HandlePointerDown(150, 400);
        engine.HandlePointerMove(350, 400);
        engine.HandlePointerUp(350, 400);
        engine.Refresh(canvas, 360, 800);
        Equal(false, app.Navigation.IsDrawerOpen);
        using var disabledEngine = new XenoEngine();
        var disabled = new ScaffoldTestApp(modalDrawer: true, drawerGestures: false) { Engine = disabledEngine };
        disabled.InitialBuild();
        Equal(false, disabledEngine.DrawerGesturePolicy.Enabled);
        disabledEngine.Refresh(canvas, 360, 800);
        disabledEngine.HandlePointerDown(5, 400);
        disabledEngine.HandlePointerMove(240, 400);
        disabledEngine.HandlePointerUp(240, 400);
        Equal(false, disabled.Navigation.IsDrawerOpen);
    }),
    ("Drawer selection waits for close and configured delay; Back cancels pending navigation", () =>
    {
        using var engine = new XenoEngine();
        var app = new ScaffoldTestApp(modalDrawer: true, drawerDelay: 30, drawerCloseDuration: 10) { Engine = engine };
        app.InitialBuild();
        using var bitmap = new SkiaSharp.SKBitmap(360, 800);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.Refresh(canvas, 360, 800);
        app.OpenNavigationDrawer();
        app.Navigation.SelectDestination(1);
        Equal(0, app.Navigation.SelectedIndex);
        Equal(false, engine.DrawerGesturePolicy.Enabled);
        Equal(true, app.CanGoBack);
        Thread.Sleep(20);
        engine.Refresh(canvas, 360, 800);
        Equal(0, app.Navigation.SelectedIndex);
        Thread.Sleep(40);
        engine.Refresh(canvas, 360, 800);
        Equal(1, app.Navigation.SelectedIndex);
        app.OpenNavigationDrawer();
        app.Navigation.SelectDestination(0);
        Equal(true, app.TryGoBack());
        Thread.Sleep(80);
        engine.Refresh(canvas, 360, 800);
        Equal(1, app.Navigation.SelectedIndex);
    }),
    ("Drawer edge drag follows finger, settles and cancels without rebuilding destination", () =>
    {
        using var engine = new XenoEngine();
        var app = new ScaffoldTestApp(modalDrawer: true) { Engine = engine };
        app.InitialBuild();
        using var bitmap = new SkiaSharp.SKBitmap(360, 800);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.Refresh(canvas, 360, 800);
        var root = app.SceneRoot(0);
        engine.HandlePointerDown(5, 400);
        engine.HandlePointerMove(210, 402);
        engine.Refresh(canvas, 360, 800);
        Equal(true, app.Navigation.IsDrawerOpen);
        engine.HandlePointerUp(210, 402);
        Thread.Sleep(250);
        engine.Refresh(canvas, 360, 800);
        Equal(true, app.Navigation.IsDrawerOpen);
        engine.HandlePointerDown(230, 400);
        engine.HandlePointerMove(15, 401);
        engine.HandlePointerUp(15, 401);
        Thread.Sleep(250);
        engine.Refresh(canvas, 360, 800);
        Equal(false, app.Navigation.IsDrawerOpen);
        Equal(root, app.SceneRoot(0));
        engine.HandlePointerDown(5, 400);
        engine.HandlePointerMove(70, 400);
        engine.HandlePointerCancel();
        Thread.Sleep(250);
        engine.Refresh(canvas, 360, 800);
        Equal(false, app.Navigation.IsDrawerOpen);
        engine.HandlePointerDown(5, 400);
        engine.HandlePointerMove(6, 460);
        engine.HandlePointerUp(6, 460);
        Equal(false, app.Navigation.IsDrawerOpen);
    }),
    ("Modal drawer painted destination accepts input at its visible position", () =>
    {
        using var engine = new XenoEngine();
        var app = new ScaffoldTestApp(mode: NavigationMode.BottomBar, modalDrawer: true,
            drawer: context => Compose.Column(
                Compose.Box(244, 48), Compose.Text("WORKSPACE", 10),
                Compose.Box(244, 54).Background(0xFFFF0000).Clickable(() => context.Select(0)),
                Compose.Box(244, 54).Background(0xFF0000FF).Clickable(() => context.Select(1)),
                Compose.Spacer(), Compose.Box(244, 55))
                .Width(280).Gap(7).Padding(18, 24)
                .Background(0xFF11152A).CrossAxis(CrossAxisAlignment.Stretch)) { Engine = engine };
        app.InitialBuild();
        using var bitmap = new SkiaSharp.SKBitmap(360, 800);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.Refresh(canvas, 360, 800);
        app.OpenNavigationDrawer();
        engine.Refresh(canvas, 360, 800);
        int top = -1, bottom = -1;
        for (int y = 0; y < 800; y++)
        {
            var pixel = bitmap.GetPixel(100, y);
            if (pixel.Blue > 150 && pixel.Red < 80) { if (top < 0) top = y; bottom = y; }
        }
        Equal(true, top >= 0);
        engine.HandlePointerDown(100, (top + bottom) / 2f);
        engine.HandlePointerUp(100, (top + bottom) / 2f);
        Equal(1, app.Navigation.SelectedIndex);
        Equal(false, app.Navigation.IsDrawerOpen);
    }),
    ("Hamburger drawer opens over BottomBar without rebuilding content or adding a back entry", () =>
    {
        using var engine = new XenoEngine();
        var app = new ScaffoldTestApp(mode: NavigationMode.BottomBar, modalDrawer: true) { Engine = engine };
        app.InitialBuild();
        var root = app.SceneRoot(0);
        app.OpenNavigationDrawer();
        Equal(true, app.Navigation.IsDrawerOpen);
        Equal(true, app.CanGoBack);
        Equal(root, app.SceneRoot(0));
        Equal(true, app.TryGoBack());
        Equal(false, app.Navigation.IsDrawerOpen);
        Equal(false, app.CanGoBack);
        Equal(root, app.SceneRoot(0));
        app.OpenNavigationDrawer();
        app.Navigation.SelectDestination(1);
        Equal(false, app.Navigation.IsDrawerOpen);
        Equal(1, app.Navigation.SelectedIndex);
        Equal(false, app.CanGoBack);
    }),
    ("Android root Back returns to initial destination after drawer and details", () =>
    {
        using var engine = new XenoEngine();
        var app = new ScaffoldTestApp(mode: NavigationMode.Drawer) { Engine = engine };
        app.Native.Register<INavigationPlatformCapability>(new NavigationPlatformCapability(true));
        app.InitialBuild();
        var root = app.SceneRoot(0);
        app.Navigation.SelectDestination(1);
        app.OpenDetails();
        app.Navigation.OpenDrawer();
        Equal(true, app.TryGoBack());
        Equal(false, app.Navigation.IsDrawerOpen);
        Equal(typeof(ScaffoldDetailsPage), app.ActivePage!.GetType());
        Equal(true, app.TryGoBack());
        Equal(1, app.Navigation.SelectedIndex);
        Equal(true, app.CanGoBack);
        Equal(true, app.TryGoBack());
        Equal(0, app.Navigation.SelectedIndex);
        Equal(root, app.SceneRoot(0));
        Equal(false, app.CanGoBack);
        Equal(false, app.TryGoBack());
    }),
    ("iOS default does not create cross-tab Back and explicit policy can override Android", () =>
    {
        foreach (bool android in new[] { false, true })
        {
            using var engine = new XenoEngine();
            var app = new ScaffoldTestApp(rootBack: android ? NavigationRootBackBehavior.Exit :
                NavigationRootBackBehavior.PlatformDefault) { Engine = engine };
            app.Native.Register<INavigationPlatformCapability>(new NavigationPlatformCapability(android));
            app.InitialBuild();
            app.Navigation.SelectDestination(1);
            Equal(false, app.CanGoBack);
            Equal(false, app.TryGoBack());
            Equal(1, app.Navigation.SelectedIndex);
        }
    }),
    ("Primary history consumes Back without cycles and preserves detail stacks", () =>
    {
        using var engine = new XenoEngine();
        var app = new ScaffoldTestApp(rootBack: NavigationRootBackBehavior.PreviousDestination) { Engine = engine };
        app.InitialBuild();
        app.OpenDetails();
        var detailRoot = app.SceneRoot(0);
        app.Navigation.SelectDestination(1);
        app.Navigation.SelectDestination(0);
        app.Navigation.SelectDestination(1);
        Equal(true, app.TryGoBack());
        Equal(0, app.Navigation.SelectedIndex);
        Equal(typeof(ScaffoldDetailsPage), app.ActivePage!.GetType());
        Equal(detailRoot, app.SceneRoot(0));
        Equal(true, app.TryGoBack());
        Equal(false, app.TryGoBack());
    }),
    ("Configured initial destination and programmatic drawer selection", () =>
    {
        using var engine = new XenoEngine();
        var app = new ScaffoldTestApp(mode: NavigationMode.Drawer, initialIndex: 1,
            rootBack: NavigationRootBackBehavior.ReturnToInitialDestination) { Engine = engine };
        app.InitialBuild();
        Equal(1, app.Navigation.SelectedIndex);
        app.Navigation.OpenDrawer();
        app.Navigation.SelectDestination(0);
        Equal(false, app.Navigation.IsDrawerOpen);
        Equal(true, app.TryGoBack());
        Equal(1, app.Navigation.SelectedIndex);
        Equal(false, app.TryGoBack());
    }),
    ("IME hides retained bottom chrome without reconstruction or ghost input", () =>
    {
        using var engine = new XenoEngine();
        var app = new PersistentChromeTestApp { Engine = engine };
        app.InitialBuild();
        using var bitmap = new SkiaSharp.SKBitmap(360, 800);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.Refresh(canvas, 360, 800);
        var chrome = engine.ScaffoldChromeRoot;
        engine.SetViewportBottomInset(24, keyboardVisible: false);
        Equal(false, engine.IsScaffoldChromeHidden);
        engine.SetViewportBottomInset(300, keyboardVisible: true);
        Equal(true, engine.IsScaffoldChromeHidden);
        Equal(false, engine.IsEntityInteractive(app.SurfaceIds[1]));
        for (int i = 0; i < 20; i++) engine.Refresh(canvas, 360, 800);
        long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) engine.Refresh(canvas, 360, 800);
        Equal(0L, GC.GetAllocatedBytesForCurrentThread() - beforeBytes);
        Equal(1, app.BottomBarCalls);
        Equal(chrome, engine.ScaffoldChromeRoot);
        // Android adjustResize can leave no residual occlusion at all;
        // keyboard visibility must still hide and disable bottom chrome.
        engine.SetViewportBottomInset(0, keyboardVisible: true);
        engine.Refresh(canvas, 360, 500);
        Equal(true, engine.IsScaffoldChromeHidden);
        Equal(false, engine.IsEntityInteractive(app.SurfaceIds[1]));
        Equal(1, app.BottomBarCalls);
        engine.SetViewportBottomInset(24, keyboardVisible: false);
        engine.Refresh(canvas, 360, 800);
        Equal(false, engine.IsScaffoldChromeHidden);
        Equal(true, engine.IsEntityInteractive(app.SurfaceIds[1]));
        Equal(1, app.BottomBarCalls);
        Equal(chrome, engine.ScaffoldChromeRoot);
    }),
    ("Selecting primary tabs alone creates no detail back entries", () =>
    {
        using var engine = new XenoEngine();
        var app = new ScaffoldTestApp { Engine = engine };
        app.InitialBuild();
        app.Navigation.SelectDestination(1);
        app.Navigation.SelectDestination(0);
        app.Navigation.SelectDestination(1);
        Equal(false, app.CanGoBack);
        Equal(false, app.TryGoBack());
        Equal(1, app.Navigation.SelectedIndex);
        app.OpenDetails();
        Equal(true, app.TryGoBack());
        Equal(1, app.Navigation.SelectedIndex);
        Equal(typeof(ScaffoldSecondPage), app.ActivePage!.GetType());
    }),
    ("Warmed Lazy materialization with constant text allocates zero managed bytes", () =>
    {
        using var engine = new XenoEngine();
        using var bitmap = new SkiaSharp.SKBitmap(360, 800);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        var state = new LazyListState();
        int builds = 0;
        engine.ReplaceTree(() => Compose.LazyColumn(Enumerable.Range(0, 10000).ToArray(), _ =>
        {
            builds++;
            return Compose.Text("Reusable label").Size(360, 48);
        }, state: state).Size(360, 800));
        for (int i = 0; i < 200; i++)
        {
            state.Scroll.Offset = -(i % 2 == 0 ? 1000 : 5000) * 48;
            engine.Refresh(canvas, 360, 800);
        }
        int beforeBuilds = builds;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 300; i++)
        {
            state.Scroll.Offset = -(i % 2 == 0 ? 1000 : 5000) * 48;
            engine.Refresh(canvas, 360, 800);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Equal(true, builds > beforeBuilds);
        Equal(0L, allocated);
    }),
    ("Repeated exact text measurement allocates zero managed bytes", () =>
    {
        using var engine = new XenoEngine();
        engine.MeasureText("Measure", 17.25f, -1);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) engine.MeasureText("Measure", 17.25f, -1);
        Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }),
    ("Velocity tracker is independent of touch sample frequency", () =>
    {
        foreach (int frequency in new[] { 60, 120, 240 })
        {
            var scroll = new ScrollState();
            long ticks = System.Diagnostics.Stopwatch.Frequency;
            for (int i = 0; i <= frequency / 10; i++)
                scroll.RecordDelta(-1200f / frequency, ticks + ticks * i / frequency);
            float velocity = scroll.ComputeFlingVelocity(ticks + ticks * (frequency / 10) / frequency);
            Equal(true, MathF.Abs(velocity + 1200) < 1);
        }
    }),
    ("Translated scaled child is hit at its painted position", () =>
    {
        using var engine = new XenoEngine();
        int target = -1, taps = 0;
        engine.ReplaceTree(() => Compose.Column(
            new XenoUI.Core.Compositor.Widgets.XenoComponent(target =
                Compose.Box(20, 20).Clickable(() => taps++))));
        using var bitmap = new SkiaSharp.SKBitmap(200, 100);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.Refresh(canvas, 200, 100);
        ref var visual = ref engine.XenoUICacheMemory.Visuals.Get(target);
        visual.TranslationX = 80;
        visual.ScaleX = 2;
        engine.HandlePointerDown(90, 10);
        engine.HandlePointerUp(90, 10);
        Equal(1, taps);
        engine.HandlePointerDown(10, 10);
        engine.HandlePointerUp(10, 10);
        Equal(1, taps);
    }),
    ("Bounded cache evicts the least recent resource and allocates nothing on hits", () =>
    {
        var cache = new BoundedResourceCache<int, SkiaSharp.SKPaint>(2);
        var first = new SkiaSharp.SKPaint();
        var second = new SkiaSharp.SKPaint();
        var third = new SkiaSharp.SKPaint();
        try
        {
            cache.Add(1, first);
            cache.Add(2, second);
            Equal(true, cache.TryGetValue(1, out _));
            cache.Add(3, third);
            Equal(2, cache.Count);
            Equal(IntPtr.Zero, second.Handle);
            Equal(false, cache.TryGetValue(2, out _));
            for (int i = 0; i < 1000; i++) cache.TryGetValue(1, out _);
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10000; i++) cache.TryGetValue(1, out _);
            Equal(0L, GC.GetAllocatedBytesForCurrentThread() - start);
            cache.Clear();
            Equal(0, cache.Count);
            Equal(IntPtr.Zero, first.Handle);
            Equal(IntPtr.Zero, third.Handle);
        }
        finally { cache.Clear(); first.Dispose(); second.Dispose(); third.Dispose(); }
    }),
    ("Shadow cache distinguishes colors with different alpha", () =>
    {
        using var engine = new XenoEngine();
        engine.ReplaceTree(() => Compose.Row(
            Compose.Box(40, 40).Background(0xFFFFFFFF).Shadow(0, 2, 4, 0x20000000),
            Compose.Box(40, 40).Background(0xFFFFFFFF).Shadow(0, 2, 4, 0xE0000000)));
        using var bitmap = new SkiaSharp.SKBitmap(120, 60);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.Refresh(canvas, 120, 60);
        Equal(2, engine.RenderSystem.CacheCounts.Shadows);
    }),
    ("Low memory clears render caches and the next frame rebuilds them", () =>
    {
        using var engine = new XenoEngine();
        engine.ReplaceTree(() => Compose.Text("trim"));
        using var bitmap = new SkiaSharp.SKBitmap(100, 60);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.Refresh(canvas, 100, 60);
        engine.TrimRenderCaches();
        Equal((0, 0, 0), engine.RenderSystem.CacheCounts);
        engine.Refresh(canvas, 100, 60);
        Equal(1, engine.RenderSystem.CacheCounts.Texts);
    }),
    ("Scroll integrates the same distance at 60 and 120 Hz", () =>
    {
        var sixty = new ScrollState();
        var oneTwenty = new ScrollState();
        sixty.UpdateMetrics(100000, 200);
        oneTwenty.UpdateMetrics(100000, 200);
        sixty.Offset = oneTwenty.Offset = -5000;
        sixty.Velocity = oneTwenty.Velocity = -1800;
        for (int i = 0; i < 60; i++) sixty.AdvancePhysics(1f / 60, out _);
        for (int i = 0; i < 120; i++) oneTwenty.AdvancePhysics(1f / 120, out _);
        Equal(true, MathF.Abs(sixty.Offset - oneTwenty.Offset) < 0.1f);
    }),
    ("Lazy window preserves the identity of overlapping items", () =>
    {
        using var engine = new XenoEngine();
        var state = new LazyListState();
        int root = engine.ReplaceTree(() => Compose.LazyColumn(
            Enumerable.Range(0, 1000).ToArray(), item => Compose.Box(100, 20),
            state: state).Size(100, 200));
        using var bitmap = new SkiaSharp.SKBitmap(100, 200);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.Refresh(canvas, 100, 200);
        var before = engine.XenoUICacheMemory.LazyLists.Get(root)!.Items.ToArray();
        state.Scroll.Offset = -120;
        engine.Refresh(canvas, 100, 200);
        var after = engine.XenoUICacheMemory.LazyLists.Get(root)!.Items;
        int overlap = 0;
        foreach (var previous in before)
            foreach (var current in after)
                if (previous.Index == current.Index)
                {
                    Equal(previous.EntityId, current.EntityId);
                    overlap++;
                }
        Equal(true, overlap > 0);
    }),
    ("Recycled lazy items keep scene ownership dense and scene lookup direct", () =>
    {
        using var engine = new XenoEngine();
        var state = new LazyListState();
        int root = engine.ReplaceTree(() => Compose.LazyColumn(
            Enumerable.Range(0, 10000).ToArray(), item => Compose.Box(100, 20),
            state: state).Size(100, 200));
        using var bitmap = new SkiaSharp.SKBitmap(100, 200);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        for (int jump = 0; jump < 30; jump++)
        {
            state.Scroll.Offset = -jump * 3000;
            engine.Refresh(canvas, 100, 200);
            var rootState = engine.XenoUICacheMemory.EntityStates.Get(root);
            var slots = new HashSet<int>();
            for (int id = 0; id < engine.XenoUICacheMemory.EntityCount; id++)
            {
                var entity = engine.XenoUICacheMemory.EntityStates.Get(id);
                if (!entity.IsAlive || entity.SceneId != rootState.SceneId) continue;
                Equal(rootState.SceneRecordIndex, entity.SceneRecordIndex);
                Equal(true, slots.Add(entity.SceneOwnershipIndex));
                Equal(true, engine.IsEntityInteractive(id));
            }
            for (int slot = 0; slot < slots.Count; slot++) Equal(true, slots.Contains(slot));
        }
    }),
    ("Lazy builder failure rolls back partial entities and keeps the published window", () =>
    {
        using var engine = new XenoEngine();
        var state = new LazyListState();
        bool fail = false;
        int partial = -1;
        int root = engine.ReplaceTree(() => Compose.LazyColumn(
            Enumerable.Range(0, 1000).ToArray(), item =>
            {
                if (fail)
                {
                    partial = Compose.Text("partial").Clickable(() => { });
                    throw new InvalidOperationException("builder failed");
                }
                return Compose.Box(100, 20);
            }, state: state).Size(100, 200));
        using var bitmap = new SkiaSharp.SKBitmap(100, 200);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.Refresh(canvas, 100, 200);
        var node = engine.XenoUICacheMemory.LazyLists.Get(root)!;
        var before = node.Items.ToArray();
        int strings = engine.XenoUICacheMemory.Strings.Count;
        int callbacks = engine.XenoUICacheMemory.Callbacks.Count;
        fail = true;
        state.Scroll.Offset = -4000;
        var failures = new List<Exception>();
        engine.CompositionFailed += failures.Add;
        // A failing developer builder must never fail the frame (render thread).
        engine.Refresh(canvas, 100, 200);
        engine.Refresh(canvas, 100, 200);
        Equal(1, failures.Count);
        Equal(true, failures[0] is InvalidOperationException);
        Equal(false, engine.XenoUICacheMemory.EntityStates.Get(partial).IsAlive);
        Equal(strings, engine.XenoUICacheMemory.Strings.Count);
        Equal(callbacks, engine.XenoUICacheMemory.Callbacks.Count);
        Equal(before.Length, node.Items.Count);
        for (int i = 0; i < before.Length; i++)
        {
            Equal(before[i].EntityId, node.Items[i].EntityId);
            Equal(true, engine.XenoUICacheMemory.EntityStates.Get(before[i].EntityId).IsAlive);
        }
        fail = false;
        engine.Refresh(canvas, 100, 200);
        Equal(true, node.Items.Count > 0);
    }),
    ("Clean descendants relayout after a viewport shrink", () =>
    {
        using var engine = new XenoEngine();
        int leaf = -1;
        engine.ReplaceTree(() => Compose.Column(
            Compose.Column(new XenoUI.Core.Compositor.Widgets.XenoComponent(
                leaf = Compose.Box(20, 20))).FlexGrow(1)
                .CrossAxis(CrossAxisAlignment.End)).CrossAxis(CrossAxisAlignment.Stretch));
        using var bitmap = new SkiaSharp.SKBitmap(800, 800);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.Refresh(canvas, 800, 400);
        Equal(780f, engine.XenoUICacheMemory.Transforms.Get(leaf).X);
        engine.Refresh(canvas, 400, 800);
        Equal(380f, engine.XenoUICacheMemory.Transforms.Get(leaf).X);
    }),
    ("Reactive text keeps one string slot and requests redraw", () =>
    {
        using var engine = new XenoEngine();
        var state = new State<int>(0);
        engine.ReplaceTree(() => Compose.Text(state));
        int redraws = 0;
        engine.RedrawRequested += () => redraws++;
        for (int i = 1; i <= 10000; i++) state.Value = i;
        Equal(1, engine.XenoUICacheMemory.Strings.Count);
        Equal(10000, redraws);
    }),
    ("Late reactive callback cannot update a recycled slot or disposed engine", () =>
    {
        using var engine = new XenoEngine();
        int root = engine.ReplaceTree(() => Compose.Box(30, 30));
        int updates = 0;
        Action? queued = null;
        engine.Subscribe(root, callback => queued = callback, _ => { }, () => updates++);
        var original = engine.GetEntityHandle(root);
        engine.DestroyEntity(root);
        int replacement = engine.CreateEntity(default, default);
        Equal(root, replacement);
        queued!();
        Equal(0, updates);
        Equal(false, engine.IsAlive(original));
        var current = engine.GetEntityHandle(replacement);
        engine.Dispose();
        queued();
        Equal(0, updates);
        Equal(false, engine.IsAlive(current));
    }),
    ("Repeated Clickable registration releases the old callback", () =>
    {
        using var engine = new XenoEngine();
        engine.ReplaceTree(() => Compose.Box(30, 30).Clickable(() => { }).Clickable(() => { }));
        Equal(1, engine.XenoUICacheMemory.Callbacks.Count);
    }),
    ("Hit test selects child before its clickable parent and invokes outside the lock", () =>
    {
        using var engine = new XenoEngine();
        int parentTaps = 0, childTaps = 0;
        engine.ReplaceTree(() => Compose.Box(100, 100,
            Compose.Box(40, 40).Clickable(() =>
            {
                childTaps++;
                // A second thread must be able to enter the engine during the callback.
                var task = Task.Run(() => engine.SynchronizeTree(() => true));
                Equal(true, task.Wait(TimeSpan.FromSeconds(2)));
            })).Clickable(() => parentTaps++));
        using var bitmap = new SkiaSharp.SKBitmap(100, 100);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.Refresh(canvas, 100, 100);
        engine.HandlePointerDown(20, 20);
        engine.HandlePointerUp(20, 20);
        Equal(1, childTaps);
        Equal(0, parentTaps);
    }),
    ("Text resource cache remains bounded across changing values", () =>
    {
        using var engine = new XenoEngine();
        var state = new State<int>(0);
        engine.ReplaceTree(() => Compose.Text(state));
        using var bitmap = new SkiaSharp.SKBitmap(200, 60);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        for (int i = 0; i < 700; i++)
        {
            state.Value = i;
            engine.Refresh(canvas, 200, 60);
        }
        Equal(true, engine.RenderSystem.CacheCounts.Texts <= 512);
        Equal(1, engine.XenoUICacheMemory.Strings.Count);
    }),
    ("Paragraph shares shaping geometry with paint and hit testing", () =>
    {
        var paragraph = new TextParagraph("A😀B hello world", 18, 100, 0xFF111827);
        Equal(true, paragraph.LineCount >= 1);
        var caret = paragraph.GetCaretRect(3);
        Equal(true, caret.Height > 0);
        Equal(3, paragraph.HitTest(caret.Left, (caret.Top + caret.Bottom) / 2));
        using var bitmap = new SkiaSharp.SKBitmap(160, 80);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        paragraph.Paint(canvas, 0, 0, new TextSelection(1, 3));
        var masked = new TextParagraph("A😀B", 18, 100, 0xFF111827,
            obscureText: true);
        Equal(true, masked.GetCaretRect(3).Left > masked.GetCaretRect(0).Left);
    }),
    ("Selection changes painted pixels in the shaped paragraph", () =>
    {
        var paragraph = new TextParagraph("selection", 22, 180, 0xFF111827);
        using var normal = new SkiaSharp.SKBitmap(200, 70);
        using var selected = new SkiaSharp.SKBitmap(200, 70);
        normal.Erase(SkiaSharp.SKColors.White);
        selected.Erase(SkiaSharp.SKColors.White);
        using (var canvas = new SkiaSharp.SKCanvas(normal))
            paragraph.Paint(canvas, 0, 0, new TextSelection(0, 0));
        using (var canvas = new SkiaSharp.SKCanvas(selected))
            paragraph.Paint(canvas, 0, 0, new TextSelection(1, 6));
        bool changed = false;
        for (int y = 0; y < selected.Height && !changed; y++)
            for (int x = 0; x < selected.Width; x++)
                if (normal.GetPixel(x, y) != selected.GetPixel(x, y))
                {
                    changed = true;
                    break;
                }
        Equal(true, changed);
    }),
    ("IME composition has underline segments across wrapped lines", () =>
    {
        const string text = "Composition spans several words and wraps to the next line";
        var paragraph = new TextParagraph(text, 18, 95, 0xFF111827);
        Equal(true, paragraph.LineCount > 1);
        var segments = paragraph.GetRangeUnderlines(new TextRange(0, text.Length));
        Equal(true, segments.Count > 1);
        Equal(true, segments.All(rect => rect.Width > 0 && rect.Height > 0));
        Equal(true, segments.Zip(segments.Skip(1), (a, b) => b.Top > a.Top).All(x => x));
    }),
    ("Bidi composition can produce disjoint visual spans on one line", () =>
    {
        const string text = "alpha אבגדה omega مرحبا end";
        var paragraph = new TextParagraph(text, 20, 500, 0xFF111827);
        bool foundDisjointSameLine = false;
        for (int start = 0; start < text.Length && !foundDisjointSameLine; start++)
        {
            for (int end = start + 1; end <= text.Length; end++)
            {
                var spans = paragraph.GetRangeUnderlines(new TextRange(start, end));
                if (spans.Count > 1 && spans.GroupBy(span => span.Top)
                    .Any(group => group.Count() > 1))
                {
                    foundDisjointSameLine = true;
                    break;
                }
            }
        }
        Equal(true, foundDisjointSameLine);
    }),
    ("Paragraph word boundaries use UTF-16 offsets", () =>
    {
        const string text = "hello world 😀";
        var paragraph = new TextParagraph(text, 18, 280, 0xFF111827);
        var word = paragraph.GetWordRange(8);
        Equal("world", text.Substring(word.Start, word.Length));
        var emoji = paragraph.GetWordRange(text.Length);
        Equal(true, emoji.Start >= 0 && emoji.End <= text.Length);
    }),
    ("Editable field paints and retains controller after rebuild", () =>
    {
        using var engine = new XenoEngine();
        var controller = new TextEditController("hello");
        int requests = 0;
        engine.TextInputRequested += (active, _) =>
        {
            Equal(controller, active);
            requests++;
        };
        using var bitmap = new SkiaSharp.SKBitmap(300, 100);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.ReplaceTree(() => Compose.TextField(controller, "placeholder").Size(280, 55));
        engine.Refresh(canvas, 300, 100);
        engine.HandlePointerDown(30, 20);
        engine.HandlePointerUp(30, 20);
        Equal(1, requests);
        Equal(true, engine.GetActiveCaretRect() is not null);
        engine.HandlePointerDown(30, 20);
        engine.HandlePointerMove(110, 20);
        engine.HandlePointerUp(110, 20);
        Equal(true, !controller.Value.Selection.IsCollapsed);
        engine.ReplaceTree(() => Compose.TextField(controller, "placeholder").Size(280, 55));
        engine.Refresh(canvas, 300, 100);
        Equal(true, engine.GetActiveCaretRect() is not null);
        controller.CommitText("!", controller.Value.Selection.Start + 1);
        engine.Refresh(canvas, 300, 100);
        Equal(true, controller.Value.Text.Contains('!'));
    }),
    ("Editor layout pairs a paragraph with one atomic editing snapshot", () =>
    {
        var controller = new TextEditController("a");
        var paragraphEngine = new MutatingParagraphEngine(controller);
        var node = new EditableTextNode(controller,
            new TextInputConfiguration(NativeKeyboardType.Text), "", 16,
            0xFF111827, false, paragraphEngine: paragraphEngine)
        {
            IsFocused = true
        };
        var layout = node.CaptureLayoutViewport(200, 50);
        Equal("a", layout.Value.Text);
        Equal(1, layout.Value.Selection.Extent);
        Equal(true, layout.Paragraph.GetCaretRect(
            layout.Value.Selection.Extent).Height > 0);
        Equal("a much longer replacement", controller.Value.Text);
    }),
    ("Text input derives accessibility label and exposes painted geometry", () =>
    {
        using var engine = new XenoEngine();
        var controller = new TextEditController("Ada");
        using var bitmap = new SkiaSharp.SKBitmap(320, 100);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        int field = engine.ReplaceTree(() => Compose.TextField(controller,
            "Full name", new TextInputConfiguration(NativeKeyboardType.Text,
                AutofillHint: NativeAutofillHint.Name)).Size(280, 55));
        engine.Refresh(canvas, 320, 100);
        Equal("Full name", engine.XenoUICacheMemory.TextEditors[field]
            .Configuration.AccessibilityLabel);
        Equal(NativeAutofillHint.Name, engine.XenoUICacheMemory.TextEditors[field]
            .Configuration.AutofillHint);
        engine.HandlePointerDown(25, 25);
        engine.HandlePointerUp(25, 25);
        var geometry = engine.GetActiveTextInputGeometry();
        Equal(true, geometry is not null);
        ref var transform = ref engine.XenoUICacheMemory.Transforms.Get(field);
        Equal(transform.Width, geometry!.Value.Editor.Width);
        Equal(transform.Height, geometry.Value.Editor.Height);
        Equal(true, geometry.Value.Editor.Width > 0);
        Equal(true, geometry.Value.Editor.Height > 0);
        Equal(true, geometry.Value.Caret.Height > 0);
    }),
    ("Native keyboard actions dispatch and Next advances focus", () =>
    {
        using var engine = new XenoEngine();
        var firstController = new TextEditController("first");
        var secondController = new TextEditController("second");
        var actions = new List<(string Field, NativeInputAction Action)>();
        var requests = new List<TextEditController>();
        engine.TextInputRequested += (controller, _) => requests.Add(controller);
        int firstId = -1;
        int secondId = -1;
        using var bitmap = new SkiaSharp.SKBitmap(320, 150);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.ReplaceTree(() =>
        {
            var first = Compose.TextField(firstController, configuration:
                new TextInputConfiguration(NativeKeyboardType.Text,
                    NativeInputAction.Next),
                onAction: action => actions.Add(("first", action))).Size(280, 55);
            var second = Compose.TextField(secondController, configuration:
                new TextInputConfiguration(NativeKeyboardType.Text,
                    NativeInputAction.Done),
                onAction: action => actions.Add(("second", action))).Size(280, 55);
            firstId = first;
            secondId = second;
            return Compose.Column(first, second).Gap(8);
        });
        engine.Refresh(canvas, 320, 150);
        ref var firstTransform = ref engine.XenoUICacheMemory.Transforms.Get(firstId);
        engine.HandlePointerDown(firstTransform.X + 10, firstTransform.Y + 20);
        engine.HandlePointerUp(firstTransform.X + 10, firstTransform.Y + 20);
        Equal(firstController, engine.XenoUICacheMemory.TextEditors[firstId].Controller);
        Equal(firstController, requests[^1]);

        engine.HandleTextInputAction(NativeInputAction.Next);
        Equal(("first", NativeInputAction.Next), actions[^1]);
        Equal(secondController, requests[^1]);
        Equal(true, engine.XenoUICacheMemory.TextEditors[secondId].IsFocused);

        engine.HandleTextInputAction(NativeInputAction.Done);
        Equal(("second", NativeInputAction.Done), actions[^1]);
        Equal(true, engine.GetActiveTextInputGeometry() is null);
    }),
    ("Password keyboard defaults to secure native and painted modes", () =>
    {
        using var engine = new XenoEngine();
        var controller = new TextEditController("secret");
        int field = engine.ReplaceTree(() => Compose.TextField(controller,
            configuration: new TextInputConfiguration(
                NativeKeyboardType.Password)).Size(280, 55));
        var node = engine.XenoUICacheMemory.TextEditors[field];
        Equal(true, node.Configuration.Secure);
        Equal(true, node.ObscureText);
    }),
    ("IME action callback can rebuild without applying stale focus", () =>
    {
        using var engine = new XenoEngine();
        var controller = new TextEditController("navigate");
        using var bitmap = new SkiaSharp.SKBitmap(300, 80);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.ReplaceTree(() => Compose.TextField(controller,
            configuration: new TextInputConfiguration(NativeKeyboardType.Text,
                NativeInputAction.Next),
            onAction: _ => engine.ReplaceTree(() => Compose.Text("Destination")))
            .Size(280, 55));
        engine.Refresh(canvas, 300, 80);
        engine.HandlePointerDown(20, 20);
        engine.HandlePointerUp(20, 20);
        Equal(true, engine.GetActiveTextInputGeometry() is not null);
        engine.HandleTextInputAction(NativeInputAction.Next);
        engine.Refresh(canvas, 300, 80);
        Equal(true, engine.GetActiveTextInputGeometry() is null);
    }),
    ("Double tap selects a shaped word", () =>
    {
        using var engine = new XenoEngine();
        var controller = new TextEditController("hello world");
        using var bitmap = new SkiaSharp.SKBitmap(250, 70);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.ReplaceTree(() => Compose.TextField(controller).Size(240, 55));
        engine.Refresh(canvas, 250, 70);
        engine.HandlePointerDown(38, 27);
        engine.HandlePointerUp(38, 27);
        engine.HandlePointerDown(38, 27);
        engine.HandlePointerUp(38, 27);
        var selection = controller.Value.Selection;
        Equal(true, !selection.IsCollapsed);
        Equal("hello", controller.Value.Text.Substring(selection.Start,
            selection.End - selection.Start));
    }),
    ("Caret blink follows focus and collapsed selection", () =>
    {
        using var engine = new XenoEngine();
        var controller = new TextEditController("hello world");
        using var bitmap = new SkiaSharp.SKBitmap(250, 70);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.ReplaceTree(() => Compose.TextField(controller).Size(240, 55));
        engine.Refresh(canvas, 250, 70);
        engine.HandlePointerDown(20, 27);
        engine.HandlePointerUp(20, 27);
        Equal(true, engine.IsCaretVisible);
        controller.SetSelection(new TextSelection(0, 5));
        Equal(false, engine.IsCaretVisible);
        controller.SetSelection(new TextSelection(5, 5));
        Equal(true, engine.IsCaretVisible);
        engine.BlurTextEditor();
        Equal(false, engine.IsCaretVisible);
    }),
    ("Long press selects a shaped word", () =>
    {
        using var engine = new XenoEngine();
        var controller = new TextEditController("hello world");
        using var bitmap = new SkiaSharp.SKBitmap(250, 70);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.ReplaceTree(() => Compose.TextField(controller).Size(240, 55));
        engine.Refresh(canvas, 250, 70);
        engine.HandlePointerDown(38, 27);
        Thread.Sleep(520);
        engine.HandlePointerUp(38, 27);
        var selection = controller.Value.Selection;
        Equal(true, !selection.IsCollapsed);
        Equal("hello", controller.Value.Text.Substring(selection.Start,
            selection.End - selection.Start));
    }),
    ("Selection drag auto-scrolls while preserving its anchor", () =>
    {
        using var engine = new XenoEngine();
        var controller = new TextEditController(
            "alpha beta gamma delta epsilon zeta eta theta iota kappa lambda");
        using var bitmap = new SkiaSharp.SKBitmap(150, 70);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        int field = engine.ReplaceTree(() => Compose.TextField(controller).Size(140, 55));
        engine.Refresh(canvas, 150, 70);
        engine.HandlePointerDown(15, 27);
        engine.HandlePointerUp(15, 27);
        engine.HandlePointerDown(15, 27);
        engine.HandlePointerMove(138, 27);
        int anchor = controller.Value.Selection.Anchor;
        for (int i = 0; i < 8; i++)
            engine.HandlePointerMove(160, 27);
        engine.HandlePointerUp(160, 27);
        Equal(anchor, controller.Value.Selection.Anchor);
        Equal(true, controller.Value.Selection.Extent > anchor);
        Equal(true, engine.XenoUICacheMemory.TextEditors[field].Viewport.ScrollX > 0);
    }),
    ("Selection handles drag either endpoint", () =>
    {
        using var engine = new XenoEngine();
        var controller = new TextEditController("hello world");
        using var bitmap = new SkiaSharp.SKBitmap(250, 70);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        int field = engine.ReplaceTree(() => Compose.TextField(controller).Size(240, 55));
        engine.Refresh(canvas, 250, 70);
        engine.HandlePointerDown(20, 27);
        engine.HandlePointerUp(20, 27);
        controller.SetSelection(new TextSelection(0, 5));
        engine.Refresh(canvas, 250, 70);
        Equal(true, engine.TryGetSelectionHandleCenters(field,
            out _, out var endHandle));
        engine.HandlePointerDown(endHandle.X, endHandle.Y);
        engine.HandlePointerMove(150, endHandle.Y);
        engine.HandlePointerUp(150, endHandle.Y);
        Equal(0, controller.Value.Selection.Anchor);
        Equal(true, controller.Value.Selection.Extent > 5);
    }),
    ("Context toolbar dispatches copy cut paste and select all", () =>
    {
        using var engine = new XenoEngine();
        var controller = new TextEditController("hello world");
        using var bitmap = new SkiaSharp.SKBitmap(300, 100);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.ReplaceTree(() => Compose.TextField(controller).Size(280, 55));
        engine.Refresh(canvas, 300, 100);
        engine.HandlePointerDown(20, 27);
        engine.HandlePointerUp(20, 27);
        controller.SetSelection(new TextSelection(0, 5));
        engine.Refresh(canvas, 300, 100);

        string clipboard = "";
        engine.TextEditingCommandRequested += (command, active) =>
        {
            string selected = active.Value.Text[
                active.Value.Selection.Start..active.Value.Selection.End];
            if (command is TextEditingCommand.Copy or TextEditingCommand.Cut)
                clipboard = selected;
            if (command == TextEditingCommand.Cut)
                active.ReplaceSelection("");
            if (command == TextEditingCommand.Paste)
                active.ReplaceSelection(clipboard);
        };

        Equal(true, TextSelectionToolbar.TryGet(engine.XenoUICacheMemory,
            out var toolbar));
        TapToolbarItem(engine, toolbar, 1);
        Equal("hello", clipboard);
        TapToolbarItem(engine, toolbar, 0);
        Equal(" world", controller.Value.Text);
        controller.SetSelection(new TextSelection(1, 6));
        engine.Refresh(canvas, 300, 100);
        Equal(true, TextSelectionToolbar.TryGet(engine.XenoUICacheMemory,
            out toolbar));
        TapToolbarItem(engine, toolbar, 2);
        Equal(" hello", controller.Value.Text);
        controller.SetSelection(new TextSelection(0, 1));
        engine.Refresh(canvas, 300, 100);
        Equal(true, TextSelectionToolbar.TryGet(engine.XenoUICacheMemory,
            out toolbar));
        TapToolbarItem(engine, toolbar, 3);
        Equal(new TextSelection(0, controller.Value.Text.Length),
            controller.Value.Selection);
    }),
    ("Secure selection toolbar exposes no copy or cut", () =>
    {
        using var engine = new XenoEngine();
        var controller = new TextEditController("secret");
        using var bitmap = new SkiaSharp.SKBitmap(300, 100);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.ReplaceTree(() => Compose.TextField(controller, configuration:
            new TextInputConfiguration(NativeKeyboardType.Password, Secure: true),
            obscureText: true).Size(280, 55));
        engine.Refresh(canvas, 300, 100);
        engine.HandlePointerDown(20, 27);
        engine.HandlePointerUp(20, 27);
        controller.SetSelection(new TextSelection(0, 6));
        engine.Refresh(canvas, 300, 100);
        Equal(true, TextSelectionToolbar.TryGet(engine.XenoUICacheMemory,
            out var toolbar));
        Equal(2, toolbar.ItemCount);
        Equal(TextEditingCommand.Paste, toolbar.CommandAt(0));
        Equal(TextEditingCommand.SelectAll, toolbar.CommandAt(1));
    }),
    ("Caret movement reuses paragraph layout", () =>
    {
        var controller = new TextEditController("hello");
        var node = new EditableTextNode(controller,
            new TextInputConfiguration(NativeKeyboardType.Text), "", 16,
            0xFF111827, false);
        var paragraph = node.Paragraph(200);
        controller.SetSelection(new TextSelection(2, 2));
        Equal(true, ReferenceEquals(paragraph, node.Paragraph(200)));
        controller.CommitText("!", 3);
        Equal(false, ReferenceEquals(paragraph, node.Paragraph(200)));
    }),
    ("Long single-line text keeps its end caret and scrolls into view", () =>
    {
        const string text = "A long single-line editor value with emoji 😀 at the end";
        var controller = new TextEditController(text);
        var viewport = new TextViewportState();
        var node = new EditableTextNode(controller,
            new TextInputConfiguration(NativeKeyboardType.Text), "", 16,
            0xFF111827, false, viewport: viewport) { IsFocused = true };
        var paragraph = node.LayoutViewport(100, 32);
        Equal(1, paragraph.LineCount);
        Equal(true, paragraph.GetCaretRect(text.Length).Left > 100);
        Equal(true, viewport.ScrollX > 0);
        Equal(true, paragraph.GetCaretRect(text.Length).Right - viewport.ScrollX <= 100);
        controller.SetSelection(new TextSelection(0, 0));
        node.LayoutViewport(100, 32);
        Equal(0f, viewport.ScrollX);
    }),
    ("Multiline editor scroll is bounded and survives a rebuilt node", () =>
    {
        string text = string.Join('\n', Enumerable.Range(1, 20).Select(i => $"Line {i}"));
        var controller = new TextEditController(text);
        var viewport = new TextViewportState();
        var configuration = new TextInputConfiguration(NativeKeyboardType.Multiline);
        var first = new EditableTextNode(controller, configuration, "", 16,
            0xFF111827, true, viewport: viewport) { IsFocused = true };
        var paragraph = first.LayoutViewport(160, 70);
        Equal(true, paragraph.Height > 70);
        Equal(true, viewport.ScrollY > 0);
        Equal(true, viewport.ScrollVertical(10000, paragraph, 70));
        Equal(0f, viewport.ScrollY);
        Equal(true, viewport.ScrollVertical(-10000, paragraph, 70));
        Equal(true, viewport.ScrollY <= paragraph.Height - 70);
        float scrolled = viewport.ScrollY;
        var rebuilt = new EditableTextNode(controller, configuration, "", 16,
            0xFF111827, true, viewport: viewport) { IsFocused = true };
        rebuilt.LayoutViewport(160, 70);
        Equal(scrolled, viewport.ScrollY);
    }),
    ("First tap in a long editor uses its visible viewport", () =>
    {
        string text = string.Join('\n', Enumerable.Range(1, 25).Select(i => $"Line {i}"));
        using var engine = new XenoEngine();
        var controller = new TextEditController(text);
        using var bitmap = new SkiaSharp.SKBitmap(220, 100);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.ReplaceTree(() => Compose.TextArea(controller).Size(200, 90));
        engine.Refresh(canvas, 220, 100);
        var viewport = engine.XenoUICacheMemory.TextEditors.Values.Single().Viewport;
        Equal(0f, viewport.ScrollY);
        engine.HandlePointerDown(40, 26);
        engine.HandlePointerUp(40, 26);
        Equal(true, controller.Value.Selection.Extent < 10);
        Equal(0f, viewport.ScrollY);
    }),
    ("Focused editor remains above a resized keyboard viewport", () =>
    {
        using var engine = new XenoEngine();
        var controller = new TextEditController("note");
        var scroll = new ScrollState();
        using var bitmap = new SkiaSharp.SKBitmap(220, 600);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.ReplaceTree(() => Compose.Column(
            Compose.Box(200, 250),
            Compose.TextArea(controller).Size(200, 80),
            Compose.Box(200, 400)
        ).Scrollable(scroll));
        engine.Refresh(canvas, 220, 600);
        engine.HandlePointerDown(40, 280);
        engine.HandlePointerUp(40, 280);
        Equal(true, engine.GetActiveCaretRect() is not null);
        engine.SetViewportBottomInset(300);
        engine.Refresh(canvas, 220, 600);
        Equal(true, scroll.CurrentOffset < 0);
        var editorId = engine.XenoUICacheMemory.TextEditors.Keys.Single();
        InputSystem.GetPaintedBounds(editorId, engine.XenoUICacheMemory,
            out _, out _, out _, out float bottom);
        Equal(true, bottom <= 300 - 12 + 0.5f);
    }),
    ("Text editing preserves selection direction and composition", () =>
    {
        var controller = new TextEditController("bonjour");
        controller.SetSelection(new TextSelection(7, 3));
        Equal(3, controller.Value.Selection.Start);
        Equal(7, controller.Value.Selection.End);
        controller.SetComposingText("soir", 7);
        Equal("bonsoir", controller.Value.Text);
        Equal(new TextRange(3, 7), controller.Value.Composing);
        controller.CommitText("soirée", 9);
        Equal("bonsoirée", controller.Value.Text);
        Equal<TextRange?>(null, controller.Value.Composing);
        Equal(true, controller.Undo());
        Equal("bonjour", controller.Value.Text);
        Equal(true, controller.Redo());
        Equal("bonsoirée", controller.Value.Text);
    }),
    ("Editing snapshots reject invalid UTF-16 offsets", () =>
    {
        Throws<ArgumentOutOfRangeException>(() =>
            new TextEditingValue("abc", new TextSelection(0, 4)));
        Throws<ArgumentOutOfRangeException>(() =>
            new TextEditingValue("abc", new TextSelection(0, 0), new TextRange(0, 4)));
    }),
    ("Backspace deletes an emoji as one text element", () =>
    {
        var controller = new TextEditController("A😀B");
        controller.SetSelection(new TextSelection(3, 3));
        controller.DeleteBackward();
        Equal("AB", controller.Value.Text);
        Equal(new TextSelection(1, 1), controller.Value.Selection);
    }),
    ("Composing updates form one undo transaction", () =>
    {
        var controller = new TextEditController();
        controller.SetComposingText("n", 1);
        controller.SetComposingText("ni", 2);
        controller.SetComposingText("你", 1);
        controller.FinishComposition();
        Equal("你", controller.Value.Text);
        Equal(true, controller.Undo());
        Equal("", controller.Value.Text);
        Equal(true, controller.Redo());
        Equal("你", controller.Value.Text);
    }),
    ("Batch edit emits one change and creates one undo transaction", () =>
    {
        var controller = new TextEditController("a");
        int changes = 0;
        TextEditingChangedEventArgs? last = null;
        controller.Changed += (_, change) =>
        {
            changes++;
            last = change;
        };
        using (controller.BeginBatchEdit())
        {
            controller.CommitText("b", 2);
            controller.CommitText("c", 3);
            controller.SetSelection(new TextSelection(0, 3));
        }
        Equal("abc", controller.Value.Text);
        Equal(new TextSelection(0, 3), controller.Value.Selection);
        Equal(1, changes);
        Equal(controller.Version, last!.Version);
        Equal(1, controller.UndoCount);
        Equal(true, controller.Undo());
        Equal("a", controller.Value.Text);
    }),
    ("Nested batch edit remains atomic and rejects undo inside the batch", () =>
    {
        var controller = new TextEditController();
        int changes = 0;
        controller.Changed += (_, _) => changes++;
        using (controller.BeginBatchEdit())
        {
            controller.CommitText("a", 1);
            using (controller.BeginBatchEdit())
                controller.CommitText("b", 2);
            Throws<InvalidOperationException>(() => controller.Undo());
        }
        Equal("ab", controller.Value.Text);
        Equal(1, changes);
        Equal(1, controller.UndoCount);
    }),
    ("External update can defer until IME composition commits", () =>
    {
        var controller = new TextEditController
        {
            ExternalUpdatePolicy = ExternalTextUpdatePolicy.DeferUntilCompositionEnds
        };
        controller.SetComposingText("に", 1);
        controller.SetValue(new TextEditingValue("server",
            new TextSelection(6, 6)));
        Equal("に", controller.Value.Text);
        Equal(true, controller.HasDeferredExternalUpdate);
        controller.ApplyNativeSnapshot(new TextEditingValue("日本",
            new TextSelection(2, 2)));
        Equal("server", controller.Value.Text);
        Equal(false, controller.HasDeferredExternalUpdate);
        Equal(true, controller.Undo());
        Equal("日本", controller.Value.Text);
    }),
    ("External update can reject or cancel active composition", () =>
    {
        var rejecting = new TextEditController
        {
            ExternalUpdatePolicy = ExternalTextUpdatePolicy.RejectDuringComposition
        };
        rejecting.SetComposingText("x", 1);
        Throws<InvalidOperationException>(() => rejecting.SetValue(
            new TextEditingValue("server", new TextSelection(6, 6))));
        Equal("x", rejecting.Value.Text);
        Equal(true, rejecting.Value.Composing != null);

        var cancelling = new TextEditController();
        cancelling.SetComposingText("x", 1);
        cancelling.SetValue(new TextEditingValue("server", new TextSelection(6, 6)));
        Equal("server", cancelling.Value.Text);
        Equal<TextRange?>(null, cancelling.Value.Composing);
    }),
    ("Native snapshots keep provisional composition in one undo step", () =>
    {
        var controller = new TextEditController("A");
        controller.ApplyNativeSnapshot(new TextEditingValue("An",
            new TextSelection(2, 2), new TextRange(1, 2)));
        controller.ApplyNativeSnapshot(new TextEditingValue("Ani",
            new TextSelection(3, 3), new TextRange(1, 3)));
        Equal(0, controller.UndoCount);
        controller.ApplyNativeSnapshot(new TextEditingValue("Ani",
            new TextSelection(3, 3)));
        Equal(1, controller.UndoCount);
        Equal(true, controller.Undo());
        Equal("A", controller.Value.Text);
    }),
    ("Undo can cancel provisional composition", () =>
    {
        var controller = new TextEditController("abc");
        controller.SetComposingText("é", 4);
        Equal(true, controller.Undo());
        Equal("abc", controller.Value.Text);
        Equal<TextRange?>(null, controller.Value.Composing);
        Equal(true, controller.Redo());
        Equal("abcé", controller.Value.Text);
    }),
    ("Invalid composition update leaves state and version unchanged", () =>
    {
        var controller = new TextEditController("abc");
        long version = controller.Version;
        Throws<ArgumentOutOfRangeException>(() => controller.SetComposingText("d", 99));
        Equal("abc", controller.Value.Text);
        Equal<TextRange?>(null, controller.Value.Composing);
        Equal(version, controller.Version);
    }),
    ("Delete surrounding text keeps selected content", () =>
    {
        var controller = new TextEditController("abcdef");
        controller.SetSelection(new TextSelection(2, 4));
        controller.DeleteSurroundingText(1, 1);
        Equal("acdf", controller.Value.Text);
        Equal(new TextSelection(1, 3), controller.Value.Selection);
    }),
    ("Code-point deletion preserves supplementary characters and selection", () =>
    {
        var controller = new TextEditController("A😀B😀C");
        controller.SetSelection(new TextSelection(3, 4));
        controller.DeleteSurroundingCodePoints(1, 1);
        Equal("ABC", controller.Value.Text);
        Equal(new TextSelection(1, 2), controller.Value.Selection);
        Equal(true, controller.Undo());
        Equal("A😀B😀C", controller.Value.Text);
    }),
    ("Code-point deletion rejects a caret inside a surrogate pair", () =>
    {
        var controller = new TextEditController("A😀B");
        controller.SetSelection(new TextSelection(2, 2));
        long version = controller.Version;
        controller.DeleteSurroundingCodePoints(1, 0);
        Equal("A😀B", controller.Value.Text);
        Equal(version, controller.Version);
    }),
    ("Relative IME caret placement follows Android convention", () =>
    {
        var controller = new TextEditController("abcd");
        controller.SetSelection(new TextSelection(1, 3));
        controller.CommitTextRelative("XY", 1);
        Equal("aXYd", controller.Value.Text);
        Equal(new TextSelection(3, 3), controller.Value.Selection);
        controller.SetSelection(new TextSelection(1, 3));
        controller.CommitTextRelative("Z", 0);
        Equal("aZd", controller.Value.Text);
        Equal(new TextSelection(1, 1), controller.Value.Selection);
    }),
    ("Undo history is bounded without discarding newest changes", () =>
    {
        var controller = new TextEditController(historyLimit: 2);
        controller.CommitText("a", 1);
        controller.CommitText("b", 2);
        controller.CommitText("c", 3);
        Equal(2, controller.UndoCount);
        Equal(true, controller.Undo());
        Equal("ab", controller.Value.Text);
        Equal(true, controller.Undo());
        Equal("a", controller.Value.Text);
        Equal(false, controller.Undo());
        Throws<ArgumentOutOfRangeException>(() => new TextEditController(historyLimit: 0));
    }),
    ("Native tunnel resolves typed capabilities", () =>
    {
        var tunnel = new NativeTunnel();
        Equal<ITextInputCapability?>(null, tunnel.Get<ITextInputCapability>());
        Throws<NotSupportedException>(() => tunnel.Require<ITextInputCapability>());
        var capability = new FakeTextInputCapability();
        tunnel.Register<ITextInputCapability>(capability);
        Equal<ITextInputCapability>(capability, tunnel.Require<ITextInputCapability>());
    }),
    ("Text input session survives rebuild and rejects stale actions", () =>
    {
        var capability = new FakeTextInputCapability();
        using var coordinator = new TextInputCoordinator(capability);
        var first = new TextEditController();
        var second = new TextEditController();
        int firstActions = 0;
        int refreshedActions = 0;
        int secondActions = 0;
        var configuration = new TextInputConfiguration(NativeKeyboardType.Text);

        coordinator.Focus(first, configuration, _ => firstActions++);
        var firstSession = capability.LastSession!;
        var geometry = new NativeTextInputGeometry(
            new NativeRect(10, 20, 200, 50), new NativeRect(30, 25, 1, 20));
        coordinator.UpdateGeometry(geometry);
        Equal<NativeTextInputGeometry?>(geometry, firstSession.LastGeometry);
        coordinator.Focus(first, configuration, _ => refreshedActions++);
        Equal(1, capability.OpenCount);
        firstSession.Action(NativeInputAction.Done);
        Equal(0, firstActions);
        Equal(1, refreshedActions);

        coordinator.Focus(second, configuration, _ => secondActions++);
        Equal(true, firstSession.IsDisposed);
        firstSession.Action(NativeInputAction.Done);
        Equal(1, refreshedActions);
        capability.LastSession!.Action(NativeInputAction.Done);
        Equal(1, secondActions);
        coordinator.Blur();
        Equal<TextEditController?>(null, coordinator.FocusedController);
        Equal(true, capability.LastSession.IsDisposed);
    }),
    ("Published root belongs to the current tree during rebuilds", () =>
    {
        using var engine = new XenoEngine();
        using var bitmap = new SkiaSharp.SKBitmap(100, 100);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);

        int previousRoot = engine.ReplaceTree(() =>
        {
            var child = Compose.Box(20, 20);
            return Compose.Column(child);
        });
        Equal(1, previousRoot);
        engine.Refresh(canvas, 100, 100);

        int currentRoot = engine.ReplaceTree(() => Compose.Box(100, 100));
        Equal(0, currentRoot);
        engine.Refresh(canvas, 100, 100);
        Equal(1, engine.XenoUICacheMemory.EntityCount);
    }),
    ("Render cannot observe a tree before its root is published", () =>
    {
        using var engine = new XenoEngine();
        using var bitmap = new SkiaSharp.SKBitmap(100, 100);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.ReplaceTree(() => Compose.Box(100, 100));

        using var buildEntered = new ManualResetEventSlim();
        using var finishBuild = new ManualResetEventSlim();
        var replace = Task.Run(() => engine.ReplaceTree(() =>
        {
            Compose.Box(20, 20);
            buildEntered.Set();
            finishBuild.Wait();
            return Compose.Box(100, 100);
        }));

        Equal(true, buildEntered.Wait(TimeSpan.FromSeconds(2)));
        var render = Task.Run(() => engine.Refresh(canvas, 100, 100));
        Equal(false, render.Wait(TimeSpan.FromMilliseconds(100)));

        finishBuild.Set();
        Equal(true, Task.WaitAll(new Task[] { replace, render }, TimeSpan.FromSeconds(2)));
        Equal(1, replace.Result);
    }),
    ("Render waits for an atomic tree mutation", () =>
    {
        using var engine = new XenoEngine();
        Compose.Mount(engine);
        int root = Compose.Box(100, 100);
        using var bitmap = new SkiaSharp.SKBitmap(100, 100);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        using var mutationEntered = new ManualResetEventSlim();
        using var releaseMutation = new ManualResetEventSlim();

        var mutation = Task.Run(() => engine.SynchronizeTree(() =>
        {
            mutationEntered.Set();
            releaseMutation.Wait();
            return 0;
        }));

        Equal(true, mutationEntered.Wait(TimeSpan.FromSeconds(2)));
        var render = Task.Run(() => engine.Refresh(canvas, 100, 100, root));
        Equal(false, render.Wait(TimeSpan.FromMilliseconds(100)));

        releaseMutation.Set();
        Equal(true, Task.WaitAll(new[] { mutation, render }, TimeSpan.FromSeconds(2)));
    }),
    ("Scroll without overflow stops immediately", () =>
    {
        var scroll = new ScrollState
        {
            Offset = -80,
            Velocity = -15,
            OverscrollAmount = -12
        };
        scroll.UpdateMetrics(100, 200);
        Equal(false, scroll.IsScrollable);
        Equal(0f, scroll.CurrentOffset);
        Equal(0f, scroll.Velocity);
        Equal(0f, scroll.OverscrollAmount);
        Equal(false, scroll.AdvancePhysics(out bool changed));
        Equal(false, changed);
    }),
    ("Scroll clamps and stops when content shrinks", () =>
    {
        var scroll = new ScrollState();
        scroll.UpdateMetrics(1000, 200);
        scroll.Offset = -700;
        scroll.Velocity = -20;
        scroll.OverscrollAmount = -8;
        scroll.UpdateMetrics(300, 200);
        Equal(-100f, scroll.CurrentOffset);
        Equal(-100f, scroll.MinOffset);
        Equal(0f, scroll.Velocity);
        Equal(0f, scroll.OverscrollAmount);
    }),
    ("Fling stops on the content boundary", () =>
    {
        var scroll = new ScrollState();
        scroll.UpdateMetrics(1000, 200);
        scroll.Offset = -790;
        scroll.Velocity = -3000;
        Equal(false, scroll.AdvancePhysics(out bool changed));
        Equal(true, changed);
        Equal(-800f, scroll.CurrentOffset);
        Equal(0f, scroll.Velocity);
    }),
    ("Elastic motion settles in a bounded number of frames", () =>
    {
        var scroll = new ScrollState();
        scroll.UpdateMetrics(1000, 200);
        scroll.OverscrollAmount = 30;
        int frames = 0;
        while (scroll.AdvancePhysics(out _) && frames++ < 100) { }
        Equal(true, frames < 100);
        Equal(0f, scroll.OverscrollAmount);
    }),
    ("Normal Column scrolls and reports exact bounds", () =>
    {
        using var engine = new XenoEngine();
        Compose.Mount(engine);
        var scroll = new ScrollState();
        var root = Compose.Column(
            Compose.Box(100, 80),
            Compose.Box(100, 80)
        ).Size(100, 100).Scrollable(scroll);

        engine.LayoutSystem.Measure(root, 100, 100, engine.XenoUICacheMemory);
        engine.LayoutSystem.ArrangeEntity(root, 0, 0, 100, 100, engine.XenoUICacheMemory);
        Equal(true, scroll.IsScrollable);
        Equal(-60f, scroll.MinOffset);

        engine.HandlePointerDown(10, 50);
        engine.HandlePointerMove(10, 30);
        engine.HandlePointerMove(10, 10);
        engine.HandlePointerUp(10, 10);
        Equal(true, scroll.CurrentOffset < 0);
    }),
    ("Legacy indexed lazy overload is virtualized and keeps its ScrollState", () =>
    {
        using var engine = new XenoEngine();
        var scroll = new ScrollState();
        int built = 0;
        engine.ReplaceTree(() => Compose.LazyColumn(scroll, 10_000, 20, _ =>
        {
            built++;
            return Compose.Box(100, 20);
        }).Size(100, 200));
        Equal(true, built < 100);
        using var bitmap = new SkiaSharp.SKBitmap(100, 200);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.Refresh(canvas, 100, 200);
        scroll.Offset = -50_000;
        for (int i = 0; i < 3; i++) engine.Refresh(canvas, 100, 200);
        Equal(-50_000f, scroll.CurrentOffset);
        Equal(true, built < 300);
        Equal(true, engine.XenoUICacheMemory.EntityCount < 300);
    }),
    ("Data lazy column measures items and keeps a bounded materialized window", () =>
    {
        using var engine = new XenoEngine();
        var state = new LazyListState();
        var items = Enumerable.Range(0, 10_000).ToArray();
        int built = 0;
        using var bitmap = new SkiaSharp.SKBitmap(120, 220);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);

        engine.ReplaceTree(() => Compose.LazyColumn(items, item =>
        {
            built++;
            return Compose.Box(100, item % 2 == 0 ? 20 : 30);
        }, state: state).Size(100, 200));
        engine.Refresh(canvas, 120, 220);

        Equal(true, built < 100);
        Equal(true, engine.XenoUICacheMemory.EntityCount < 100);
        Equal(true, state.IsScrollable);

        state.Scroll.Offset = -50_000;
        engine.Refresh(canvas, 120, 220);

        Equal(true, state.FirstVisibleItemIndex > 1_000);
        Equal(true, engine.XenoUICacheMemory.EntityCount < 100);
        Equal(true, built < 200);
    }),
    ("Data lazy row provides a default presenter without an extent", () =>
    {
        using var engine = new XenoEngine();
        var state = new LazyListState();
        string[] items = ["one", "a wider item", "three", "four", "five", "six"];
        using var bitmap = new SkiaSharp.SKBitmap(180, 80);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);

        engine.ReplaceTree(() => Compose.LazyRow(items, state: state).Size(160, 60));
        engine.Refresh(canvas, 180, 80);

        Equal(6, state.MaterializedLast - state.MaterializedFirst);
        Equal(true, state.Scroll.ContentHeight > 0);
    }),
    ("Data lazy list recycles entities strings and callbacks across long jumps", () =>
    {
        using var engine = new XenoEngine();
        var state = new LazyListState();
        var items = Enumerable.Range(0, 20_000).ToArray();
        int selected = -1;
        using var bitmap = new SkiaSharp.SKBitmap(140, 240);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);

        engine.ReplaceTree(() => Compose.LazyColumn(items, item =>
            Compose.Text($"Item {item}", 14)
                .Height(item % 3 == 0 ? 22 : 31)
                .Clickable(() => selected = item),
            key: item => item, state: state).Size(120, 220));
        engine.Refresh(canvas, 140, 240);

        foreach (float offset in new[] { -2_000f, -20_000f, -80_000f, -200_000f, -10_000f })
        {
            state.Scroll.Offset = offset;
            engine.Refresh(canvas, 140, 240);
        }

        Equal(-1, selected);
        Equal(true, engine.XenoUICacheMemory.EntityCount < 200);
        Equal(true, engine.XenoUICacheMemory.Strings.Count < 100);
        Equal(true, engine.XenoUICacheMemory.Callbacks.Count < 100);
    }),
    ("Data lazy list clamps retained scroll when its source shrinks", () =>
    {
        using var engine = new XenoEngine();
        var state = new LazyListState();
        IReadOnlyList<int> items = Enumerable.Range(0, 10_000).ToArray();
        using var bitmap = new SkiaSharp.SKBitmap(120, 220);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);

        engine.ReplaceTree(() => Compose.LazyColumn(items,
            item => Compose.Box(100, 20), state: state).Size(100, 200));
        engine.Refresh(canvas, 120, 220);
        state.Scroll.Offset = -100_000;
        engine.Refresh(canvas, 120, 220);
        Equal(true, state.FirstVisibleItemIndex > 1_000);

        items = Enumerable.Range(0, 5).ToArray();
        engine.ReplaceTree(() => Compose.LazyColumn(items,
            item => Compose.Box(100, 20), state: state).Size(100, 200));
        engine.Refresh(canvas, 120, 220);

        Equal(0f, state.CurrentOffset);
        Equal(true, state.FirstVisibleItemIndex < 5);
        Equal(false, state.IsScrollable);
    }),
    ("Implicit data lazy state survives a full tree rebuild", () =>
    {
        using var engine = new XenoEngine();
        var items = Enumerable.Range(0, 1_000).ToArray();
        using var bitmap = new SkiaSharp.SKBitmap(120, 220);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        int lazyId = -1;

        int Build()
        {
            var list = Compose.LazyColumn(items, item => Compose.Box(100, 20))
                .Size(100, 200);
            lazyId = list.Id;
            return list;
        }

        engine.ReplaceTree(Build);
        engine.Refresh(canvas, 120, 220);
        var firstState = engine.XenoUICacheMemory.ScrollTable.Get(lazyId)!;
        firstState.Offset = -600;
        engine.Refresh(canvas, 120, 220);

        engine.ReplaceTree(Build);
        var rebuiltState = engine.XenoUICacheMemory.ScrollTable.Get(lazyId)!;
        engine.Refresh(canvas, 120, 220);

        Equal(true, ReferenceEquals(firstState, rebuiltState));
        Equal(true, rebuiltState.CurrentOffset < -500);
    }),
    ("Implicit lazy state does not leak between different call sites", () =>
    {
        using var engine = new XenoEngine();
        var items = Enumerable.Range(0, 1_000).ToArray();
        using var bitmap = new SkiaSharp.SKBitmap(220, 220);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        int lazyId = -1;

        int BuildRow()
        {
            var list = Compose.LazyRow(items, item => Compose.Box(40, 60)).Size(200, 80);
            lazyId = list.Id;
            return list;
        }

        int BuildColumn()
        {
            var list = Compose.LazyColumn(items, item => Compose.Box(100, 20)).Size(100, 200);
            lazyId = list.Id;
            return list;
        }

        engine.ReplaceTree(BuildRow);
        engine.Refresh(canvas, 220, 220);
        engine.XenoUICacheMemory.ScrollTable.Get(lazyId)!.Offset = -500;
        engine.Refresh(canvas, 220, 220);

        engine.ReplaceTree(BuildColumn);
        var columnState = engine.XenoUICacheMemory.ScrollTable.Get(lazyId)!;
        engine.Refresh(canvas, 220, 220);

        Equal(0f, columnState.CurrentOffset);
    }),
    ("Keyed lazy measurements follow items after a source reorder", () =>
    {
        var state = new LazyListState();
        string[] first = ["short", "tall"];
        state.Configure(2, false, first, true);
        state.PrepareItem(0, "short");
        state.RecordMeasurement(0, 20, "short");
        state.PrepareItem(1, "tall");
        state.RecordMeasurement(1, 80, "tall");

        string[] reordered = ["tall", "short"];
        state.Configure(2, false, reordered, true);
        state.PrepareItem(0, "tall");
        state.PrepareItem(1, "short");

        Equal(80f, state.EstimateItemExtent(0));
        Equal(20f, state.EstimateItemExtent(1));
    }),
    ("Variable lazy measurements preserve the visible anchor", () =>
    {
        var state = new LazyListState();
        int[] items = Enumerable.Range(0, 100).ToArray();
        state.Configure(items.Length, false, items, false);
        state.FirstVisibleItemIndex = 50;
        state.Scroll.Offset = -state.EstimateItemStart(50, 0);
        float before = state.EstimateItemStart(50, 0) + state.Scroll.Offset;

        state.RecordMeasurement(0, 96, null);

        float after = state.EstimateItemStart(50, 0) + state.Scroll.Offset;
        Equal(before, after);
    }),
    ("Nested lazy row and vertical page arbitrate scroll by gesture axis", () =>
    {
        using var engine = new XenoEngine();
        var pageState = new ScrollState();
        var rowState = new LazyListState();
        var items = Enumerable.Range(0, 20).ToArray();
        using var bitmap = new SkiaSharp.SKBitmap(220, 320);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);

        engine.ReplaceTree(() => Compose.Column(
            Compose.Box(200, 80),
            Compose.LazyRow(items, item => Compose.Box(100, 80), state: rowState)
                .Size(200, 80),
            Compose.Box(200, 500)
        ).Size(200, 300).Scrollable(pageState));
        engine.Refresh(canvas, 220, 320);

        engine.HandlePointerDown(170, 120);
        engine.HandlePointerMove(100, 120);
        engine.HandlePointerMove(30, 120);
        engine.HandlePointerUp(30, 120);
        Equal(true, rowState.CurrentOffset < 0);
        Equal(0f, pageState.CurrentOffset);

        float rowOffset = rowState.CurrentOffset;
        engine.HandlePointerDown(100, 140);
        engine.HandlePointerMove(100, 90);
        engine.HandlePointerMove(100, 30);
        engine.HandlePointerUp(100, 30);
        Equal(rowOffset, rowState.CurrentOffset);
        Equal(true, pageState.CurrentOffset < 0);
    }),
    ("Flex lazy list uses the remaining viewport height", () =>
    {
        using var engine = new XenoEngine();
        Compose.Mount(engine);
        var scroll = new ScrollState();
        var list = Compose.LazyColumn(scroll, 10, 50, _ => Compose.Box(100, 50))
            .FlexGrow(1);
        var root = Compose.Column(
            Compose.Box(100, 100),
            list
        ).Size(100, 300);

        engine.LayoutSystem.Measure(root, 100, 300, engine.XenoUICacheMemory);
        engine.LayoutSystem.ArrangeEntity(root, 0, 0, 100, 300, engine.XenoUICacheMemory);

        ref var listTransform = ref engine.XenoUICacheMemory.Transforms.Get(list);
        Equal(200f, listTransform.Height);
        Equal(200f, scroll.ViewportHeight);
        Equal(500f, scroll.ContentHeight);
        Equal(-300f, scroll.MinOffset);
        Equal(true, scroll.IsScrollable);
    }),
    ("Native back contract pops XenoUI before platform fallback", () =>
    {
        using var engine = new XenoEngine();
        var app = new NavigationTestApp
        {
            Engine = engine
        };
        int rebuilds = 0;
        app.OnRebuildRequested = () => rebuilds++;
        app.InitialBuild();

        Equal(typeof(NavigationRootPage), app.ActivePage?.GetType());
        Equal(1, app.BodyCalls);
        Equal(false, app.CanGoBack);
        Equal(false, app.TryGoBack());

        app.Navigate<NavigationDetailsPage>();
        Equal(true, app.CanGoBack);
        Equal(typeof(NavigationDetailsPage), app.ActivePage?.GetType());
        Equal(true, app.TryGoBack());
        Equal(typeof(NavigationRootPage), app.ActivePage?.GetType());
        Equal(false, app.CanGoBack);
        Equal(false, app.TryGoBack());
        Equal(2, rebuilds);
    }),
    ("Navigation keeps two scenes alive and never rebuilds during frames", () =>
    {
        using var engine = new XenoEngine();
        int builds = 0;
        engine.ReplaceTree(() => { builds++; return Compose.Text("first"); });
        bool completed = false;
        engine.TransitionTo(() => { builds++; return Compose.Text("second"); },
            NavTransitions.Fade(10_000), () => completed = true);
        Equal(2, Enumerable.Range(0, engine.XenoUICacheMemory.EntityCount)
            .Where(i => engine.XenoUICacheMemory.EntityStates.Get(i).IsAlive)
            .Select(i => engine.XenoUICacheMemory.EntityStates.Get(i).SceneId)
            .Distinct().Count());
        using var bitmap = new SkiaSharp.SKBitmap(240, 160);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        for (int i = 0; i < 10; i++) engine.Refresh(canvas, 240, 160);
        Equal(2, builds);
        Equal(false, completed);
        engine.ReplaceActiveTree(() => Compose.Text("third"));
        Equal(true, completed);
    }),
    ("Compiled transition tracks allocate zero bytes and never recall custom easing", () =>
    {
        int easingCalls = 0;
        var transition = NavTransition.Create()
            .Enter(scene => scene.Animate(NavAnimatedProperty.TranslationX, 1, 0, value =>
            {
                easingCalls++;
                return value * value;
            }, samples: 33))
            .Exit(scene => scene.Opacity(1, 0))
            .Build();
        Equal(33, easingCalls);
        var outgoing = SceneVisualState.Identity;
        var incoming = SceneVisualState.Identity;
        transition.Evaluate(0.5f, ref outgoing, ref incoming);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10_000; i++)
            transition.Evaluate((i % 1000) / 999f, ref outgoing, ref incoming);
        Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        Equal(33, easingCalls);
        var reversed = transition.Reversed();
        reversed.Evaluate(0, ref outgoing, ref incoming);
        Equal(0f, outgoing.TranslationX);
        reversed.Evaluate(1, ref outgoing, ref incoming);
        Equal(1f, outgoing.TranslationX);
        Equal(33, easingCalls);
    }),
    ("A warmed navigation frame allocates zero managed bytes", () =>
    {
        using var engine = new XenoEngine();
        using var bitmap = new SkiaSharp.SKBitmap(320, 240);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.ReplaceTree(() => Compose.Box(320, 240).Background(0xFF111827));
        engine.Refresh(canvas, 320, 240);
        engine.TransitionTo(() => Compose.Box(320, 240).Background(0xFF6D28D9),
            NavTransitions.SlideHorizontal(30_000), () => { });
        for (int i = 0; i < 4; i++) engine.Refresh(canvas, 320, 240);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) engine.Refresh(canvas, 320, 240);
        Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }),
    ("Entity generations reject a callback handle after slot reuse", () =>
    {
        using var engine = new XenoEngine();
        int root = engine.ReplaceTree(() => Compose.Box(10, 10));
        EntityHandle stale = engine.GetEntityHandle(root);
        engine.ReplaceActiveTree(() => Compose.Box(20, 20));
        Equal(false, engine.IsAlive(stale));
    }),
    ("Page lifecycle commits exactly once with operation transitions", () =>
    {
        using var engine = new XenoEngine();
        var app = new LifecycleNavigationApp { Engine = engine };
        app.InitialBuild();
        Equal((1, 1, 0), (app.Root.Created, app.Root.Activated, app.Root.Deactivated));
        app.OpenAnimatedDetails();
        Equal(true, app.TryGoBack());
        app.CommitPendingForTest();
        Equal((1, 0, 0), (app.Root.Activated, app.Details.Activated,
            app.Details.Deactivated));
        app.OpenDetails();
        Equal((1, 1), (app.Root.Deactivated, app.Details.Activated));
        Equal(true, app.TryGoBack());
        Equal((2, 1), (app.Root.Activated, app.Details.Deactivated));
        app.Detach();
        Equal((1, 1), (app.Root.Destroyed, app.Details.Destroyed));
    }),
    ("NavigationScaffold preserves an independent stack per destination", () =>
    {
        ScaffoldRootPage.Reset();
        ScaffoldSecondPage.Reset();
        using var engine = new XenoEngine();
        var app = new ScaffoldTestApp { Engine = engine };
        app.InitialBuild();
        Equal(1, ScaffoldRootPage.BodyCalls);
        Equal(0, ScaffoldSecondPage.BodyCalls);
        EntityHandle homeRoot = app.SceneRoot(0);
        EntityHandle chromeRoot = engine.ScaffoldChromeRoot;
        using var bitmap = new SkiaSharp.SKBitmap(1080, 2400);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.Refresh(canvas, 1080, 2400);
        ScaffoldRootPage.Scroll.Offset = 37;
        ScaffoldRootPage.Lazy.Scroll.Offset = -19;
        var destinationTaps = Enumerable.Range(0, engine.XenoUICacheMemory.EntityCount)
            .Where(i => engine.GetInputPriority(i) == 3 &&
                engine.XenoUICacheMemory.Interactions.Get(i).TapCallbackId >= 0)
            .ToArray();
        Equal(2, destinationTaps.Length);
        ref var peopleBounds = ref engine.XenoUICacheMemory.Transforms.Get(destinationTaps[1]);
        engine.HandlePointerDown(peopleBounds.X + peopleBounds.Width / 2,
            peopleBounds.Y + peopleBounds.Height / 2);
        engine.HandlePointerUp(peopleBounds.X + peopleBounds.Width / 2,
            peopleBounds.Y + peopleBounds.Height / 2);
        Equal(typeof(ScaffoldSecondPage), app.ActivePage?.GetType());
        Equal(1, ScaffoldRootPage.BodyCalls);
        Equal(1, ScaffoldSecondPage.BodyCalls);
        EntityHandle secondRoot = app.SceneRoot(1);
        Equal(false, engine.IsEntityInteractive(homeRoot.Id));
        Equal(true, engine.IsEntityInteractive(secondRoot.Id));
        app.Navigation.SelectDestination(0);
        Equal(1, ScaffoldRootPage.BodyCalls);
        Equal(homeRoot, app.SceneRoot(0));
        Equal(chromeRoot, engine.ScaffoldChromeRoot);
        app.OpenDetails();
        Equal(typeof(ScaffoldDetailsPage), app.ActivePage?.GetType());
        EntityHandle detailRoot = app.SceneRoot(0);
        app.Navigation.SelectDestination(1);
        Equal(typeof(ScaffoldSecondPage), app.ActivePage?.GetType());
        app.SetWindowWidth(700);
        Equal(NavigationMode.Rail, app.Navigation.EffectiveMode);
        Equal(detailRoot, app.SceneRoot(0));
        Equal(secondRoot, app.SceneRoot(1));
        Equal(false, chromeRoot == engine.ScaffoldChromeRoot);
        app.SetWindowWidth(900);
        Equal(NavigationMode.Drawer, app.Navigation.EffectiveMode);
        Equal(detailRoot, app.SceneRoot(0));
        Equal(secondRoot, app.SceneRoot(1));
        Equal(false, app.Navigation.IsDrawerOpen);
        app.Navigation.OpenDrawer();
        Equal(true, app.Navigation.IsDrawerOpen);
        Equal(0f, engine.XenoUICacheMemory.Transforms.Get(app.RootEntityId).X);
        Equal(true, app.TryGoBack());
        Equal(false, app.Navigation.IsDrawerOpen);
        app.Navigation.SelectDestination(0);
        Equal(typeof(ScaffoldDetailsPage), app.ActivePage?.GetType());
        Equal(true, app.CanGoBack);
        Equal(true, app.TryGoBack());
        Equal(homeRoot, app.SceneRoot(0));
        Equal(1, ScaffoldRootPage.BodyCalls);
        Equal(1, ScaffoldSecondPage.BodyCalls);
        Equal("retained", ScaffoldRootPage.Editor.Value.Text);
        Equal(37f, ScaffoldRootPage.Scroll.Offset);
        Equal(-19f, ScaffoldRootPage.Lazy.Scroll.Offset);
    }),
    ("NavigationScaffold uses configured retained destination transitions", () =>
    {
        ScaffoldRootPage.Reset();
        ScaffoldSecondPage.Reset();
        using var engine = new XenoEngine();
        var app = new ScaffoldTestApp { Engine = engine };
        app.InitialBuild();
        using var bitmap = new SkiaSharp.SKBitmap(1080, 2400);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.Refresh(canvas, 1080, 2400);
        app.Navigation.TransitionFromTo<ScaffoldRootPage, ScaffoldSecondPage>(
            ScaffoldTestApp.ForwardDestination, ScaffoldTestApp.BackwardDestination);
        app.Navigation.SelectDestination(1);
        Equal(ScaffoldTestApp.ForwardDestination, engine.ActiveNavigationTransition);
        engine.Refresh(canvas, 1080, 2400);
        int homeItem = Enumerable.Range(0, engine.XenoUICacheMemory.EntityCount)
            .First(i => engine.GetInputPriority(i) == 3 &&
                engine.XenoUICacheMemory.Interactions.Get(i).TapCallbackId >= 0);
        ref var homeBounds = ref engine.XenoUICacheMemory.Transforms.Get(homeItem);
        engine.HandlePointerDown(homeBounds.X + homeBounds.Width / 2,
            homeBounds.Y + homeBounds.Height / 2);
        engine.HandlePointerUp(homeBounds.X + homeBounds.Width / 2,
            homeBounds.Y + homeBounds.Height / 2);
        Equal(typeof(ScaffoldRootPage), app.ActivePage?.GetType());
        Equal(ScaffoldTestApp.BackwardDestination, engine.ActiveNavigationTransition);
        Equal(1, ScaffoldRootPage.BodyCalls);
        Equal(1, ScaffoldSecondPage.BodyCalls);
        Equal(1, ScaffoldRootPage.Activated);
        Equal(0, ScaffoldSecondPage.Activated);
    }),
    ("Custom scaffold chrome stays mounted and redirects selection in place", () =>
    {
        using var engine = new XenoEngine();
        var app = new PersistentChromeTestApp { Engine = engine };
        app.InitialBuild();
        using var bitmap = new SkiaSharp.SKBitmap(480, 800);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.Refresh(canvas, 480, 800);

        EntityHandle chromeRoot = engine.ScaffoldChromeRoot;
        Equal(1, app.BottomBarCalls);
        ref readonly var initialBounds = ref engine.XenoUICacheMemory.Transforms
            .Get(app.SurfaceIds[1]);
        var stableBounds = (initialBounds.X, initialBounds.Y,
            initialBounds.Width, initialBounds.Height);

        app.Navigation.SelectDestination(1);
        Equal(chromeRoot, engine.ScaffoldChromeRoot);
        Equal(1, app.BottomBarCalls);
        Equal(true, engine.IsNavigationSelectionTransitionActive);
        Equal(false, engine.XenoUICacheMemory.Interactions.Get(app.FabId).IsEnabled);
        engine.Refresh(canvas, 480, 800);
        ref readonly var animatedBounds = ref engine.XenoUICacheMemory.Transforms
            .Get(app.SurfaceIds[1]);
        Equal(stableBounds, (animatedBounds.X, animatedBounds.Y,
            animatedBounds.Width, animatedBounds.Height));
        Equal(true, engine.XenoUICacheMemory.Visuals
            .Get(app.IndicatorId).TranslationX > 0);

        app.Navigation.SelectDestination(0);
        Equal(chromeRoot, engine.ScaffoldChromeRoot);
        Equal(1, app.BottomBarCalls);
        Equal(true, engine.IsNavigationSelectionTransitionActive);
        Equal(true, engine.XenoUICacheMemory.Interactions.Get(app.FabId).IsEnabled);
    }),
    ("Retained destination frames allocate zero managed bytes after warm-up", () =>
    {
        ScaffoldRootPage.Reset();
        ScaffoldSecondPage.Reset();
        using var engine = new XenoEngine();
        var app = new ScaffoldTestApp { Engine = engine };
        app.InitialBuild();
        app.Navigation.TransitionFromTo<ScaffoldRootPage, ScaffoldSecondPage>(
            ScaffoldTestApp.ForwardDestination, ScaffoldTestApp.BackwardDestination);
        using var bitmap = new SkiaSharp.SKBitmap(480, 800);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.Refresh(canvas, 480, 800);
        app.Navigation.SelectDestination(1);
        for (int i = 0; i < 4; i++) engine.Refresh(canvas, 480, 800);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) engine.Refresh(canvas, 480, 800);
        Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        Equal(1, ScaffoldRootPage.BodyCalls);
        Equal(1, ScaffoldSecondPage.BodyCalls);
    }),
    ("CenterContent centers a child on both axes", () =>
    {
        using var engine = new XenoEngine();
        Compose.Mount(engine);
        var child = Compose.Box(20, 10);
        var parent = Compose.Box(100, 80, child).CenterContent();

        engine.LayoutSystem.Measure(parent, 100, 80, engine.XenoUICacheMemory);
        engine.LayoutSystem.ArrangeEntity(parent, 0, 0, 100, 80, engine.XenoUICacheMemory);

        ref var childTransform = ref engine.XenoUICacheMemory.Transforms.Get(child);
        Equal(40f, childTransform.X);
        Equal(35f, childTransform.Y);
    }),
    ("Text alignment is explicit and preserves padding in measurement", () =>
    {
        using var engine = new XenoEngine();
        Compose.Mount(engine);
        engine.LayoutSystem.TextMeasurer = (_, _, _) => (40, 20);
        var text = Compose.Text("Centered", 16)
            .Padding(new Spacing(10, 5, 10, 5))
            .TextAlign(TextAlignment.Center);

        engine.LayoutSystem.Measure(text, 200, 100, engine.XenoUICacheMemory);

        ref var textData = ref engine.XenoUICacheMemory.Texts.Get(text);
        ref var textLayout = ref engine.XenoUICacheMemory.LayoutCache.Get(text);
        Equal(TextAlignment.Center, textData.Alignment);
        Equal(40f, textData.MeasuredAdvance);
        Equal(60f, textLayout.DesiredWidth);
        Equal(30f, textLayout.DesiredHeight);
    }),
    ("Clickable descendants follow scroll translation and viewport clipping", () =>
    {
        using var engine = new XenoEngine();
        Compose.Mount(engine);
        var scroll = new ScrollState();
        int taps = 0;
        var button = Compose.Box(100, 40).Clickable(() => taps++);
        var root = Compose.Column(
            Compose.Box(100, 100),
            button,
            Compose.Box(100, 100)
        ).Size(100, 100).Scrollable(scroll);

        engine.LayoutSystem.Measure(root, 100, 100, engine.XenoUICacheMemory);
        engine.LayoutSystem.ArrangeEntity(root, 0, 0, 100, 100, engine.XenoUICacheMemory);
        scroll.Offset = -80;

        // Layout y=100 becomes painted y=20 after the scroll translation.
        engine.HandlePointerDown(50, 30);
        engine.HandlePointerUp(50, 30);
        Equal(1, taps);

        // This point intersects the translated button bounds but lies outside
        // the viewport, so the scroll clip must reject it.
        scroll.Offset = 10;
        engine.HandlePointerDown(50, 115);
        engine.HandlePointerUp(50, 115);
        Equal(1, taps);
    }),
    ("Reactive bindings expire on reset and disposal", () =>
    {
        using var engine = new XenoEngine();
        Compose.Mount(engine);
        var text = new State<string>("old");
        var count = new State<int>(1);
        Compose.Text(text);
        Compose.Text(count);
        var handler = new ReactiveString(0, 1);
        handler.AppendFormatted(count);
        Compose.Text(handler);
        engine.Reset();
        var replacement = Compose.Text("replacement");
        text.Value = "new";
        count.Value = 2;
        Equal("replacement", engine.XenoUICacheMemory.Strings.Get(engine.XenoUICacheMemory.Texts.Get(replacement).StringId));
        Compose.Text(text);
        Compose.Text(count);
        Compose.Text(handler);
        engine.Dispose();
        text.Value = "after disposal";
        count.Value = 3;
    }),
    ("Reactive callbacks stay bound to their owning engine", () =>
    {
        using var first = new XenoEngine();
        using var second = new XenoEngine();
        var state = new State<string>("first");
        Compose.Mount(first);
        var original = Compose.Text(state);
        Compose.Mount(second);
        var other = Compose.Text("second");
        state.Value = "updated";
        Equal("updated", first.XenoUICacheMemory.Strings.Get(first.XenoUICacheMemory.Texts.Get(original).StringId));
        Equal("second", second.XenoUICacheMemory.Strings.Get(second.XenoUICacheMemory.Texts.Get(other).StringId));
        first.Dispose();
        Compose.Text("still mounted");
    }),
    ("Reset cancels gestures before slots are recycled", () =>
    {
        using var engine = new XenoEngine();
        Compose.Mount(engine);
        int taps = 0;
        var button = Compose.Box(100, 100).Clickable(() => taps++);
        engine.XenoUICacheMemory.Transforms.Get(button) = new TransformComponent { Width = 100, Height = 100 };
        engine.HandlePointerDown(10, 10);
        engine.Reset();
        engine.HandlePointerCancel();
        var replacement = Compose.Box(100, 100).Clickable(() => taps++);
        engine.XenoUICacheMemory.Transforms.Get(replacement) = new TransformComponent { Width = 100, Height = 100 };
        engine.HandlePointerUp(10, 10);
        Equal(0, taps);
    }),
    ("Slab rejects non-positive capacity", () =>
    {
        Throws<ArgumentOutOfRangeException>(() => { using var slab = new XenoSlab<int>(0); });
        Throws<ArgumentOutOfRangeException>(() => { using var slab = new XenoSlab<int>(-1); });
    }),
    ("Slab grows and preserves values", () =>
    {
        using var slab = new XenoSlab<long>(1);
        for (int i = 0; i < 4096; i++) Equal(i, slab.Push((long)i * i));
        Equal(4096, slab.Count);
        for (int i = 0; i < slab.Count; i++) Equal((long)i * i, slab.Get(i));
        slab.Get(2000) = 17;
        Equal(17L, slab.Get(2000));
    }),
    ("Slab rejects slots outside its live range", () =>
    {
        using var slab = new XenoSlab<int>(8);
        Throws<ArgumentOutOfRangeException>(() => { _ = slab.Get(0); });
        slab.Push(42);
        Throws<ArgumentOutOfRangeException>(() => { _ = slab.Get(-1); });
        Throws<ArgumentOutOfRangeException>(() => { _ = slab.Get(1); });
        Throws<ArgumentOutOfRangeException>(() => { _ = slab.Get(int.MaxValue); });
    }),
    ("Slab clear invalidates old slots and supports reuse", () =>
    {
        using var slab = new XenoSlab<int>(2);
        slab.Push(12);
        slab.Push(13);
        slab.Clear();
        Equal(0, slab.Count);
        Throws<ArgumentOutOfRangeException>(() => { _ = slab.Get(0); });
        Equal(0, slab.Push(99));
        Equal(99, slab.Get(0));
        Throws<ArgumentOutOfRangeException>(() => { _ = slab.Get(1); });
    }),
    ("Slab dispose is idempotent and rejects further access", () =>
    {
        var slab = new XenoSlab<int>(1);
        slab.Push(7);
        slab.Dispose();
        slab.Dispose();
        Equal(0, slab.Count);
        Throws<ObjectDisposedException>(() => slab.Push(8));
        Throws<ObjectDisposedException>(() => slab.Clear());
        Throws<ObjectDisposedException>(() => { _ = slab.Get(0); });
    }),
    ("Cache keeps slabs aligned and rejects use after dispose", () =>
    {
        var cache = new XenoUICacheMemory(1);
        Equal(0, cache.CreateEntity(default(StyleComponent)));
        Equal(1, cache.EntityCount);
        Equal(cache.EntityCount, cache.Transforms.Count);
        Equal(cache.EntityCount, cache.Interactions.Count);
        Equal(cache.EntityCount, cache.Images.Count);
        cache.Reset();
        Equal(0, cache.EntityCount);
        cache.Dispose();
        cache.Dispose();
        Throws<ObjectDisposedException>(() => cache.CreateEntity(default(StyleComponent)));
        Throws<ObjectDisposedException>(() => cache.Reset());
    }),
    ("Pointer cancellation releases press without invoking tap", () =>
    {
        using var engine = new XenoEngine();
        int id = engine.CreateEntity(default, default);
        engine.XenoUICacheMemory.Transforms.Get(id) = new TransformComponent
        {
            X = 0,
            Y = 0,
            Width = 100,
            Height = 100
        };

        int tapCount = 0;
        int callbackId = engine.XenoUICacheMemory.Callbacks.Add(() => tapCount++);
        ref var interaction = ref engine.XenoUICacheMemory.Interactions.Get(id);
        interaction.TapCallbackId = callbackId;

        engine.HandlePointerDown(10, 10);
        Equal(InteractionState.Pressed, interaction.State);
        engine.HandlePointerCancel();
        Equal(InteractionState.Idle, interaction.State);
        engine.HandlePointerUp(10, 10);
        Equal(0, tapCount);
    }),
    ("Empty and null text render without failing the frame", () =>
    {
        using var engine = new XenoEngine();
        var text = new State<string>("a");
        var nullable = new State<string?>(null);
        engine.ReplaceTree(() => Compose.Column(
            Compose.Text(""), Compose.Text(text), Compose.Text(nullable),
            Compose.Text("").TextAlign(TextAlignment.Center)).Size(200, 200));
        using var bitmap = new SkiaSharp.SKBitmap(200, 200);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.Refresh(canvas, 200, 200);
        text.Value = "";
        engine.Refresh(canvas, 200, 200);
        text.Value = "b";
        engine.Refresh(canvas, 200, 200);
        text.Value = "";
        engine.Refresh(canvas, 200, 200);
    }),
    ("Implicit nested lazy states stay bounded while scrolling", () =>
    {
        using var engine = new XenoEngine();
        var outer = new LazyListState();
        var row = Enumerable.Range(0, 20).ToArray();
        engine.ReplaceTree(() => Compose.LazyColumn(Enumerable.Range(0, 5000).ToArray(),
            _ => Compose.LazyRow(row, x => Compose.Box(40, 40)).Height(40),
            state: outer).Size(200, 400));
        using var bitmap = new SkiaSharp.SKBitmap(200, 400);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.Refresh(canvas, 200, 400);
        var field = typeof(XenoEngine).GetField("_implicitLazyStates",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var states = (System.Collections.ICollection)field.GetValue(engine)!;
        for (int step = 1; step <= 300; step++)
        {
            outer.Scroll.Offset = -step * 600;
            engine.Refresh(canvas, 200, 400);
        }
        Equal(true, states.Count <= 600);
        // Scrolling back rebuilds the same items and finds their previous state.
        int before = states.Count;
        outer.Scroll.Offset = -300 * 600;
        engine.Refresh(canvas, 200, 400);
        Equal(true, states.Count <= before + 64);
    }),
    ("A rebuild during a press neither fires a stale callback nor a recycled one", () =>
    {
        using var engine = new XenoEngine();
        int oldTaps = 0, newTaps = 0;
        engine.ReplaceTree(() => Compose.Column(
            Compose.Box(100, 100).Background(0xFF000000).Clickable(() => oldTaps++)));
        using var bitmap = new SkiaSharp.SKBitmap(100, 100);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.Refresh(canvas, 100, 100);
        engine.HandlePointerDown(50, 50);
        for (int i = 0; i < 3; i++)
            engine.ReplaceActiveTree(() => Compose.Column(
                Compose.Box(100, 100).Background(0xFF000000).Clickable(() => newTaps++)));
        engine.Refresh(canvas, 100, 100);
        engine.HandlePointerUp(50, 50);
        Equal(0, oldTaps);
        Equal(0, newTaps);
        engine.HandlePointerDown(50, 50);
        engine.HandlePointerUp(50, 50);
        Equal(1, newTaps);
    }),
    ("Keyboard dismissal caused by a render-thread rewindow runs on the control thread", () =>
    {
        var queue = new Queue<Action>();
        using var engine = new XenoEngine
        {
            ControlDispatcher = new UiDispatcherCapability(queue.Enqueue)
        };
        var controller = new TextEditController("x");
        var state = new LazyListState();
        int dismissed = 0, dismissedThread = -1;
        engine.TextInputDismissed += () =>
        {
            dismissed++;
            dismissedThread = Environment.CurrentManagedThreadId;
        };
        engine.ReplaceTree(() => Compose.LazyColumn(Enumerable.Range(0, 500).ToArray(),
            i => i == 0 ? Compose.TextField(controller).Size(100, 40) : Compose.Box(100, 40),
            state: state).Size(100, 200));
        using var bitmap = new SkiaSharp.SKBitmap(100, 200);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.Refresh(canvas, 100, 200);
        engine.HandlePointerDown(20, 20);
        engine.HandlePointerUp(20, 20);
        Equal(true, engine.GetActiveCaretRect() is not null);
        state.Scroll.Offset = -10000;
        var worker = new Thread(() => engine.Refresh(canvas, 100, 200));
        worker.Start();
        worker.Join();
        Equal(0, dismissed);
        while (queue.TryDequeue(out var action)) action();
        Equal(1, dismissed);
        Equal(Environment.CurrentManagedThreadId, dismissedThread);
    }),
    ("Deferred hosts build lazy items on the control thread, never in the frame", () =>
    {
        var queue = new Queue<Action>();
        using var engine = new XenoEngine
        {
            ControlDispatcher = new UiDispatcherCapability(queue.Enqueue),
            DeferStructuralWorkToControlThread = true
        };
        var state = new LazyListState();
        int built = 0;
        int root = engine.ReplaceTree(() => Compose.LazyColumn(Enumerable.Range(0, 1000).ToArray(),
            _ => { built++; return Compose.Box(100, 20); }, state: state).Size(100, 200));
        using var bitmap = new SkiaSharp.SKBitmap(100, 200);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.Refresh(canvas, 100, 200);
        while (queue.TryDequeue(out var action)) action();
        engine.Refresh(canvas, 100, 200);
        int beforeScroll = built;
        state.Scroll.Offset = -8000;
        engine.Refresh(canvas, 100, 200);
        Equal(beforeScroll, built);
        Equal(true, queue.Count > 0);
        while (queue.TryDequeue(out var action)) action();
        Equal(true, built > beforeScroll);
        engine.Refresh(canvas, 100, 200);
        var node = engine.XenoUICacheMemory.LazyLists.Get(root)!;
        Equal(true, node.Items[0].Index > 100);
    }),
    ("Backspace removes a whole extended grapheme cluster", () =>
    {
        const string family = "\U0001F468‍\U0001F469‍\U0001F467";
        var controller = new TextEditController("a" + family);
        controller.DeleteBackward();
        Equal("a", controller.Value.Text);
        var flags = new TextEditController("b\U0001F1EB\U0001F1F7");
        flags.DeleteBackward();
        Equal("b", flags.Value.Text);
    }),
    ("Reactive interpolation honours format specifiers and alignment", () =>
    {
        using var engine = new XenoEngine();
        var count = new State<int>(7);
        int id = engine.ReplaceTree(() => Compose.Text($"#{count:D3}|{count,4}|"));
        string Read() => engine.XenoUICacheMemory.Strings.Get(
            engine.XenoUICacheMemory.Texts.Get(id).StringId);
        Equal("#007|   7|", Read());
        count.Value = 42;
        Equal("#042|  42|", Read());
    }),
    ("Scrollable follows the container axis unless overridden", () =>
    {
        using var engine = new XenoEngine();
        Compose.Mount(engine);
        var row = new ScrollState();
        var column = new ScrollState();
        var forced = new ScrollState();
        Compose.Row(Compose.Box(500, 20)).Scrollable(row);
        Compose.Column(Compose.Box(20, 500)).Scrollable(column);
        Compose.Row(Compose.Box(20, 500)).Scrollable(forced, isHorizontal: false);
        Equal(true, row.IsHorizontal);
        Equal(false, column.IsHorizontal);
        Equal(false, forced.IsHorizontal);
    }),
    ("Explicit AlignSelf Start overrides a centered parent", () =>
    {
        using var engine = new XenoEngine();
        Compose.Mount(engine);
        var start = Compose.Box(20, 20).AlignSelf(CrossAxisAlignment.Start);
        var root = Compose.Column(start).Size(100, 100).CrossAxis(CrossAxisAlignment.Center);
        engine.LayoutSystem.Measure(root, 100, 100, engine.XenoUICacheMemory);
        engine.LayoutSystem.ArrangeEntity(root, 0, 0, 100, 100, engine.XenoUICacheMemory);
        Equal(0f, engine.XenoUICacheMemory.Transforms.Get(start).X);
    }),
    ("Lazy metrics grow with spare capacity and shrink without stale extents", () =>
    {
        var state = new LazyListState();
        var source = new object();
        state.Configure(10, false, source, false);
        for (int i = 0; i < 10; i++) state.RecordMeasurement(i, 10f, null);
        Equal(100f, state.EstimateContentExtent(0));
        state.Configure(20, false, source, false);
        Equal(200f, state.EstimateContentExtent(0));
        state.Configure(5, false, source, false);
        Equal(50f, state.EstimateContentExtent(0));
        state.Configure(10, false, source, false);
        Equal(100f, state.EstimateContentExtent(0));
    }),
    ("Nested rows reuse both measure constraints instead of remeasuring 2^depth", () =>
    {
        using var engine = new XenoEngine();
        int root = engine.ReplaceTree(() =>
        {
            var nested = Compose.Text("leaf");
            for (int depth = 0; depth < 8; depth++)
                nested = Compose.Row(nested, Compose.Text("x" + depth));
            return Compose.Column(nested).Size(360, 200);
        });
        using var bitmap = new SkiaSharp.SKBitmap(360, 200);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.Refresh(canvas, 360, 200);
        engine.Refresh(canvas, 360, 200);
        var measure = engine.LayoutSystem.TextMeasurer!;
        int calls = 0;
        engine.LayoutSystem.TextMeasurer = (text, size, face) => { calls++; return measure(text, size, face); };
        engine.MarkDirty(root, LayoutDirtyFlags.Measure);
        engine.Refresh(canvas, 360, 200);
        Equal(0, calls);
        engine.LayoutSystem.TextMeasurer = measure;
    }),
    ("Undo history stores diffs and round-trips a large document", () =>
    {
        string original = new string('a', 200_000);
        var controller = new TextEditController(original);
        controller.SetSelection(new TextSelection(100_000, 100_000));
        for (int i = 0; i < 50; i++) controller.ReplaceSelection("x");
        string edited = controller.Value.Text;
        Equal(original.Length + 50, edited.Length);
        Equal(50, controller.UndoCount);
        while (controller.Undo()) { }
        Equal(original, controller.Value.Text);
        Equal(new TextSelection(100_000, 100_000), controller.Value.Selection);
        while (controller.Redo()) { }
        Equal(edited, controller.Value.Text);
        controller.SetValue(new TextEditingValue("short", new TextSelection(5, 5)));
        Equal(true, controller.Undo());
        Equal(edited, controller.Value.Text);
    }),
    ("A batch edit holds no lock while its body runs", () =>
    {
        var controller = new TextEditController("abc");
        using (controller.BeginBatchEdit())
        {
            controller.ReplaceSelection("d");
            var reader = Task.Run(() => controller.Value.Text);
            Equal(true, reader.Wait(2000));
            Equal("abcd", reader.Result);
            var writer = Task.Run(() => controller.ReplaceSelection("e"));
            Equal(true, writer.Wait(2000));
        }
        Equal("abcde", controller.Value.Text);
        Equal(true, controller.Undo());
        Equal("abc", controller.Value.Text);
    }),
    ("XenoComponent.None never converts to entity 0", () =>
    {
        Throws<InvalidOperationException>(() => { int id = XenoUI.Core.Compositor.Widgets.XenoComponent.None; _ = id; });
    }),
    ("A data list mutated without recomposition never builds past its end", () =>
    {
        using var engine = new XenoEngine();
        var items = Enumerable.Range(0, 200).ToList();
        var state = new LazyListState();
        Exception? failure = null;
        engine.CompositionFailed += error => failure = error;
        engine.ReplaceTree(() => Compose.LazyColumn(items, item => Compose.Box(100, 20),
            state: state).Size(100, 200));
        using var bitmap = new SkiaSharp.SKBitmap(100, 200);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.Refresh(canvas, 100, 200);
        items.RemoveRange(10, 190);
        state.Scroll.Offset = -3000;
        for (int i = 0; i < 3; i++) engine.Refresh(canvas, 100, 200);
        Equal(null, failure);
    }),
    ("Explicit presentation keeps an entity created invisible", () =>
    {
        using var engine = new XenoEngine();
        int hidden = engine.CreateEntity(new StyleComponent(), new VisualComponent
            { HasPresentation = true, Opacity = 0, ScaleX = 0, ScaleY = 0 });
        int plain = engine.CreateEntity(new StyleComponent(), new VisualComponent());
        Equal(0f, engine.XenoUICacheMemory.Visuals.Get(hidden).Opacity);
        Equal(0f, engine.XenoUICacheMemory.Visuals.Get(hidden).ScaleX);
        Equal(1f, engine.XenoUICacheMemory.Visuals.Get(plain).Opacity);
    }),
    ("Content bound corrections clamp the offset without cancelling a fling", () =>
    {
        var scroll = new ScrollState();
        scroll.UpdateMetrics(1000, 200);
        scroll.Offset = -800;
        scroll.Velocity = 500; // travelling back towards the start
        scroll.UpdateMetrics(900, 200);
        Equal(-700f, scroll.Offset);
        Equal(500f, scroll.Velocity);
        scroll.Offset = -800;
        scroll.Velocity = -500; // pushing past the end: stopped
        scroll.UpdateMetrics(800, 200);
        Equal(-600f, scroll.Offset);
        Equal(0f, scroll.Velocity);
    }),
    ("Redraw notifications are delivered after the engine lock is released", () =>
    {
        using var engine = new XenoEngine();
        engine.ReplaceTree(() => Compose.Box(10, 10));
        bool lockFree = false;
        engine.RedrawRequested += () =>
            lockFree = Task.Run(engine.TrimRenderCaches).Wait(2000);
        engine.SetViewportBottomInset(120, keyboardVisible: true);
        Equal(true, lockFree);
    }),
    ("Translucent leaves and containers blend through bounded or full layers", () =>
    {
        using var engine = new XenoEngine();
        int leaf = -1, container = -1;
        engine.ReplaceTree(() =>
        {
            var box = Compose.Box(40, 40).Background(0xFFFF0000).Shadow(3, 3, 4, 0x80000000);
            leaf = box;
            var group = Compose.Column(Compose.Box(40, 40).Background(0xFF0000FF));
            container = group;
            return Compose.Row(box, group).Size(120, 60);
        });
        engine.XenoUICacheMemory.Visuals.Get(leaf).Opacity = 0.5f;
        engine.XenoUICacheMemory.Visuals.Get(container).Opacity = 0.5f;
        using var bitmap = new SkiaSharp.SKBitmap(120, 60);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        canvas.Clear(SkiaSharp.SKColors.White);
        engine.Refresh(canvas, 120, 60);
        var red = bitmap.GetPixel(20, 20);
        Equal(true, red.Red > 240 && red.Green is > 100 and < 160);
        var blue = bitmap.GetPixel(60, 20);
        Equal(true, blue.Blue > 240 && blue.Red is > 100 and < 160);
        Equal(1, engine.RenderSystem.CacheCounts.Shadows);
    }),
    ("Navigation from a worker thread is posted to the UI thread", () =>
    {
        var queue = new Queue<Action>();
        using var engine = new XenoEngine
        {
            ControlDispatcher = new UiDispatcherCapability(queue.Enqueue)
        };
        var app = new NavigationTestApp { Engine = engine };
        app.InitialBuild();
        int bodies = app.BodyCalls;
        var worker = new Thread(() =>
        {
            app.Navigate<NavigationDetailsPage>(NavTransitions.None);
            Throws<InvalidOperationException>(() => app.TryGoBack());
        });
        worker.Start();
        worker.Join();
        Equal(bodies, app.BodyCalls);
        Equal(1, queue.Count);
        while (queue.TryDequeue(out var action)) action();
        Equal(true, app.CanGoBack);
        Equal(true, app.TryGoBack());
    }),
    ("Vertical pager sizes pages to the viewport and settles one page per swipe", () =>
    {
        using var engine = new XenoEngine();
        var state = new LazyListState();
        var pages = new List<int>();
        state.PageChanged += pages.Add;
        engine.ReplaceTree(() => Compose.VerticalPager(Enumerable.Range(0, 20).ToArray(),
            (item, index) => Compose.Box(0, 40), state: state).Size(100, 200));
        using var bitmap = new SkiaSharp.SKBitmap(100, 200);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        engine.Refresh(canvas, 100, 200);
        var list = engine.XenoUICacheMemory.LazyLists.Get(FindLazyRoot(engine))!;
        Equal(200f, engine.XenoUICacheMemory.Transforms.Get(list.Items[0].EntityId).Height);
        void Settle()
        {
            for (int i = 0; i < 120 && (engine.NeedsAnimationFrame || i == 0); i++)
            {
                Thread.Sleep(8);
                engine.Refresh(canvas, 100, 200);
            }
        }
        // Fast swipe up: next page, and only one page however strong the fling.
        engine.HandlePointerDown(50, 180);
        engine.HandlePointerMove(50, 150);
        engine.HandlePointerMove(50, 40);
        engine.HandlePointerMove(50, 10);
        engine.HandlePointerUp(50, 10);
        Settle();
        Equal(1, state.CurrentPage);
        Equal(-200f, state.CurrentOffset);
        // Slow, short drag (15% of a page): snaps back to the same page.
        engine.HandlePointerDown(50, 150);
        for (int step = 1; step <= 3; step++)
        {
            engine.HandlePointerMove(50, 150 - step * 10);
            Thread.Sleep(40);
        }
        Thread.Sleep(160);
        engine.HandlePointerUp(50, 120);
        Settle();
        Equal(1, state.CurrentPage);
        Equal(-200f, state.CurrentOffset);
        // Slow drag past a fifth of the page moves on, then comes back the same way.
        engine.HandlePointerDown(50, 150);
        for (int step = 1; step <= 4; step++)
        {
            engine.HandlePointerMove(50, 150 - step * 15);
            Thread.Sleep(40);
        }
        Thread.Sleep(160);
        engine.HandlePointerUp(50, 90);
        Settle();
        Equal(2, state.CurrentPage);
        engine.HandlePointerDown(50, 60);
        for (int step = 1; step <= 4; step++)
        {
            engine.HandlePointerMove(50, 60 + step * 15);
            Thread.Sleep(40);
        }
        Thread.Sleep(160);
        engine.HandlePointerUp(50, 120);
        Settle();
        Equal(1, state.CurrentPage);
        // A quick flick whose events reach a busy UI thread late still flings:
        // velocity follows the platform event times, not the processing time.
        engine.HandlePointerDown(50, 120, 10_000);
        engine.HandlePointerMove(50, 112, 10_008);
        engine.HandlePointerMove(50, 104, 10_016);
        engine.HandlePointerMove(50, 96, 10_024);
        Thread.Sleep(300);
        engine.HandlePointerUp(50, 96, 10_032);
        Settle();
        Equal(2, state.CurrentPage);
        engine.HandlePointerDown(50, 20);
        engine.HandlePointerMove(50, 60);
        engine.HandlePointerMove(50, 160);
        engine.HandlePointerUp(50, 190);
        Settle();
        Equal(1, state.CurrentPage);
        // Swipe down: previous page.
        engine.HandlePointerDown(50, 20);
        engine.HandlePointerMove(50, 60);
        engine.HandlePointerMove(50, 160);
        engine.HandlePointerUp(50, 190);
        Settle();
        Equal(0, state.CurrentPage);
        Equal(0f, state.CurrentOffset);
        // Disabled user scrolling ignores swipes.
        state.UserScrollEnabled = false;
        engine.HandlePointerDown(50, 180);
        engine.HandlePointerMove(50, 100);
        engine.HandlePointerMove(50, 10);
        engine.HandlePointerUp(50, 10);
        Settle();
        Equal(0, state.CurrentPage);
        state.UserScrollEnabled = true;
        // Programmatic jump, applied by the next layout once the window is known.
        state.ScrollToPage(7);
        for (int i = 0; i < 3; i++) engine.Refresh(canvas, 100, 200);
        Equal(7, state.CurrentPage);
        Equal(-1400f, state.CurrentOffset);
        Equal("1,2,1,2,1,0,7", string.Join(",", pages));
    })
};

int failed = 0;
foreach (var (name, run) in tests)
{
    try { run(); Console.WriteLine($"PASS {name}"); }
    catch (Exception ex) { failed++; Console.Error.WriteLine($"FAIL {name}: {ex}"); }
}
Console.WriteLine($"{tests.Length - failed}/{tests.Length} passed");
return failed == 0 ? 0 : 1;

static int FindLazyRoot(XenoEngine engine)
{
    for (int id = 0; id < engine.XenoUICacheMemory.EntityCount; id++)
        if (engine.XenoUICacheMemory.EntityStates.Get(id).IsAlive &&
            engine.XenoUICacheMemory.LazyLists.Get(id) != null) return id;
    return -1;
}

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new InvalidOperationException($"Expected {expected}; got {actual}.");
}

static void Throws<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new InvalidOperationException($"Expected {typeof(T).Name}.");
}

static void TapToolbarItem(XenoEngine engine,
    TextSelectionToolbarGeometry toolbar, int index)
{
    var bounds = toolbar.ItemBounds(index);
    float x = (bounds.Left + bounds.Right) / 2;
    float y = (bounds.Top + bounds.Bottom) / 2;
    engine.HandlePointerDown(x, y);
    engine.HandlePointerUp(x, y);
}

sealed class FakeTextInputCapability : ITextInputCapability
{
    public int OpenCount { get; private set; }
    public FakeTextInputSession? LastSession { get; private set; }

    public ITextInputSession Open(TextEditController controller,
        TextInputConfiguration configuration, Action<NativeInputAction> onAction)
    {
        OpenCount++;
        return LastSession = new FakeTextInputSession(onAction);
    }
}

sealed class FakeTextInputSession(Action<NativeInputAction> onAction) : ITextInputSession
{
    public bool IsDisposed { get; private set; }
    public NativeTextInputGeometry? LastGeometry { get; private set; }
    public void Action(NativeInputAction action) => onAction(action);
    public void UpdateGeometry(NativeTextInputGeometry geometry) => LastGeometry = geometry;
    public void UpdateConfiguration(TextInputConfiguration configuration) { }
    public void ShowKeyboard() { }
    public void HideKeyboard() { }
    public void Dispose() => IsDisposed = true;
}

sealed class MutatingParagraphEngine(TextEditController controller) : ITextParagraphEngine
{
    private bool _mutated;

    public ITextParagraph Layout(string text, float fontSize, float maxWidth,
        uint textColor, bool multiline, bool obscureText)
    {
        var paragraph = new TextParagraph(text, fontSize, maxWidth, textColor,
            multiline, obscureText);
        if (!_mutated)
        {
            _mutated = true;
            const string replacement = "a much longer replacement";
            controller.SetValue(new TextEditingValue(replacement,
                new TextSelection(replacement.Length, replacement.Length)));
        }
        return paragraph;
    }
}

sealed class NavigationTestApp : XenoApp
{
    public int BodyCalls { get; private set; }

    public override XenoUI.Core.Compositor.Widgets.XenoComponent Body()
    {
        BodyCalls++;
        return base.Body();
    }

    public override void OnStart()
    {
        Page<NavigationRootPage>();
        Page<NavigationDetailsPage>();
        Navigate<NavigationRootPage>();
    }
}

sealed class NavigationRootPage : XenoPage
{
    public override XenoUI.Core.Compositor.Widgets.XenoComponent Body() => Compose.Text("Root");
}

sealed class NavigationDetailsPage : XenoPage
{
    public override XenoUI.Core.Compositor.Widgets.XenoComponent Body() => Compose.Text("Details");
}

sealed class LifecycleNavigationApp : XenoApp
{
    public LifecyclePage Root { get; private set; } = null!;
    public LifecycleDetailsPage Details { get; private set; } = null!;

    public override void OnStart()
    {
        Page<LifecyclePage>();
        Page<LifecycleDetailsPage>();
        Navigate<LifecyclePage>();
        Root = (LifecyclePage)ActivePage!;
        Navigate<LifecycleDetailsPage>(new NavigationOptions
        {
            Transition = NavTransitions.None,
            PopTransition = NavTransitions.None
        });
        Details = (LifecycleDetailsPage)ActivePage!;
        GoBack();
    }

    public void OpenDetails() => Navigate<LifecycleDetailsPage>(new NavigationOptions
    {
        Transition = NavTransitions.None,
        PopTransition = NavTransitions.None
    });

    public void OpenAnimatedDetails() => Navigate<LifecycleDetailsPage>(
        NavTransitions.Fade(30_000));

    public void CommitPendingForTest() => Rebuild();
}

abstract class LifecyclePageBase : XenoPage
{
    public int Created, Activated, Deactivated, Destroyed;
    public override void OnCreate() => Created++;
    public override void OnActivated() => Activated++;
    public override void OnDeactivated() => Deactivated++;
    public override void OnDestroy() => Destroyed++;
}

sealed class LifecyclePage : LifecyclePageBase
{
    public override XenoUI.Core.Compositor.Widgets.XenoComponent Body() => Compose.Text("Lifecycle root");
}

sealed class LifecycleDetailsPage : LifecyclePageBase
{
    public override XenoUI.Core.Compositor.Widgets.XenoComponent Body() => Compose.Text("Lifecycle details");
}

sealed class ScaffoldTestApp : XenoApp
{
    private const string Font = "test";
    public static readonly NavTransition ForwardDestination = NavTransitions.SlideHorizontal(30_000);
    public static readonly NavTransition BackwardDestination = NavTransitions.SlideHorizontalBack(30_000);
    public NavigationScaffoldState Navigation { get; }

    public ScaffoldTestApp(NavigationMode mode = NavigationMode.Automatic,
        NavigationRootBackBehavior rootBack = NavigationRootBackBehavior.PlatformDefault, int initialIndex = 0,
        bool modalDrawer = false, int drawerDelay = 0, int drawerCloseDuration = 0,
        DrawerSlideDirection drawerDirection = DrawerSlideDirection.FromLeft, bool drawerGestures = true,
        Func<NavigationPresentationContext, XenoUI.Core.Compositor.Widgets.XenoComponent>? drawer = null)
    {
        Navigation = new(
        NavigationDestination.For<ScaffoldRootPage>("Root", new IconDef("R", Font)),
        NavigationDestination.For<ScaffoldSecondPage>("Second", new IconDef("S", Font)))
        { Transition = NavTransitions.None, Mode = mode, RootBackBehavior = rootBack, EnableModalDrawer = modalDrawer,
            InitialDestinationIndex = initialIndex, Drawer = drawer,
            DrawerNavigationDelay = TimeSpan.FromMilliseconds(drawerDelay),
            DrawerDirection = drawerDirection, DrawerGesturesEnabled = drawerGestures,
            DrawerCloseTransition = DrawerTransitions.Close(duration: drawerCloseDuration),
            DrawerOpenTransition = drawer == null ? DrawerTransitions.Open() : NavTransitions.None };
    }

    public override void OnStart()
    {
        Page<ScaffoldRootPage>();
        Page<ScaffoldSecondPage>();
        Page<ScaffoldDetailsPage>();
        UseNavigationScaffold(Navigation);
    }

    public void OpenDetails() => Navigate<ScaffoldDetailsPage>(NavTransitions.None);
    public EntityHandle SceneRoot(int index) => Navigation.SceneAt(index).Scene.Root;
}

sealed class PersistentChromeTestApp : XenoApp
{
    private const string Font = "test";
    public int BottomBarCalls;
    public readonly int[] SurfaceIds = new int[2];
    public int FabId = -1;
    public int IndicatorId = -1;
    public NavigationScaffoldState Navigation { get; }

    public PersistentChromeTestApp()
    {
        Navigation = new NavigationScaffoldState(
            NavigationDestination.For<ScaffoldRootPage>("Root", new IconDef("R", Font)),
            NavigationDestination.For<ScaffoldSecondPage>("Second", new IconDef("S", Font)))
        {
            Mode = NavigationMode.BottomBar,
            DestinationTransition = NavTransitions.None,
            BottomBarSelectionTransition = NavigationSelectionTransition.Create()
                .SharedIndicator(x => x.MatchSelectedBounds().CornerRadius(12, 18))
                .Surface(x => x.BackgroundColor(0x00000000, 0xFF6D28D9)
                    .Scale(0.9f, 1).CornerRadius(10, 18))
                .Icon(x => x.ForegroundColor(0xFF777777, 0xFFFFFFFF)
                    .Scale(0.85f, 1))
                .Fab(x => x.Opacity(0, 1).Scale(0.8f, 1))
                .Duration(30_000).Build(),
            BottomBar = BuildBottomBar,
            FloatingActionButton = BuildFab
        };
    }

    public override void OnStart()
    {
        Page<ScaffoldRootPage>();
        Page<ScaffoldSecondPage>();
        UseNavigationScaffold(Navigation);
    }

    private XenoUI.Core.Compositor.Widgets.XenoComponent BuildBottomBar(
        NavigationPresentationContext context)
    {
        BottomBarCalls++;
        var items = new XenoUI.Core.Compositor.Widgets.XenoComponent[2];
        for (int i = 0; i < items.Length; i++)
        {
            int index = i;
            bool selected = context.SelectedIndex == index;
            var icon = Compose.Icon(context.Destinations[index].Icon, 16)
                .TextColor(selected ? 0xFFFFFFFF : 0xFF777777);
            var surface = Compose.Box(120, 56, icon)
                .Background(selected ? 0xFF6D28D9 : 0x00000000)
                .CornerRadius(selected ? 18 : 10).CenterContent()
                .Clickable(() => context.Select(index));
            SurfaceIds[index] = surface;
            items[index] = context.RegisterItem(index, surface, icon);
        }
        var indicator = Compose.Box(120, 56).Background(0x336D28D9).CornerRadius(18);
        IndicatorId = indicator;
        context.RegisterSharedIndicator(indicator);
        return Compose.ZStack(indicator,
                Compose.Row(items).Height(72).Gap(8).Padding(8))
            .Height(72);
    }

    private XenoUI.Core.Compositor.Widgets.XenoComponent BuildFab(
        NavigationPresentationContext context)
    {
        var fab = Compose.Box(48, 48).Background(0xFF6D28D9)
            .CornerRadius(18).Clickable(() => context.Select(1));
        FabId = fab;
        return context.RegisterFab(fab, 0);
    }
}

sealed class ScaffoldRootPage : XenoPage
{
    private static readonly int[] Items = Enumerable.Range(0, 100).ToArray();
    public static int BodyCalls;
    public static int Activated;
    public static ScrollState Scroll = new();
    public static LazyListState Lazy = new();
    public static TextEditController Editor = new("retained");

    public static void Reset()
    {
        BodyCalls = 0;
        Activated = 0;
        Scroll = new ScrollState();
        Lazy = new LazyListState();
        Editor = new TextEditController("retained");
    }

    public override void OnActivated() => Activated++;
    public override XenoUI.Core.Compositor.Widgets.XenoComponent Body()
    {
        BodyCalls++;
        return Compose.Column(
            Compose.TextField(Editor, "value").Height(48),
            Compose.Text("Root"),
            Compose.LazyColumn(Items, item => Compose.Text(item.ToString()), state: Lazy)
                .Height(240),
            Compose.Box(10, 1800),
            Compose.Box(10, 1800)).Scrollable(Scroll);
    }
}

sealed class ScaffoldSecondPage : XenoPage
{
    public static int BodyCalls;
    public static int Activated;

    public static void Reset() { BodyCalls = 0; Activated = 0; }
    public override void OnActivated() => Activated++;
    public override XenoUI.Core.Compositor.Widgets.XenoComponent Body()
    {
        BodyCalls++;
        return Compose.Text("Second");
    }
}

sealed class ScaffoldDetailsPage : XenoPage
{
    public override XenoUI.Core.Compositor.Widgets.XenoComponent Body() => Compose.Text("Details");
}
