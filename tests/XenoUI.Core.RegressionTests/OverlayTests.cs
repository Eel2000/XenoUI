using SkiaSharp;
using XenoUI.Core.Compositor;
using XenoUI.Core.Compositor.Widgets;
using XenoUI.Core.Pillars;

internal static class OverlayTests
{
    private const uint Blue = 0xFF0000FF;

    private static readonly SKBitmap Bitmap = new(360, 800);
    private static readonly SKCanvas Canvas = new(Bitmap);

    private sealed class OverlayApp : XenoApp
    {
        internal int PageTaps, ContentTaps;
        internal Action<XenoApp>? OnAnchorTap;
        internal float AnchorY = 300;
        public override void OnStart()
        {
            Page<HomePage>();
            Navigate<HomePage>();
        }
        internal XenoComponent Home() => Compose.Column(
            Compose.Box(360, 100).Background(0xFFFF0000).Clickable(() => PageTaps++),
            Compose.Box(100, 40).Background(0xFF00FF00).Margin(Spacing.Only(left: 20, top: AnchorY - 100))
                .Clickable(() => OnAnchorTap?.Invoke(this)));
    }

    public sealed class HomePage : XenoPage
    {
        public override XenoComponent Body() => ((OverlayApp)Application).Home();
    }

    private static (XenoEngine Engine, OverlayApp App) Start(float anchorY = 300)
    {
        var engine = new XenoEngine();
        var app = new OverlayApp { Engine = engine, AnchorY = anchorY };
        app.InitialBuild();
        Refresh(engine);
        return (engine, app);
    }

    private static void Refresh(XenoEngine engine) => engine.Refresh(Canvas, 360, 800);

    private static void Tap(XenoEngine engine, float x, float y)
    {
        engine.HandlePointerDown(x, y);
        engine.HandlePointerUp(x, y);
        Refresh(engine);
    }

    /// <summary>Frames until every animation is over.</summary>
    private static void Settle(XenoEngine engine)
    {
        for (int i = 0; i < 400; i++)
        {
            Refresh(engine);
            if (!engine.NeedsAnimationFrame) return;
            Thread.Sleep(5);
        }
        throw new InvalidOperationException("The animation never settled.");
    }

    private static int FindByColor(XenoEngine engine, uint color)
    {
        var cache = engine.XenoUICacheMemory;
        for (int i = cache.EntityCount - 1; i >= 0; i--)
            if (cache.EntityStates.Get(i).IsAlive && cache.Visuals.Get(i).Color == color) return i;
        throw new InvalidOperationException($"No entity of color {color:X8}.");
    }

    private static XenoComponent Content(OverlayApp app, bool clickable = true)
    {
        var box = Compose.Box(200, 100).Background(Blue);
        return clickable ? box.Clickable(() => app.ContentTaps++) : box;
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

    /// <summary>A modal overlay owns the input; its scrim dismisses; its panel swallows taps.</summary>
    internal static void ModalBlocksThePageAndScrimDismisses()
    {
        var (engine, app) = Start();
        using var _ = engine;
        Tap(engine, 50, 50);
        True(app.PageTaps == 1, "The page did not take its tap");

        bool closed = false;
        var handle = app.Overlays.Show(() => Content(app), new OverlayOptions
            { Animation = OverlayAnimation.Fade(40), Closed = () => closed = true });
        Settle(engine);
        True(app.CanGoBack, "A modal overlay must take over the back action");

        Tap(engine, 180, 400);
        True(app.ContentTaps == 1, "The overlay content did not receive its tap");
        True(handle.IsOpen, "Tapping the panel closed the overlay");

        Tap(engine, 50, 50);   // the scrim: nothing under it may react
        True(app.PageTaps == 1, "The page reacted through a modal overlay");
        True(!handle.IsOpen, "Tapping the scrim did not dismiss the overlay");
        Settle(engine);
        True(closed, "Closed was not raised");
        True(!engine.HasOverlays, "The scene outlived its exit animation");
        True(!app.CanGoBack, "Back stayed claimed after the overlay closed");

        Tap(engine, 50, 50);
        True(app.PageTaps == 2, "The page stayed blocked after the overlay closed");
    }

    /// <summary>Non-modal overlays leave the page live; AutoDismiss closes them by itself.</summary>
    internal static void NonModalAutoDismissLetsTouchesThrough()
    {
        var (engine, app) = Start();
        using var _ = engine;
        bool closed = false;
        var handle = app.Overlays.Show(() => Content(app), new OverlayOptions
        {
            Modal = false,
            Placement = OverlayPlacement.Bottom,
            Animation = OverlayAnimation.SlideUp(40),
            AutoDismiss = TimeSpan.FromMilliseconds(120),
            Closed = () => closed = true
        });
        Settle(engine);
        int content = FindByColor(engine, Blue);
        Near(800, engine.XenoUICacheMemory.Transforms.Get(content).Y + 100, "Bottom placement");
        True(!app.CanGoBack, "A snackbar-like overlay must not hijack back");

        Tap(engine, 50, 50);
        True(app.PageTaps == 1, "A non-modal overlay blocked the page");
        Tap(engine, 180, 750);
        True(app.ContentTaps == 1, "The overlay itself was not tappable");

        Thread.Sleep(200);          // the auto-dismiss timer fires
        Settle(engine);
        True(!handle.IsOpen && closed && !engine.HasOverlays, "AutoDismiss did not close the overlay");
    }

    /// <summary>Back closes the top overlay; a non-dismissible modal swallows back.</summary>
    internal static void BackDismissesTopOverlay()
    {
        var (engine, app) = Start();
        using var _ = engine;
        var first = app.Overlays.Show(() => Content(app), new OverlayOptions
            { Animation = OverlayAnimation.None });
        var locked = app.Overlays.Show(() => Content(app), new OverlayOptions
            { Animation = OverlayAnimation.None, DismissOnBack = false });
        Settle(engine);

        True(app.TryGoBack(), "Back was not consumed by the non-dismissible modal");
        True(locked.IsOpen && first.IsOpen, "Back closed a non-dismissible overlay");
        locked.Dismiss();
        Settle(engine);
        True(!locked.IsOpen && first.IsOpen, "Dismiss did not target the right overlay");

        True(app.TryGoBack(), "Back did not close the remaining overlay");
        True(!first.IsOpen, "The overlay stayed open on back");
        Settle(engine);
        True(!engine.HasOverlays, "Overlays outlived their exit");
    }

    /// <summary>The slide starts outside the screen, ends in place, and the scrim fades with it.</summary>
    internal static void SlideAnimationRunsFromTheEdge()
    {
        var (engine, app) = Start();
        using var _ = engine;
        app.Overlays.Show(() => Content(app), new OverlayOptions
        {
            Placement = OverlayPlacement.Bottom,
            Animation = OverlayAnimation.SlideUp(120)
        });
        Refresh(engine);
        var cache = engine.XenoUICacheMemory;
        int content = FindByColor(engine, Blue);
        int panel = cache.EntityStates.Get(content).ParentId;
        True(cache.Visuals.Get(panel).TranslationY > 50, "The panel did not start below its place");
        int scrim = FindByColor(engine, 0x66000000);
        True(cache.Visuals.Get(scrim).Opacity < 1, "The scrim did not start transparent");

        Settle(engine);
        Near(0, cache.Visuals.Get(panel).TranslationY, "Final translation");
        Near(1, cache.Visuals.Get(scrim).Opacity, "Final scrim opacity");
        Near(700, cache.Transforms.Get(content).Y, "Final position");

        // A custom transition drives the same panel.
        app.Overlays.DismissAll();
        Settle(engine);
        app.Overlays.Show(() => Content(app), new OverlayOptions
        {
            Animation = OverlayAnimation.Custom(NavTransition.Create()
                .Enter(x => x.Opacity(0, 1).Scale(0.5f, 1))
                .Exit(x => x.Opacity(1, 0))
                .Duration(80).Build())
        });
        Refresh(engine);
        content = FindByColor(engine, Blue);
        panel = cache.EntityStates.Get(content).ParentId;
        True(cache.Visuals.Get(panel).ScaleX < 1, "A custom transition did not scale the panel");
        Settle(engine);
        Near(1, cache.Visuals.Get(panel).ScaleX, "Final custom scale");
    }

    /// <summary>A popup opens next to the tapped element, flips above at the bottom, stays on screen.</summary>
    internal static void AnchoredPopupFollowsTheTappedElement()
    {
        var (engine, app) = Start(anchorY: 300);
        using var _ = engine;
        app.OnAnchorTap = a => a.Overlays.Show(() => Compose.Box(150, 80).Background(Blue),
            new OverlayOptions
            {
                Placement = OverlayPlacement.Anchored, ScrimColor = 0,
                Animation = OverlayAnimation.None
            });
        Tap(engine, 60, 320);   // the green box: x 20..120, y 300..340
        Settle(engine);
        int content = FindByColor(engine, Blue);
        Near(20, engine.XenoUICacheMemory.Transforms.Get(content).X, "Popup x follows the anchor");
        Near(344, engine.XenoUICacheMemory.Transforms.Get(content).Y, "Popup sits below the anchor");

        Tap(engine, 330, 700);                     // outside: dismiss without reaching the page
        Settle(engine);
        True(!engine.HasOverlays, "Tapping outside did not close the popup");

        var (engine2, app2) = Start(anchorY: 740);
        using var __ = engine2;
        app2.OnAnchorTap = a => a.Overlays.Show(() => Compose.Box(150, 80).Background(Blue),
            new OverlayOptions
            {
                Placement = OverlayPlacement.Anchored, ScrimColor = 0,
                Animation = OverlayAnimation.None
            });
        Tap(engine2, 60, 760);
        Settle(engine2);
        content = FindByColor(engine2, Blue);
        Near(656, engine2.XenoUICacheMemory.Transforms.Get(content).Y, "Popup flips above the anchor");
    }

    /// <summary>The same group replaces; a stable overlay allocates nothing per frame.</summary>
    internal static void GroupReplacesAndFramesStayFree()
    {
        var (engine, app) = Start();
        using var _ = engine;
        var first = app.Overlays.Show(() => Content(app), new OverlayOptions
            { Modal = false, Group = "toast", Animation = OverlayAnimation.None });
        var second = app.Overlays.Show(() => Content(app), new OverlayOptions
            { Modal = false, Group = "toast", Animation = OverlayAnimation.None });
        Settle(engine);
        True(!first.IsOpen && second.IsOpen, "A new overlay did not replace its group");

        for (int i = 0; i < 30; i++) Refresh(engine);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++) Refresh(engine);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        True(allocated == 0, $"A shown overlay allocated {allocated} bytes on stable frames");
    }

    private static void Drag(XenoEngine engine, float x, float y, params (float X, float Y)[] path)
    {
        engine.HandlePointerDown(x, y);
        foreach (var (px, py) in path) engine.HandlePointerMove(px, py);
        Refresh(engine);
    }

    /// <summary>A sheet follows the finger, springs back when released early and leaves when pulled far.</summary>
    internal static void SwipeDismissesOrSpringsBack()
    {
        var (engine, app) = Start();
        using var _ = engine;
        bool closed = false;
        var handle = app.Overlays.Show(() => Content(app), new OverlayOptions
        {
            Placement = OverlayPlacement.Bottom,
            Animation = OverlayAnimation.None,
            SwipeToDismiss = OverlaySwipe.Down,
            Closed = () => closed = true
        });
        Settle(engine);
        var cache = engine.XenoUICacheMemory;
        int content = FindByColor(engine, Blue);
        int panel = cache.EntityStates.Get(content).ParentId;
        int scrim = FindByColor(engine, 0x66000000);

        // A tap without movement still reaches the content.
        Tap(engine, 180, 750);
        True(app.ContentTaps == 1 && handle.IsOpen, "A swipe-enabled panel lost its taps");

        // A short drag follows the finger, dims less, and springs back on release.
        Drag(engine, 180, 750, (180, 760), (180, 775));
        Near(25, cache.Visuals.Get(panel).TranslationY, "The panel does not follow the finger");
        True(cache.Visuals.Get(scrim).Opacity < 1, "The scrim did not fade with the drag");
        Thread.Sleep(150);                       // a stale velocity is not a fling
        engine.HandlePointerUp(180, 775);
        True(app.ContentTaps == 1, "Releasing a drag counted as a tap");
        Settle(engine);
        Near(0, cache.Visuals.Get(panel).TranslationY, "The panel did not spring back");
        Near(1, cache.Visuals.Get(scrim).Opacity, "The scrim did not return");
        True(handle.IsOpen, "A short drag dismissed the overlay");

        // Past a third of its height it leaves.
        Drag(engine, 180, 750, (180, 760), (180, 800));
        Thread.Sleep(150);
        engine.HandlePointerUp(180, 800);
        True(!handle.IsOpen, "A long drag did not dismiss the overlay");
        Settle(engine);
        True(closed && !engine.HasOverlays, "The dismissed overlay was not removed");
    }

    /// <summary>A non-modal overlay swipes away sideways without touching the page; upward drags are ignored.</summary>
    internal static void HorizontalSwipeAndIgnoredDirections()
    {
        var (engine, app) = Start();
        using var _ = engine;
        var handle = app.Overlays.Show(() => Content(app), new OverlayOptions
        {
            Modal = false,
            Placement = OverlayPlacement.Bottom,
            Animation = OverlayAnimation.None,
            SwipeToDismiss = OverlaySwipe.Horizontal
        });
        Settle(engine);
        Drag(engine, 180, 750, (180, 700));      // vertical: not this overlay's gesture
        engine.HandlePointerUp(180, 700);
        True(handle.IsOpen, "A vertical drag moved a horizontal-only overlay");

        Drag(engine, 150, 750, (170, 750), (300, 750));
        engine.HandlePointerUp(300, 750);
        True(!handle.IsOpen, "A sideways swipe did not dismiss the overlay");
        True(app.PageTaps == 0, "The swipe reached the page");
        Settle(engine);
        True(!engine.HasOverlays, "Swiped overlay survived");
    }

    /// <summary>An anchored popup follows its anchor when the anchor moves.</summary>
    internal static void AnchoredPopupFollowsItsAnchor()
    {
        var (engine, app) = Start(anchorY: 300);
        using var _ = engine;
        app.OnAnchorTap = a => a.Overlays.Show(() => Compose.Box(150, 80).Background(Blue),
            new OverlayOptions
            {
                Placement = OverlayPlacement.Anchored, ScrimColor = 0,
                Animation = OverlayAnimation.None
            });
        Tap(engine, 60, 320);
        Settle(engine);
        int content = FindByColor(engine, Blue);
        var cache = engine.XenoUICacheMemory;
        Near(20, cache.Transforms.Get(content).X, "Initial popup x");

        int anchor = FindByColor(engine, 0xFF00FF00);
        engine.GetStyle(anchor).MarginLeft = 120;
        engine.MarkDirty(anchor, XenoUI.Core.Components.Enums.LayoutDirtyFlags.Measure |
            XenoUI.Core.Components.Enums.LayoutDirtyFlags.Arrange);
        Refresh(engine);
        Refresh(engine);
        Near(120, cache.Transforms.Get(content).X, "The popup did not follow its moved anchor");
    }
}
