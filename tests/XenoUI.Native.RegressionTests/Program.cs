using XenoUI.Native;
using XenoUI.Native.RegressionTests;
using static XenoUI.Native.Compose;
using static XenoUI.Native.Hooks;

// Regression tests of the native runtime core, run as an executable like the other suites:
//   dotnet run --project tests/XenoUI.Native.RegressionTests

var tests = new (string Name, Action Body)[]
{
    ("state change re-runs only dependent effects", StateRunsDependentEffects),
    ("equal value does not notify", EqualValueDoesNotNotify),
    ("untracked reads are not dependencies", UntrackedReadsAreNotDependencies),
    ("batched changes flush once", BatchedChangesFlushOnce),
    ("queued dispatcher coalesces updates per flush", QueuedDispatcherCoalesces),
    ("unchanged computed value does not touch the view", UnchangedValueSkipsNativeSet),
    ("disposed owner stops its effects", DisposedOwnerStopsEffects),
    ("live interpolated text tracks embedded states", ReactiveStringTracksStates),
    ("text bound to a state updates in place", TextBoundToStateUpdatesInPlace),
    ("visible and background modifiers are reactive", ReactiveModifiers),
    ("Show mounts and tears down its branch", ShowMountsAndTearsDown),
    ("ForEach keeps views of kept keys", ForEachKeepsViews),
    ("ForEach removes, inserts and moves by key", ForEachReconciles),
    ("ForEach updates a kept item in place", ForEachUpdatesKeptItem),
    ("ForEach rejects duplicate keys", ForEachRejectsDuplicateKeys),
    ("LazyColumn re-binds recycled rows", LazyColumnRebindsRows),
    ("navigation renders pages and disposes popped ones", NavigationLifecycle),
    ("an effect that loops is reported", RunawayLoopIsReported),
};

int failed = 0;
foreach (var (name, body) in tests)
{
    Reactive.ResetForTests();
    try
    {
        body();
        Console.WriteLine($"PASS {name}");
    }
    catch (Exception ex)
    {
        failed++;
        Console.WriteLine($"FAIL {name}: {ex.Message}");
    }
}

Console.WriteLine(failed == 0 ? $"All {tests.Length} tests passed." : $"{failed} of {tests.Length} tests failed.");
return failed == 0 ? 0 : 1;

// ── Reactivity ──────────────────────────────────────────────────────────

static void StateRunsDependentEffects()
{
    var a = UseState(1);
    var b = UseState(10);
    int runsA = 0, runsB = 0;
    _ = new Effect(() => { _ = a.Value; runsA++; });
    _ = new Effect(() => { _ = b.Value; runsB++; });
    a.Value = 2;
    Equal(2, runsA);
    Equal(1, runsB);
}

static void EqualValueDoesNotNotify()
{
    var s = UseState("x");
    int runs = 0;
    _ = new Effect(() => { _ = s.Value; runs++; });
    s.Value = "x";
    Equal(1, runs);
}

static void UntrackedReadsAreNotDependencies()
{
    var s = UseState(0);
    var effect = new Effect(() => { _ = s.Peek(); _ = Reactive.Untrack(() => s.Value); });
    Equal(0, effect.DependencyCount);
    Equal(0, s.ObserverCount);
}

static void BatchedChangesFlushOnce()
{
    var a = UseState(0);
    var b = UseState(0);
    int runs = 0;
    _ = new Effect(() => { _ = a.Value + b.Value; runs++; });
    Reactive.Batch(() => { a.Value = 1; b.Value = 2; });
    Equal(2, runs);
}

static void QueuedDispatcherCoalesces()
{
    var dispatcher = new QueuedDispatcher();
    Reactive.Dispatcher = dispatcher;
    var s = UseState(0);
    int runs = 0;
    _ = new Effect(() => { _ = s.Value; runs++; });
    for (int i = 1; i <= 50; i++) s.Value = i;
    Equal(1, runs);
    Equal(1, dispatcher.FlushRequests);
    dispatcher.RunPending();
    Equal(2, runs);
}

static void UnchangedValueSkipsNativeSet()
{
    var backend = new FakeBackend();
    var count = UseState(0);
    var view = (FakeView)backend.Mount(Text(() => count.Value % 2 == 0 ? "pair" : "impair"));
    Equal(1, view.TextSets);
    count.Value = 2;
    Equal(1, view.TextSets);
    count.Value = 3;
    Equal(2, view.TextSets);
    Equal("impair", view.Text);
}

static void DisposedOwnerStopsEffects()
{
    var s = UseState(0);
    int runs = 0;
    var owner = new Owner();
    owner.Run(() => _ = new Effect(() => { _ = s.Value; runs++; }));
    owner.Dispose();
    s.Value = 1;
    Equal(1, runs);
    Equal(0, s.ObserverCount);
}

static void RunawayLoopIsReported()
{
    var s = UseState(0);
    var threw = false;
    try
    {
        _ = new Effect(() => s.Value = s.Value + 1);
        s.Value = 100;
    }
    catch (InvalidOperationException)
    {
        threw = true;
    }
    Equal(true, threw);
}

// ── DSL and handlers ────────────────────────────────────────────────────

static void ReactiveStringTracksStates()
{
    var backend = new FakeBackend();
    var count = UseState(3);
    var view = (FakeView)backend.Mount(Text($"Compteur : {count}"));
    Equal("Compteur : 3", view.Text);
    count.Value = 4;
    Equal("Compteur : 4", view.Text);
}

static void TextBoundToStateUpdatesInPlace()
{
    var backend = new FakeBackend();
    var name = UseState("a");
    var column = (FakeView)backend.Mount(Column(Text(name), Text("fixe")));
    int created = backend.Created;
    name.Value = "b";
    Equal("b", column.Children[0].Text);
    Equal(created, backend.Created);
}

static void ReactiveModifiers()
{
    var backend = new FakeBackend();
    var on = UseState(false);
    var view = (FakeView)backend.Mount(
        Text("x").Visible(on).Background(() => on.Value ? 0xFF00FF00u : 0xFFFF0000u));
    Equal(false, view.Visible);
    Equal(0xFFFF0000u, view.Background);
    on.Value = true;
    Equal(true, view.Visible);
    Equal(0xFF00FF00u, view.Background);
}

static void ShowMountsAndTearsDown()
{
    var backend = new FakeBackend();
    var show = UseState(false);
    var inner = UseState("a");
    var owner = new Owner();
    var slot = (FakeView)owner.Run(() => backend.Mount(Show(show, () => Text(inner), () => Text("vide"))));
    Equal("vide", slot.Children[0].Text);

    show.Value = true;
    var shown = slot.Children[0];
    Equal("a", shown.Text);
    Equal(1, inner.ObserverCount);

    show.Value = false;
    Equal("vide", slot.Children[0].Text);
    Equal(0, inner.ObserverCount);

    inner.Value = "b";
    Equal("a", shown.Text);
    owner.Dispose();
}

// ── Keyed lists ─────────────────────────────────────────────────────────

static void ForEachKeepsViews()
{
    var backend = new FakeBackend();
    var items = UseList(1, 2, 3);
    var list = (FakeView)backend.Mount(ForEach(items, i => i, item => Text(() => $"#{item.Value}")));
    var before = list.Children.ToArray();
    int created = backend.Created;

    items.Value = new[] { 1, 2, 3, 4 };

    Equal(created + 1, backend.Created);
    Same(before[0], list.Children[0]);
    Same(before[2], list.Children[2]);
    Equal("#4", list.Children[3].Text);
}

static void ForEachReconciles()
{
    var backend = new FakeBackend();
    var items = UseList("a", "b", "c", "d", "e");
    var list = (FakeView)backend.Mount(ForEach(items, s => s, item => Text(item)));
    var views = list.Children.ToDictionary(v => v.Text!);
    int inserts = backend.Inserts;

    items.Value = new[] { "e", "c", "x", "a" };

    Equal("e,c,x,a", string.Join(",", list.Children.Select(v => v.Text)));
    Same(views["e"], list.Children[0]);
    Same(views["c"], list.Children[1]);
    Same(views["a"], list.Children[3]);
    Equal(2, backend.Removes);
    Equal(inserts + 1, backend.Inserts);
    Equal(true, backend.Moves <= 2);
}

static void ForEachUpdatesKeptItem()
{
    var backend = new FakeBackend();
    var items = UseList(new Item(1, "un"), new Item(2, "deux"));
    var list = (FakeView)backend.Mount(ForEach(items, i => i.Id, item => Text(() => item.Value.Label)));
    var first = list.Children[0];

    items.Value = new[] { new Item(1, "UN"), new Item(2, "deux") };

    Same(first, list.Children[0]);
    Equal("UN", first.Text);
    Equal(0, backend.Moves);
}

static void ForEachRejectsDuplicateKeys()
{
    var backend = new FakeBackend();
    var items = UseList(1, 2);
    backend.Mount(ForEach(items, i => i % 2, item => Text(() => item.Value.ToString())));
    bool threw = false;
    try { items.Value = new[] { 1, 3 }; }
    catch (InvalidOperationException) { threw = true; }
    Equal(true, threw);
}

static void LazyColumnRebindsRows()
{
    var backend = new FakeBackend();
    var items = UseList(Enumerable.Range(0, 1000).Select(i => new Item(i, $"item {i}")));
    var view = (FakeView)new Owner().Run(() =>
        backend.Mount(LazyColumn(items, i => i.Id, item => Text(() => item.Value.Label))));
    var source = view.Source!;
    Equal(1000, source.Count);
    Equal(42L, source.GetItemId(42));

    var row = source.CreateRow(backend, 0);
    var rowView = (FakeView)row.View;
    Equal("item 0", rowView.Text);
    int created = backend.Created;

    row.Bind(999);
    Equal("item 999", rowView.Text);
    Equal(created, backend.Created);

    items.Value = new[] { new Item(7, "seul") };
    Equal(1, view.Reloads);
    Equal(1, source.Count);
    row.Bind(0);
    Equal("seul", rowView.Text);
}

// ── App and navigation ──────────────────────────────────────────────────

static void NavigationLifecycle()
{
    var backend = new FakeBackend();
    var app = new TestApp();
    var host = new FakeHost(app, backend);
    app.AttachHost(host);
    app.OnStart();

    Equal(1, host.Pages.Count);
    Equal(false, app.CanGoBack);

    var detail = new DetailPage();
    bool canGoBack = false;
    app.CanGoBackChanged += value => canGoBack = value;
    app.Navigate(detail);
    Equal(2, host.Pages.Count);
    Equal(true, canGoBack);
    Equal(1, detail.Clicks.ObserverCount);

    Equal(true, app.GoBack());
    Equal(1, app.Stack.Count);
    Equal(false, canGoBack);
    Equal(true, detail.Destroyed);
    Equal(0, detail.Clicks.ObserverCount);
    Equal(false, app.GoBack());
}

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new InvalidOperationException($"Expected '{expected}', got '{actual}'.");
}

static void Same(object expected, object actual)
{
    if (!ReferenceEquals(expected, actual))
        throw new InvalidOperationException($"Expected the same view instance ({expected}), got {actual}.");
}

internal sealed record Item(int Id, string Label);

internal sealed class TestApp : XenoApp
{
    public override void OnStart() => Navigate<HomeTestPage>();
}

internal sealed class HomeTestPage : XenoPage
{
    public override XenoComponent Body() => Column(Text("accueil"));
}

internal sealed class DetailPage : XenoPage
{
    public State<int> Clicks { get; } = UseState(0);
    public bool Destroyed { get; private set; }
    public override XenoComponent Body() => Column(Text($"{Clicks} clics"), Button("+", () => Clicks.Value++));
    public override void OnDestroy() => Destroyed = true;
}
