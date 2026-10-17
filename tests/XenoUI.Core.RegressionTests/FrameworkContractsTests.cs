using SkiaSharp;
using XenoUI.Core.Compositor;
using XenoUI.Core.Compositor.Widgets;
using XenoUI.Core.Components.Enums;
using XenoUI.Core.Pillars;
using XenoUI.Core.Text;

internal static class FrameworkContractsTests
{
    internal static void GraphicsRecoveryRetainsUi()
    {
        using var engine = new XenoEngine();
        var app = new RecoveryApp { Engine = engine };
        app.InitialBuild();
        var root = (RecoveryRoot)app.ActivePage!;
        using var bitmap = new SKBitmap(300, 480);
        using var canvas = new SKCanvas(bitmap);
        engine.Refresh(canvas, 300, 480);
        root.Scroll.Offset = -20;
        app.Navigate<RecoveryDetails>(NavTransitions.None);
        engine.Refresh(canvas, 300, 480);
        var details = (RecoveryDetails)app.ActivePage!;
        int rootId = app.RootEntityId, generation = (int)engine.XenoUICacheMemory.EntityStates.Get(rootId).Generation;
        int entities = engine.XenoUICacheMemory.EntityCount;
        int rootBuilds = root.Builds, detailBuilds = details.Builds;
        int activated = details.Activated;
        for (int i = 0; i < 10; i++)
        {
            app.HandleBackground();
            engine.TrimRenderCaches(); // GPU-generation cold boundary: never replace the tree.
            app.HandleForeground();
            canvas.Clear(SKColors.Transparent);
            engine.Refresh(canvas, 300, 480);
            Check(ReferenceEquals(app.ActivePage, details) && app.RootEntityId == rootId && app.CanGoBack,
                "Recovery replaced the active page or navigation stack");
            Check(engine.XenoUICacheMemory.EntityCount == entities &&
                (int)engine.XenoUICacheMemory.EntityStates.Get(rootId).Generation == generation,
                "Recovery destroyed or recreated ECS entities");
            Check(bitmap.GetPixel(290, 470).Alpha != 0, "Recovered scene did not paint");
        }
        Check(root.Builds == rootBuilds && details.Builds == detailBuilds && details.Activated == activated,
            "Recovery recomposed a page or repeated activation lifecycle");
        app.GoBack(); engine.Refresh(canvas, 300, 480);
        Check(ReferenceEquals(app.ActivePage, root) && root.Editor.Value.Text == "Retained text 👋" && root.Scroll.Offset == -20,
            "Recovery lost editor/scroll state on the retained page");
        app.Detach();
    }

    private sealed class RecoveryApp : XenoApp
    {
        public override void OnStart()
        { Page<RecoveryRoot>(); Page<RecoveryDetails>(); Navigate<RecoveryRoot>(NavTransitions.None); }
    }
    public class RecoveryRoot : XenoPage
    {
        internal int Builds, Activated;
        internal readonly TextEditController Editor = new("Retained text 👋");
        internal readonly ScrollState Scroll = new();
        public override void OnActivated() => Activated++;
        public override XenoComponent Body()
        {
            Builds++;
            return Compose.Column(Compose.TextField(Editor).Height(50),
                Compose.Column(Compose.Box(100, 400)).Height(64).Scrollable(Scroll))
                .Background(0xFF123456);
        }
    }
    public sealed class RecoveryDetails : RecoveryRoot;

    internal static void NativeVideoPlacement()
    {
        using var engine = new XenoEngine();
        using var bitmap = new SKBitmap(320, 480);
        using var canvas = new SKCanvas(bitmap);
        var handle = new XenoUI.Core.NativeTunnel.MediaHandle(1, 9);
        engine.ReplaceTree(() => Compose.Column(Compose.Box(0, 120).NativeVideo(handle)).Padding(10).CrossAxis(CrossAxisAlignment.Stretch));
        engine.Refresh(canvas, 320, 480);
        var p = engine.RenderSystem.NativeVideoPlacement;
        Check(p.IsVisible && p.Handle == handle && p.X == 10 && p.Y == 10 && p.Width == 300 && p.Height == 120,
            "Video placement does not match arranged viewport: " + p);
        var mailbox = new XenoUI.Core.NativeTunnel.NativeVideoPlacementMailbox();
        Check(mailbox.Publish(p) && !mailbox.Publish(p) && mailbox.Read() == p, "Mailbox did not coalesce");
        for (int i = 0; i < 200; i++) engine.Refresh(canvas, 320, 480);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 2000; i++) { engine.Refresh(canvas, 320, 480); mailbox.Publish(engine.RenderSystem.NativeVideoPlacement); }
        Check(GC.GetAllocatedBytesForCurrentThread() - before == 0, "Stable native output placement allocated");
        engine.ReplaceTree(() => Compose.Column(Compose.Box(100, 120).NativeVideo(handle)).CornerRadius(12));
        engine.Refresh(canvas, 320, 480);
        Check(!engine.RenderSystem.NativeVideoPlacement.IsVisible, "Rounded ancestor exposed unsupported overlay");
        var scroll = new ScrollState();
        engine.ReplaceTree(() => Compose.Column(Compose.Box(100, 120).NativeVideo(handle)).Scrollable(scroll));
        engine.Refresh(canvas, 320, 480);
        Check(!engine.RenderSystem.NativeVideoPlacement.IsVisible, "Scrollable overlay was exposed");
        engine.ReplaceTree(() => Compose.Box(100, 100)); engine.Refresh(canvas, 320, 480);
        Check(!engine.RenderSystem.NativeVideoPlacement.IsVisible && mailbox.Publish(default), "Output remained after removal");
        engine.RenderSystem.NativeVideoUnderlay = true;
        engine.ReplaceTree(() => Compose.ZStack(
            Compose.Box(100, 100).Background(0xFF000000).NativeVideo(handle),
            Compose.Box(20, 20).Background(0xFFFF0000))
            .Width(100).Height(100).Background(0xFF0000FF));
        canvas.Clear(SKColors.White);
        engine.Refresh(canvas, 320, 480);
        Check(bitmap.GetPixel(50, 50).Alpha == 0, "Video did not clear ancestor background");
        Check(bitmap.GetPixel(5, 5) == SKColors.Red, "ZStack sibling erased by video hole");
        for (int i = 0; i < 200; i++) engine.Refresh(canvas, 320, 480);
        before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 2000; i++) engine.Refresh(canvas, 320, 480);
        Check(GC.GetAllocatedBytesForCurrentThread() - before == 0, "Underlay allocated per frame");
        engine.ReplaceTree(() => Compose.Column(Compose.Column(Compose.Box(100, 120).NativeVideo(handle), Compose.Box(100, 200))
            .Height(80).Width(100).Scrollable(scroll)));
        engine.Refresh(canvas, 320, 480);
        scroll.Offset = -30;
        engine.Refresh(canvas, 320, 480);
        p = engine.RenderSystem.NativeVideoPlacement;
        Check(p.IsVisible && p.HasClip && p.Y == -30 && p.ClipY == 0 && p.ClipHeight == 80,
            "Scrolling video viewport was not translated/clipped: " + p);
    }

    internal static void NativeLifecycleDispatch()
    {
        var queue = new Queue<Action>();
        using var engine = new XenoEngine
        {
            ControlDispatcher = new XenoUI.Core.NativeTunnel.UiDispatcherCapability(queue.Enqueue)
        };
        var app = new DispatchApp { Engine = engine }; app.InitialBuild();
        int ownerThread = Environment.CurrentManagedThreadId;
        app.OpenDetails(); RenderOnWorker(engine);
        Check(queue.Count == 1 && app.Details.Activated == 0 && app.Root.Deactivated == 0,
            "Renderer executed a public lifecycle");
        queue.Dequeue()();
        Check(app.Details.Activated == 1 && app.Root.Deactivated == 1 && app.Details.LastThread == ownerThread,
            "Lifecycle did not run on the host control thread");
        app.Detach();
    }

    internal static void StaleLifecycleDispatch()
    {
        var queue = new Queue<Action>();
        using var engine = new XenoEngine
        {
            ControlDispatcher = new XenoUI.Core.NativeTunnel.UiDispatcherCapability(queue.Enqueue)
        };
        var app = new DispatchApp { Engine = engine }; app.InitialBuild();
        app.OpenDetails(); RenderOnWorker(engine);
        Check(app.TryGoBack(), "Back failed before queued commit");
        while (queue.TryDequeue(out var action)) action();
        Check(app.Details.Activated == 0 && app.Root.Deactivated == 0,
            "A popped entry received a late activation");
        app.OpenDetails(); RenderOnWorker(engine); app.Detach();
        while (queue.TryDequeue(out var action)) action();
        Check(app.Details.Activated == 0, "Disposed application received a queued activation");
    }

    internal static void InteractiveBackCancelKeepsStackAndState()
    {
        using var engine = new XenoEngine();
        var app = new ScrubApp { Engine = engine }; app.InitialBuild();
        app.OpenDetails();
        using var bitmap = new SKBitmap(300, 480);
        using var canvas = new SKCanvas(bitmap);
        SettleFrames(engine, canvas);
        var root = app.Root; var details = app.Details;
        int detailsActivated = details.Activated, rootDeactivated = root.Deactivated;
        details.Counter = 7;

        Check(app.BeginInteractiveBack() && app.IsInteractiveBackActive, "Scrub did not begin");
        Check(ReferenceEquals(app.ActivePage, root), "Target page is not active during the scrub");
        app.UpdateInteractiveBack(0.4f);
        Thread.Sleep(400); // A scrubbed transition must not follow the clock.
        engine.Refresh(canvas, 300, 480);
        Check(engine.ActiveNavigationTransition != null, "Scrub completed on its own");
        app.UpdateInteractiveBack(0.6f);
        app.EndInteractiveBack(commit: false);
        Check(!app.IsInteractiveBackActive && ReferenceEquals(app.ActivePage, details) && app.CanGoBack,
            "Cancel lost the stack");
        SettleFrames(engine, canvas);
        Check(engine.ActiveNavigationTransition == null, "Cancel never settled");
        Check(details.Counter == 7 && details.Activated == detailsActivated &&
            root.Deactivated == rootDeactivated, "Cancel disturbed page state or lifecycle");
        Check(bitmap.Pixels.Any(p => p.Alpha != 0), "Cancelled scene did not paint");
        Check(app.TryGoBack(), "Back failed after a cancelled scrub");
        SettleFrames(engine, canvas);
        Check(ReferenceEquals(app.ActivePage, root) && !app.CanGoBack, "Pop after cancel failed");
        app.Detach();
    }

    internal static void InteractiveBackCommitPops()
    {
        using var engine = new XenoEngine();
        var app = new ScrubApp { Engine = engine }; app.InitialBuild();
        app.OpenDetails();
        using var bitmap = new SKBitmap(300, 480);
        using var canvas = new SKCanvas(bitmap);
        SettleFrames(engine, canvas);
        int rootActivated = app.Root.Activated;
        Check(app.BeginInteractiveBack(), "Scrub did not begin");
        app.UpdateInteractiveBack(0.7f);
        app.EndInteractiveBack(commit: true);
        Check(!app.CanGoBack, "Commit kept the popped entry");
        SettleFrames(engine, canvas);
        Check(engine.ActiveNavigationTransition == null && app.Root.Activated == rootActivated + 1,
            "Commit did not complete and activate the previous page");
        Check(bitmap.Pixels.Any(p => p.Alpha != 0), "Committed scene did not paint");
        app.Detach();
    }

    internal static void InteractiveBackRefusesWhenNotScrubbable()
    {
        using var engine = new XenoEngine();
        var app = new ScrubApp { Engine = engine }; app.InitialBuild();
        Check(!app.BeginInteractiveBack(), "Scrub began at the root");
        app.OpenDetails(NavTransitions.None);
        Check(!app.BeginInteractiveBack() && !app.IsInteractiveBackActive,
            "Scrub began for an instant pop transition");
        Check(app.TryGoBack(), "Fallback back failed");
        app.Detach();
    }

    internal static void NavigationEndsInteractiveBack()
    {
        using var engine = new XenoEngine();
        var app = new ScrubApp { Engine = engine }; app.InitialBuild();
        app.OpenDetails();
        using var bitmap = new SKBitmap(300, 480);
        using var canvas = new SKCanvas(bitmap);
        SettleFrames(engine, canvas);
        Check(app.BeginInteractiveBack(), "Scrub did not begin");
        app.UpdateInteractiveBack(0.3f);
        app.Navigate<ScrubOther>(NavTransitions.None);
        Check(!app.IsInteractiveBackActive && app.ActivePage is ScrubOther, "Navigate did not end the scrub");
        SettleFrames(engine, canvas);
        Check(engine.ActiveNavigationTransition == null && app.CanGoBack, "Navigation left a stuck transition");
        Check(app.TryGoBack(), "Back failed");
        SettleFrames(engine, canvas);
        Check(app.ActivePage is ScrubDetails, "Stack below the interrupted scrub was lost");
        app.Detach();
    }

    private static void SettleFrames(XenoEngine engine, SKCanvas canvas)
    {
        for (int i = 0; i < 4; i++)
        {
            Thread.Sleep(80);
            canvas.Clear(SKColors.Transparent);
            engine.Refresh(canvas, 300, 480);
        }
    }

    private sealed class ScrubApp : XenoApp
    {
        internal ScrubRoot Root = null!;
        internal ScrubDetails Details = null!;
        public override void OnStart()
        {
            Page<ScrubRoot>(); Page<ScrubDetails>(); Page<ScrubOther>();
            Navigate<ScrubRoot>(NavTransitions.None);
            Root = (ScrubRoot)ActivePage!;
        }
        internal void OpenDetails(NavTransition? pop = null)
        {
            Navigate<ScrubDetails>(new NavigationOptions
            {
                Transition = NavTransitions.None, PopTransition = pop ?? NavTransitions.Fade(200)
            });
            Details = (ScrubDetails)ActivePage!;
        }
    }
    public class ScrubRoot : XenoPage
    {
        internal int Activated, Deactivated, Counter;
        public override void OnActivated() => Activated++;
        public override void OnDeactivated() => Deactivated++;
        public override XenoComponent Body() => Compose.Text("Scrub page");
    }
    public sealed class ScrubDetails : ScrubRoot;
    public sealed class ScrubOther : ScrubRoot;

    private static void RenderOnWorker(XenoEngine engine)
    {
        Exception? failure = null;
        Thread.Sleep(10); // Transition duration is 1ms; exercise the completion frame.
        var thread = new Thread(() =>
        {
            try
            {
                using var bitmap = new SKBitmap(300, 300);
                using var canvas = new SKCanvas(bitmap); engine.Refresh(canvas, 300, 300);
            }
            catch (Exception e) { failure = e; }
        });
        thread.Start(); thread.Join();
        if (failure != null) throw new InvalidOperationException("Worker rendering failed", failure);
    }

    private sealed class DispatchApp : XenoApp
    {
        internal DispatchRoot Root = null!;
        internal DispatchDetails Details = null!;
        public override void OnStart()
        {
            Page<DispatchRoot>(); Page<DispatchDetails>(); Navigate<DispatchRoot>(NavTransitions.None);
            Root = (DispatchRoot)ActivePage!;
        }
        internal void OpenDetails()
        {
            Navigate<DispatchDetails>(new NavigationOptions { Transition = NavTransitions.Fade(1), PopTransition = NavTransitions.None });
            Details = (DispatchDetails)ActivePage!;
        }
    }
    public class DispatchRoot : XenoPage
    {
        internal int Activated, Deactivated, LastThread;
        public override void OnActivated() { Activated++; LastThread = Environment.CurrentManagedThreadId; }
        public override void OnDeactivated() => Deactivated++;
        public override XenoComponent Body() => Compose.Text("Control-thread lifecycle");
    }
    public sealed class DispatchDetails : DispatchRoot;

    private const string LongText = "A long article title and its body must wrap automatically inside a narrow card, keeping every word visible.";
    /// <summary>
    /// Halfway through a scale/fade cross-fade the host background must not show
    /// through the two translucent pages: a red page fading into a blue one over a
    /// white host stays purple, never washed out.
    /// </summary>
    internal static void CrossFadeKeepsTheOutgoingPageAsBackdrop()
    {
        const int width = 120, height = 200;
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        using var engine = new XenoEngine();
        engine.ReplaceTree(() => Compose.Box(width, height).Background(0xFFFF0000));
        engine.TransitionTo(() => Compose.Box(width, height).Background(0xFF0000FF),
            NavTransitions.ScaleFade(600_000), () => { });
        // Sample halfway: back-date the start instead of waiting.
        var field = typeof(XenoEngine).GetField("_navigationTransition",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        object runtime = field.GetValue(engine)!;
        runtime.GetType().GetField("StartedAt")!.SetValue(runtime,
            System.Diagnostics.Stopwatch.GetTimestamp() - 300L * System.Diagnostics.Stopwatch.Frequency);
        field.SetValue(engine, runtime);

        canvas.Clear(SKColors.White);
        engine.Refresh(canvas, width, height);

        var centre = bitmap.GetPixel(width / 2, height / 2);
        Check(centre.Green < 12, $"Host background showed through the cross-fade (green {centre.Green})");
        Check(centre.Red > 30 && centre.Blue > 30, $"Cross-fade did not blend both pages ({centre})");
    }

    private static void Check(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }

    internal static void EditorPressFeedback()
    {
        using var engine = new XenoEngine();
        using var bitmap = new SKBitmap(300, 120);
        using var canvas = new SKCanvas(bitmap);
        engine.ReplaceTree(() => Compose.TextField(new TextEditController(), placeholder: "Name")
            .Size(280, 80).Background(0xFFFFFFFF));
        engine.Refresh(canvas, 300, 120);
        var resting = bitmap.GetPixel(250, 40);
        engine.HandlePointerDown(40, 30);
        engine.Refresh(canvas, 300, 120);
        Check(bitmap.GetPixel(250, 40) == resting, "Editor receives button pressed tint");
        engine.HandlePointerCancel();
        engine.ReplaceTree(() => Compose.Box(280, 80).Background(0xFFFFFFFF).Clickable(() => { }));
        engine.Refresh(canvas, 300, 120);
        engine.HandlePointerDown(40, 30);
        engine.Refresh(canvas, 300, 120);
        Check(bitmap.GetPixel(250, 40).Red < resting.Red, "Button lost its pressed feedback");
    }

    internal static void AndroidViewportOverlap()
    {
        // Full window + IME overlay, already resized content, then safe area.
        Check(XenoUI.Android.Xeno.AndroidViewportInsets.BottomOverlap(24, 776, 500) == 300,
            "Overlay keyboard overlap was lost");
        Check(XenoUI.Android.Xeno.AndroidViewportInsets.BottomOverlap(24, 476, 500) == 0,
            "Already resized viewport subtracts the keyboard twice");
        Check(XenoUI.Android.Xeno.AndroidViewportInsets.BottomOverlap(24, 776, 776) == 24,
            "Safe area overlap was lost");
        Check(XenoUI.Android.Xeno.AndroidViewportInsets.BottomOverlap(24, 476, 800) == 0,
            "Viewport above keyboard receives a negative inset");
    }

    internal static void EmptyEditorLongPress()
    {
        foreach (bool multiline in new[] { false, true })
        {
            using var engine = new XenoEngine();
            var controller = new TextEditController();
            using var bitmap = new SKBitmap(300, 120);
            using var canvas = new SKCanvas(bitmap);
            engine.ReplaceTree(() => (multiline
                ? Compose.TextArea(controller, placeholder: "Write a long message here")
                : Compose.TextField(controller, placeholder: "name@example.com")).Size(280, 80));
            engine.Refresh(canvas, 300, 120);
            engine.HandlePointerDown(40, 30);
            Thread.Sleep(520);
            engine.HandlePointerUp(40, 30);
            Check(controller.Value.Text.Length == 0 && controller.Value.Selection.IsCollapsed,
                "Long press selected the placeholder of an empty editor");
            // A subsequent double tap takes the same word-selection path.
            engine.HandlePointerDown(40, 30); engine.HandlePointerUp(40, 30);
            engine.HandlePointerDown(40, 30); engine.HandlePointerUp(40, 30);
            Check(controller.Value.Selection == new TextSelection(0, 0), "Empty selection changed");
        }
    }

    internal static void SelectionToolbarPaint()
    {
        using var engine = new XenoEngine();
        var controller = new TextEditController("hello world");
        int root = -1;
        using var bitmap = new SKBitmap(300, 200);
        using var canvas = new SKCanvas(bitmap);
        engine.ReplaceTree(() => Capture(Compose.Column(Compose.Box(1, 60),
            Compose.TextField(controller).Size(280, 55), Compose.Spacer()), out root));
        engine.Refresh(canvas, 300, 200);
        engine.HandlePointerDown(20, 85); engine.HandlePointerUp(20, 85);
        controller.SetSelection(new TextSelection(0, 5));
        Check(!engine.IsCaretVisible, "Selection must not paint a collapsed caret");
        engine.Refresh(canvas, 300, 200);
        Check(TextSelectionToolbar.TryGet(engine.XenoUICacheMemory, out var toolbar), "Missing selection toolbar");
        var pixel = bitmap.GetPixel((int)toolbar.Bounds.Left + 10, (int)toolbar.Bounds.Top + 5);
        Check(pixel.Alpha > 200 && pixel.Red < 80 && pixel.Blue < 80,
            "Toolbar was hidden when the caret stopped blinking");
        for (int i = 0; i < 30; i++) engine.Refresh(canvas, 300, 200);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++) engine.Refresh(canvas, 300, 200);
        Check(GC.GetAllocatedBytesForCurrentThread() == before, "Selection toolbar allocated on stable frames");
        canvas.Clear(SKColors.Transparent);
        engine.RenderSystem.RenderScene(canvas, engine.XenoUICacheMemory, root,
            1, 300, 200, SceneVisualState.Identity,
            showTextCaret: false, showTextSelectionToolbar: false);
        Check(bitmap.GetPixel((int)toolbar.Bounds.Left + 10, (int)toolbar.Bounds.Top + 5).Alpha == 0,
            "Non-interactive scene painted a toolbar");
        var all = toolbar.ItemBounds(3);
        Check(engine.TryHitTextSelectionToolbar(all.MidX, all.MidY, out var command) &&
            command == TextEditingCommand.SelectAll, "Painted menu and hit test disagree");
        engine.ExecuteTextEditingCommand(command);
        Check(controller.Value.Selection == new TextSelection(0, controller.Value.Text.Length),
            "Selection menu did not select the whole value");
    }

    internal static void Wrapping()
    {
        using var engine = new XenoEngine();
        int text = -1, following = -1;
        engine.ReplaceTree(() => Compose.Column(
            Capture(Compose.Text(LongText, 18), out text),
            Capture(Compose.Box(20, 10), out following)).CrossAxis(CrossAxisAlignment.Stretch));
        using var bitmap = new SKBitmap(400, 600);
        using var canvas = new SKCanvas(bitmap);
        engine.Refresh(canvas, 120, 600);
        var cache = engine.XenoUICacheMemory;
        var paragraph = cache.DisplayText(text)!;
        Check(paragraph.LineCount > 2, "Text did not wrap");
        Check(cache.Transforms.Get(following).Y >= cache.Transforms.Get(text).Height, "Following child overlaps paragraph");
        for (int i = 0; i < 30; i++) engine.Refresh(canvas, 120, 600);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++) engine.Refresh(canvas, 120, 600);
        Check(GC.GetAllocatedBytesForCurrentThread() == before, "Wrapped text allocated on a stabilized frame");
        Check(ReferenceEquals(paragraph, cache.DisplayText(text)), "Stable paragraph rebuilt");
        cache.Texts.Get(text).TextColor = 0xFFFF0000;
        for (int i = 0; i < 30; i++) engine.Refresh(canvas, 120, 600);
        before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++) engine.Refresh(canvas, 120, 600);
        Check(GC.GetAllocatedBytesForCurrentThread() == before, "Foreground tint allocated on stabilized frames");
        Check(ReferenceEquals(paragraph, cache.DisplayText(text)), "Foreground animation reshaped text");
        engine.Refresh(canvas, 300, 600);
        Check(cache.DisplayText(text)!.LineCount < paragraph.LineCount, "Viewport change did not reflow");
    }

    internal static void RowAndLimits()
    {
        using var engine = new XenoEngine();
        int text = -1, button = -1;
        engine.ReplaceTree(() => Compose.Column(Compose.Row(
            Capture(Compose.Text(LongText, 18).FlexGrow(1), out text),
            Capture(Compose.Box(60, 30), out button)).Gap(8)).CrossAxis(CrossAxisAlignment.Stretch));
        using var bitmap = new SKBitmap(180, 600);
        using var canvas = new SKCanvas(bitmap);
        engine.Refresh(canvas, 180, 600);
        var cache = engine.XenoUICacheMemory;
        Check(cache.Transforms.Get(text).Width <= 112.01f, "Row text did not respect sibling width");
        Check(cache.Transforms.Get(button).X + 60 <= 180.01f, "Row button overflowed");
        Check(cache.DisplayText(text)!.LineCount > 1, "Row child not remeasured at allocated width");
        engine.ReplaceTree(() => Capture(Compose.Text(LongText, 24).MaxLines(1, true).AutoSize(9), out text));
        engine.Refresh(canvas, 80, 50);
        var paragraph = cache.DisplayText(text)!;
        Check(paragraph.LineCount == 1, "MaxLines ignored");
        Check(paragraph.FontSize >= 9 && paragraph.FontSize < 24, "AutoSize did not respect bounds");
        engine.ReplaceTree(() => Capture(Compose.Text("first line\nsecond line", 18), out text));
        engine.Refresh(canvas, 180, 600);
        Check(cache.DisplayText(text)!.LineCount == 2, "Explicit newline ignored");
        engine.ReplaceTree(() => Capture(Compose.Text("Read article →", 18), out text));
        engine.Refresh(canvas, 180, 600);
        Check(cache.DisplayText(text) != null, "Short Unicode text skipped shaping and fallback");
    }

    internal static void ScaffoldInsets()
    {
        using var engine = new XenoEngine();
        var app = new InsetsApp { Engine = engine };
        app.InitialBuild();
        using var bitmap = new SKBitmap(360, 800);
        using var canvas = new SKCanvas(bitmap);
        engine.Refresh(canvas, 360, 800);
        var root = app.RootEntityId;
        Check(Math.Abs(engine.XenoUICacheMemory.Transforms.Get(root).Height - 685) < 0.01f,
            "Custom bottom bar and margins did not reserve 115dp");
        engine.Refresh(canvas, 360, 600);
        Check(Math.Abs(engine.XenoUICacheMemory.Transforms.Get(root).Height - 485) < 0.01f, "Inset lost after resize");
        app.OpenNavigationDrawer();
        engine.Refresh(canvas, 360, 600);
        Check(Math.Abs(engine.XenoUICacheMemory.Transforms.Get(root).Height - 485) < 0.01f, "Drawer opening changed content bounds");
        app.TryGoBack();
        engine.SetViewportBottomInset(250, keyboardVisible: true);
        engine.Refresh(canvas, 360, 600);
        Check(Math.Abs(engine.XenoUICacheMemory.Transforms.Get(root).Height - 350) < 0.01f, "Hidden bar was subtracted twice with the IME");
        engine.SetViewportBottomInset(0, keyboardVisible: false);
        engine.Refresh(canvas, 360, 600);
        Check(Math.Abs(engine.XenoUICacheMemory.Transforms.Get(root).Height - 485) < 0.01f, "Bar inset not restored after IME");
    }

    internal static void FabSpacing()
    {
        foreach (float gap in new[] { 0f, 16f, 32f })
        foreach (float barHeight in new[] { 64f, 104f })
        foreach (var placement in new[] { FloatingActionButtonPlacement.BottomEnd, FloatingActionButtonPlacement.BottomCenter })
        {
            using var engine = new XenoEngine();
            var app = new FabSpacingApp(gap, barHeight, placement) { Engine = engine };
            app.InitialBuild();
            using var bitmap = new SKBitmap(360, 800);
            using var canvas = new SKCanvas(bitmap);
            foreach (int height in new[] { 800, 600 })
            {
                engine.Refresh(canvas, 360, height);
                var bar = engine.XenoUICacheMemory.Transforms.Get(app.BarId);
                var fab = engine.XenoUICacheMemory.Transforms.Get(app.FabId);
                Check(Math.Abs(bar.Y - fab.Y - fab.Height - gap) < 0.01f,
                    "Configured FAB gap did not follow the measured bar height");
            }
            for (int i = 0; i < 30; i++) engine.Refresh(canvas, 360, 600);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++) engine.Refresh(canvas, 360, 600);
            Check(GC.GetAllocatedBytesForCurrentThread() == before, "FAB layout allocated on stable frames");
        }
        foreach (float invalid in new[] { -1f, float.NaN, float.PositiveInfinity })
        {
            using var engine = new XenoEngine();
            var app = new FabSpacingApp(invalid, 76, FloatingActionButtonPlacement.BottomEnd) { Engine = engine };
            bool rejected = false;
            try { app.InitialBuild(); }
            catch (ArgumentOutOfRangeException exception) { rejected = exception.ParamName == "FabBottomBarGap"; }
            Check(rejected, "Invalid FAB gap was accepted");
        }
    }

    internal static void TypedNavigation()
    {
        using var engine = new XenoEngine();
        var app = new ArgumentsApp { Engine = engine };
        app.InitialBuild();
        app.Navigate<PayloadPage, Payload>(new(1), new() { Transition = NavTransitions.None });
        var first = (PayloadPage)app.ActivePage!;
        Check(first.Arguments.Id == 1, "First payload not delivered");
        app.Navigate<PayloadPage, Payload>(new(2), new() { Transition = NavTransitions.None });
        Check(ReferenceEquals(first, app.ActivePage), "Registered page was recreated");
        Check(first.Arguments.Id == 2, "Second entry payload missing");
        Check(app.TryGoBack() && first.Arguments.Id == 1, "Back did not restore old payload");
        Check(first.Activations == 3, "Repeated page entries did not activate independently");
    }

    private static XenoComponent Capture(XenoComponent component, out int id) { id = component.Id; return component; }
    public sealed class EmptyPage : XenoPage { public override XenoComponent Body() => Compose.Column(); }
    public sealed record Payload(int Id);
    public sealed class PayloadPage : XenoPage<Payload>
    {
        public int Activations;
        public override void OnActivated() => Activations++;
        public override XenoComponent Body() => Compose.Text($"Payload {Arguments.Id}");
    }
    private sealed class ArgumentsApp : XenoApp
    {
        public override void OnStart()
        {
            Page<EmptyPage>(); Page<PayloadPage>();
            UseNavigationScaffold(new NavigationScaffoldState(NavigationDestination.For<EmptyPage>("Home", new IconDef("H", "test")))
                { Mode = NavigationMode.BottomBar, DestinationTransition = NavTransitions.None });
        }
    }
    private sealed class FabSpacingApp(float gap, float barHeight, FloatingActionButtonPlacement placement) : XenoApp
    {
        internal int BarId, FabId;
        public override void OnStart()
        {
            Page<EmptyPage>();
            UseNavigationScaffold(new NavigationScaffoldState(NavigationDestination.For<EmptyPage>("Home", new IconDef("H", "test")))
            {
                Mode = NavigationMode.BottomBar,
                FabPlacement = placement, FabBottomBarGap = gap,
                ContentOverlaysNavigationBar = true,
                BottomBar = _ => Capture(Compose.Box(360, barHeight).Margin(Spacing.Only(bottom: 11)), out BarId),
                FloatingActionButton = _ => Capture(Compose.Box(56, 56), out FabId)
            });
        }
    }
    /// <summary>
    /// A modal drawer opened over a bottom bar dims the bar under its scrim. The bar
    /// used to vanish, leaving the host background (a flat grey block) in its place.
    /// </summary>
    internal static void OpenDrawerKeepsTheBottomBarUnderTheScrim()
    {
        using var bitmap = new SKBitmap(360, 800);
        using var canvas = new SKCanvas(bitmap);
        using var engine = new XenoEngine();
        var app = new VisibleBarDrawerApp { Engine = engine };
        app.InitialBuild();
        canvas.Clear(SKColors.Transparent);
        engine.Refresh(canvas, 360, 800);
        var closed = bitmap.GetPixel(300, 770);
        Check(closed.Red > 200 && closed.Green < 30, $"The closed bar is not painted ({closed})");

        app.Navigation.OpenDrawer();
        canvas.Clear(SKColors.Transparent);
        engine.Refresh(canvas, 360, 800);
        var open = bitmap.GetPixel(300, 770);
        Check(open.Red > 60 && open.Green < 10 && open.Alpha > 200,
            $"The bar did not stay under the scrim ({open})");

        app.Navigation.CloseDrawer();
        canvas.Clear(SKColors.Transparent);
        engine.Refresh(canvas, 360, 800);
        var reopened = bitmap.GetPixel(300, 770);
        Check(reopened.Red > 200 && reopened.Green < 30, $"The bar did not return when the drawer closed ({reopened})");
    }

    private sealed class VisibleBarDrawerApp : XenoApp
    {
        public NavigationScaffoldState Navigation { get; private set; } = null!;
        public override void OnStart()
        {
            Page<EmptyPage>();
            Navigation = new NavigationScaffoldState(NavigationDestination.For<EmptyPage>("Home", new IconDef("H", "test")))
            {
                Mode = NavigationMode.BottomBar, EnableModalDrawer = true,
                DestinationTransition = NavTransitions.None, ChromeTransition = NavTransitions.None,
                DrawerOpenTransition = NavTransitions.None, DrawerCloseTransition = NavTransitions.None,
                BottomBar = _ => Compose.Box(360, 64).Background(0xFFFF0000)
            };
            UseNavigationScaffold(Navigation);
        }
    }

    private sealed class InsetsApp : XenoApp
    {
        public override void OnStart()
        {
            Page<EmptyPage>();
            UseNavigationScaffold(new NavigationScaffoldState(NavigationDestination.For<EmptyPage>("Home", new IconDef("H", "test")))
            {
                Mode = NavigationMode.BottomBar, EnableModalDrawer = true,
                DrawerOpenTransition = NavTransitions.None,
                BottomBar = _ => Compose.Box(360, 104).Margin(Spacing.Only(bottom: 11))
            });
        }
    }
}
