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
var tests = new (string Name, Action Run)[]
{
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
        scroll.Velocity = -50;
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
    ("Lazy list materializes every item until recycling exists", () =>
    {
        using var engine = new XenoEngine();
        Compose.Mount(engine);
        var scroll = new ScrollState();
        int built = 0;
        Compose.LazyColumn(scroll, 50, 20, _ =>
        {
            built++;
            return Compose.Box(100, 20);
        });
        Equal(50, built);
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
    public void Action(NativeInputAction action) => onAction(action);
    public void UpdateCaretRect(NativeRect caretInWindow) { }
    public void UpdateConfiguration(TextInputConfiguration configuration) { }
    public void ShowKeyboard() { }
    public void HideKeyboard() { }
    public void Dispose() => IsDisposed = true;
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
