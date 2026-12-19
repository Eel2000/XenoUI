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
    // ADR-011 §2.5: effect failures
    ("a throwing effect does not block the others", ThrowingEffectDoesNotBlockOthers),
    ("a failed effect retries on the next change", FailedEffectRetries),
    ("effect failures go to the unhandled-exception handler", FailuresGoToHandler),
    ("a runaway loop leaves effects re-runnable", RunawayLoopRecovers),
    ("an effect keeps one subscription per state across runs", EffectSubscriptionsAreStable),
    // ADR-011 §2.2: off-thread writes
    ("off-thread writes are applied on the UI thread in order", OffThreadWritesArePosted),
    ("concurrent off-thread updates are not lost", ConcurrentUpdatesAreNotLost),
    ("equality is checked when an off-thread write is applied", EqualityCheckedAtApply),
    ("SetAsync completes once the value is applied", SetAsyncCompletesAfterApply),
    ("an off-thread batch runs on the UI thread", OffThreadBatchIsPosted),
    // ADR-011 §2.6: rows bound during a flush
    ("a row bound during a flush is up to date", RowBoundDuringFlushIsUpToDate),
    // Lists
    ("lazy list ids are unique for colliding string keys", LazyIdsAreUniqueForStrings),
    ("a duplicate key leaves the list untouched", DuplicateKeyLeavesListUntouched),
    // Plan 0.10: Show + Visible
    ("Visible on a Show folds into its condition", VisibleOnShowFoldsIntoCondition),
    // Plan 0.6: ownership
    ("no live effect after a page is popped", NoLiveEffectAfterPagePop),
    ("no live effect after Show hides its branch", NoLiveEffectAfterShowHides),
    ("no live effect after ForEach removes items", NoLiveEffectAfterForEachRemove),
    ("no live effect after lazy rows are disposed", NoLiveEffectAfterRowDispose),
    // Plan 0.9: Native<T>
    ("a native view gets its context, modifiers and update effect", NativeViewIsBoundAndOwned),
    // ADR-009 C0: concrete node types
    ("styles written for one control chain off the DSL", TypedStylesChain),
    // ADR-009 C1: bindable visual modifiers
    ("visual modifiers accept computations", VisualModifiersAreReactive),
    ("constant visual modifiers allocate no effect", ConstantModifiersAllocateNoEffect),
    ("a zero constant padding is not applied", ZeroPaddingIsSkipped),
    // ADR-009 C3: theme tokens
    ("theme tokens follow the color mode and re-run only their readers", ThemeTokensAreReactive),
    ("the system scheme drives System mode only", SystemSchemeDrivesSystemMode),
    ("an app theme is installed when the host attaches", AppThemeIsInstalled),
    ("without CreateTheme the platform theme is kept", NoCreateThemeKeepsPlatformTheme),
    ("a theme override changes the tokens of both schemes", ThemeWithOverridesWorks),
    ("modifiers can read theme tokens", ModifiersReadThemeTokens),
    // ADR-009 C4 / C5
    ("untouched controls keep platform defaults without an app theme", NoThemeNoDefaults),
    ("untouched controls follow the app theme live", ControlsFollowAppTheme),
    ("explicit modifiers beat theme defaults", ExplicitModifiersWin),
    ("text styles come from the typography", TextStylesUseTypography),
    ("button variants follow the theme", ButtonVariantsFollowTheme),
    ("a disabled themed button takes the disabled look live", DisabledButtonLook),
    ("margin is separate from padding, constant or live, zero skipped", MarginModifier),
    ("a page can hide the native navigation bar", NavigationBarFlag),
    ("the page background follows the theme", PageBackgroundFollowsTheme),
    // ADR-010 N1 / N2 / N3 (core)
    ("animation specs and transitions compose", AnimTypes),
    ("a leaving row stops reacting at once and leaves after its exit", RowLeavesAfterExit),
    ("a key re-added while leaving gets a new entry", ReAddedKeyGetsNewEntry),
    ("indices skip leaving rows", IndicesSkipLeaving),
    ("without a transition rows are removed at once", NoTransitionRemovesAtOnce),
    ("a Show branch leaves after its exit and is not touched by effects", ShowBranchLeaves),
    ("enter transitions play for later insertions only", EnterTransitionsSkipFirstBuild),
    ("every gallery page mounts, survives every button and light / dark, and leaks no effect", GallerySmoke.Run),
    ("the notes store keeps rows in SQLite and uses parameters", GallerySmoke.NoteStoreWorks),
    ("the posts API sends and parses JSON over HttpClient", GallerySmoke.PostsApiParsesAndSends),
    ("animatable modifiers write directly first, then with their spec", AnimatedModifiers),
};

int failed = 0;
foreach (var (name, body) in tests)
{
    Reactive.ResetForTests();
    Theme.ResetForTests();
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
    long id42 = source.GetItemId(42);
    Equal(id42, source.GetItemId(42));
    True(source.GetItemId(43) != id42, "different keys share an id");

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

// ── ADR-011: effect failures ─────────────────────────────────────────────

static void ThrowingEffectDoesNotBlockOthers()
{
    var dispatcher = new QueuedDispatcher();
    Reactive.Dispatcher = dispatcher;
    var s = UseState(0);
    int before = 0, after = 0;
    _ = new Effect(() => { _ = s.Value; before++; });
    _ = new Effect(() => { if (s.Value == 1) throw new InvalidOperationException("boom"); });
    _ = new Effect(() => { _ = s.Value; after++; });

    s.Value = 1;
    Throws<InvalidOperationException>(dispatcher.RunPending);
    Equal(2, before);
    Equal(2, after);

    // Nothing is stuck dirty: the next change runs everyone again.
    s.Value = 2;
    dispatcher.RunPending();
    Equal(3, before);
    Equal(3, after);
}

static void FailedEffectRetries()
{
    Reactive.UnhandledException = _ => { };
    var a = UseState(0);
    var b = UseState(0);
    int runs = 0, seen = -1;
    _ = new Effect(() =>
    {
        runs++;
        if (a.Value == 1) throw new InvalidOperationException("fails before reading b");
        seen = b.Value;
    });
    Equal(2, a.ObserverCount + b.ObserverCount);

    a.Value = 1;               // fails before reading b: b is still observed
    Equal(2, runs);
    Equal(1, b.ObserverCount);
    b.Value = 5;               // retried through the kept dependency
    Equal(3, runs);
    a.Value = 0;
    Equal(5, seen);
}

static void FailuresGoToHandler()
{
    var errors = new List<Exception>();
    Reactive.UnhandledException = errors.Add;
    var s = UseState(0);
    _ = new Effect(() => { if (s.Value > 0) throw new FormatException("one"); });
    _ = new Effect(() => { if (s.Value > 0) throw new FormatException("two"); });
    s.Value = 1;
    Equal(2, errors.Count);
}

static void RunawayLoopRecovers()
{
    var s = UseState(0);
    var stop = UseState(false);
    var other = UseState(0);
    int otherRuns = 0, loopRuns = 0;
    _ = new Effect(() => { _ = other.Value; otherRuns++; });

    Throws<InvalidOperationException>(() =>
        _ = new Effect(() => { loopRuns++; if (!stop.Value) s.Value = s.Value + 1; }));

    // The dropped queue left nothing dirty: both effects react to later changes.
    int before = loopRuns;
    stop.Value = true;
    Equal(before + 1, loopRuns);
    other.Value = 1;
    Equal(2, otherRuns);
}

static void EffectSubscriptionsAreStable()
{
    var s = UseState(0);
    _ = new Effect(() => { _ = s.Value; _ = s.Value; });
    for (int i = 1; i <= 5; i++) s.Value = i;
    Equal(1, s.ObserverCount);
}

// ── ADR-011: off-thread writes ───────────────────────────────────────────

static void OffThreadWritesArePosted()
{
    var ui = new ThreadedDispatcher();
    Reactive.Dispatcher = ui;
    var s = UseState(0);
    var seen = new List<int>();
    _ = new Effect(() => seen.Add(s.Value));

    OnWorker(() => { s.Value = 1; s.Value = 2; s.Value = 3; });
    Equal(0, s.Peek());        // not applied before the UI thread runs
    ui.RunPending();
    Equal(3, s.Peek());
    Equal("0,3", string.Join(",", seen));
}

static void ConcurrentUpdatesAreNotLost()
{
    var ui = new ThreadedDispatcher();
    Reactive.Dispatcher = ui;
    var s = UseState(0);
    var workers = Enumerable.Range(0, 8)
        .Select(_ => new Thread(() => { for (int i = 0; i < 10_000; i++) s.Update(x => x + 1); }))
        .ToArray();
    foreach (var w in workers) w.Start();
    foreach (var w in workers) w.Join();
    ui.RunPending();
    Equal(80_000, s.Peek());
}

static void EqualityCheckedAtApply()
{
    var ui = new ThreadedDispatcher();
    Reactive.Dispatcher = ui;
    var s = UseState("A");
    OnWorker(() => { s.Value = "B"; s.Value = "A"; });
    ui.RunPending();
    Equal("A", s.Peek());
}

static void SetAsyncCompletesAfterApply()
{
    var ui = new ThreadedDispatcher();
    Reactive.Dispatcher = ui;
    var s = UseState(0);
    Task? task = null;
    OnWorker(() => task = s.SetAsync(7));
    True(!task!.IsCompleted, "completed before the UI thread applied it");
    ui.RunPending();
    True(task.Wait(TimeSpan.FromSeconds(5)), "never completed");
    Equal(7, s.Peek());
}

static void OffThreadBatchIsPosted()
{
    var ui = new ThreadedDispatcher();
    Reactive.Dispatcher = ui;
    var a = UseState(0);
    var b = UseState(0);
    int runs = 0;
    _ = new Effect(() => { _ = a.Value + b.Value; runs++; });
    OnWorker(() => Reactive.Batch(() => { a.Value = 1; b.Value = 2; }));
    ui.RunPending();
    Equal(2, runs);
    Equal(3, a.Peek() + b.Peek());
}

// ── ADR-011: rows bound during a flush ───────────────────────────────────

static void RowBoundDuringFlushIsUpToDate()
{
    var dispatcher = new QueuedDispatcher();
    Reactive.Dispatcher = dispatcher;
    var backend = new FakeBackend();
    var items = UseList(Enumerable.Range(0, 10).Select(i => new Item(i, $"item {i}")));
    var view = (FakeView)new Owner().Run(() =>
        backend.Mount(LazyColumn(items, i => i.Id, item => Text(() => item.Value.Label))));
    var source = view.Source!;
    var row = source.CreateRow(backend, 0);
    var rowView = (FakeView)row.View;

    // A platform that lays out synchronously asks for the row inside a flush (iOS LayoutIfNeeded).
    var trigger = UseState(0);
    string? textAtBind = null;
    _ = new Effect(() =>
    {
        if (trigger.Value == 0) return;
        row.Bind(7);
        textAtBind = rowView.Text;
    });
    trigger.Value = 1;
    dispatcher.RunPending();
    Equal("item 7", textAtBind);
}

// ── Lists ────────────────────────────────────────────────────────────────

static void LazyIdsAreUniqueForStrings()
{
    // "Aa" and "BB" have the same string hash code in .NET's non-randomized hashing;
    // ids must not depend on hash codes at all.
    var backend = new FakeBackend();
    var keys = new[] { "Aa", "BB", "AaAa", "BBBB", "AaBB", "BBAa" };
    var items = UseList(keys);
    var view = (FakeView)new Owner().Run(() =>
        backend.Mount(LazyColumn(items, k => k, k => Text(() => k.Value))));
    var source = view.Source!;
    var ids = Enumerable.Range(0, keys.Length).Select(source.GetItemId).ToHashSet();
    Equal(keys.Length, ids.Count);

    long kept = source.GetItemId(1);
    items.Value = new[] { "BB", "new" };
    Equal(kept, source.GetItemId(0));
    True(source.GetItemId(1) != kept, "new key reused an id");
}

static void DuplicateKeyLeavesListUntouched()
{
    var backend = new FakeBackend();
    var items = UseList(new Item(1, "a"), new Item(2, "b"));
    var column = (FakeView)new Owner().Run(() =>
        backend.Mount(ForEach(items, i => i.Id, item => Text(() => item.Value.Label))));
    var before = string.Join(",", column.Children.Select(c => c.Text));

    Throws<InvalidOperationException>(() =>
        items.Value = new[] { new Item(1, "changed"), new Item(3, "c"), new Item(1, "dup") });
    Equal(before, string.Join(",", column.Children.Select(c => c.Text)));
    Equal(0, backend.Inserts - 2);

    items.Value = new[] { new Item(2, "b"), new Item(3, "c") };
    Equal("b,c", string.Join(",", column.Children.Select(c => c.Text)));
}

// ── Plan 0.10: Show + Visible ────────────────────────────────────────────

static void VisibleOnShowFoldsIntoCondition()
{
    var backend = new FakeBackend();
    var when = UseState(true);
    var visible = UseState(false);
    var slot = (FakeView)new Owner().Run(() =>
        backend.Mount(Show(when, () => Text("content")).Visible(visible).Background(0xFF00FF00)));

    // The slot does not carry the visibility modifier; other modifiers still apply.
    Equal(0xFF00FF00u, slot.Background);
    True(slot.Visible, "slot visibility driven by the modifier");
    Equal(0, slot.Children.Count);

    visible.Value = true;
    Equal(1, slot.Children.Count);
    when.Value = false;
    Equal(0, slot.Children.Count);
    when.Value = true;
    visible.Value = false;
    Equal(0, slot.Children.Count);
}

// ── Plan 0.6: ownership ──────────────────────────────────────────────────

static void NoLiveEffectAfterPagePop()
{
    var backend = new FakeBackend();
    var app = new TestApp();
    var host = new FakeHost(app, backend);
    app.AttachHost(host);
    app.Navigate(new HomeTestPage());
    int baseline = Reactive.LiveEffectCount;

    app.Navigate(new HeavyPage());
    True(Reactive.LiveEffectCount > baseline, "the page created no effects");
    app.GoBack();
    Equal(baseline, Reactive.LiveEffectCount);
}

static void NoLiveEffectAfterShowHides()
{
    var backend = new FakeBackend();
    var when = UseState(true);
    var count = UseState(0);
    new Owner().Run(() => backend.Mount(
        Show(when, () => Column(Text(() => $"{count.Value}"), Text(() => $"{count.Value * 2}")))));
    int shown = Reactive.LiveEffectCount;
    when.Value = false;
    Equal(shown - 2, Reactive.LiveEffectCount);
    Equal(0, count.ObserverCount);
}

static void NoLiveEffectAfterForEachRemove()
{
    var backend = new FakeBackend();
    var items = UseList(new Item(1, "a"), new Item(2, "b"), new Item(3, "c"));
    new Owner().Run(() => backend.Mount(ForEach(items, i => i.Id, item => Text(() => item.Value.Label))));
    int full = Reactive.LiveEffectCount;
    items.Value = new[] { new Item(2, "b") };
    Equal(full - 2, Reactive.LiveEffectCount);
}

static void NoLiveEffectAfterRowDispose()
{
    var backend = new FakeBackend();
    var items = UseList(Enumerable.Range(0, 5).Select(i => new Item(i, $"item {i}")));
    var view = (FakeView)new Owner().Run(() =>
        backend.Mount(LazyColumn(items, i => i.Id, item => Text(() => item.Value.Label))));
    int baseline = Reactive.LiveEffectCount;
    var rows = Enumerable.Range(0, 3).Select(i => view.Source!.CreateRow(backend, i)).ToList();
    Equal(baseline + 3, Reactive.LiveEffectCount);
    foreach (var row in rows) row.Dispose();
    Equal(baseline, Reactive.LiveEffectCount);
}

// ── Plan 0.9: Native<T> ──────────────────────────────────────────────────

static void NativeViewIsBoundAndOwned()
{
    var backend = new FakeBackend();
    var enabled = UseState(false);
    object? contextSeen = null;
    int updates = 0;
    var node = new NativeViewNode(
        context => { contextSeen = context; return new FakeView("Switch"); },
        view => { ((FakeView)view).Text = enabled.Value ? "on" : "off"; updates++; })
        .Background(0xFF112233);

    var owner = new Owner();
    var view = (FakeView)owner.Run(() => backend.Mount(node));
    Same(backend, contextSeen!);
    Equal("off", view.Text);
    Equal(0xFF112233u, view.Background);

    enabled.Value = true;
    Equal("on", view.Text);
    Equal(2, updates);

    owner.Dispose();
    enabled.Value = false;
    Equal(2, updates);
    Equal(0, enabled.ObserverCount);
}

// ── ADR-009 C0: concrete node types ──────────────────────────────────────

static void TypedStylesChain()
{
    var backend = new FakeBackend();
    // Compiles only because Button(...) returns ButtonNode and Text(...) returns TextNode.
    ButtonNode save = Button("Save", () => { }).Primary().Background(0xFFFF0000);
    TextNode caption = Text("note").Caption();
    StackNode column = Column(save, caption).Gap(8);

    var view = (FakeView)new Owner().Run(() => backend.Mount(column));
    var button = view.Children[0];
    Equal(0xFFFF0000u, button.Background);   // the later modifier wins over the style
    Equal(0xFFFFFFFFu, button.TextColor);
    Equal(0xFF666666u, view.Children[1].TextColor);
}

// ── ADR-009 C1: bindable visual modifiers ────────────────────────────────

static void VisualModifiersAreReactive()
{
    var backend = new FakeBackend();
    var selected = UseState(false);
    var size = UseState(14f);
    var view = (FakeView)new Owner().Run(() => backend.Mount(
        Text("x")
            .CornerRadius(() => selected.Value ? 20 : 4)
            .FontSize(size)
            .Bold(selected)
            .Padding(() => selected.Value ? 16 : 8)
            .Width(() => selected.Value ? 200 : 100)
            .Height(() => size.Value * 2)));

    Equal(4f, view.CornerRadius);
    Equal(14f, view.FontSize);
    Equal(false, view.Bold);
    Equal(Thickness.All(8), view.Padding);
    Equal(100f, view.Width);
    Equal(28f, view.Height);

    selected.Value = true;
    size.Value = 18;
    Equal(20f, view.CornerRadius);
    Equal(18f, view.FontSize);
    Equal(true, view.Bold);
    Equal(Thickness.All(16), view.Padding);
    Equal(200f, view.Width);
    Equal(36f, view.Height);
}

static void ConstantModifiersAllocateNoEffect()
{
    var backend = new FakeBackend();
    int before = Reactive.LiveEffectCount;
    var view = (FakeView)new Owner().Run(() => backend.Mount(
        Text("x").CornerRadius(8).FontSize(16).Bold().Padding(12).Size(40, 20).Background(0xFF000000)));
    Equal(before, Reactive.LiveEffectCount);
    Equal(8f, view.CornerRadius);
    Equal(16f, view.FontSize);
    Equal(true, view.Bold);
    Equal(Thickness.All(12), view.Padding);
    Equal(40f, view.Width);
    Equal(20f, view.Height);
}

static void ZeroPaddingIsSkipped()
{
    var backend = new FakeBackend();
    var view = (FakeView)new Owner().Run(() => backend.Mount(Button("b", () => { }).Padding(0)));
    Equal(null, view.Padding);
    var dynamicZero = (FakeView)new Owner().Run(() => backend.Mount(Button("b", () => { }).Padding(() => 0f)));
    Equal(Thickness.All(0), dynamicZero.Padding);
}

// ── ADR-009 C3: theme tokens ─────────────────────────────────────────────

static void ThemeTokensAreReactive()
{
    var app = new TestApp();
    int tokenRuns = 0, otherRuns = 0;
    uint primary = 0;
    var other = UseState(0);
    _ = new Effect(() => { primary = Theme.Current.Primary; tokenRuns++; });
    _ = new Effect(() => { _ = other.Value; otherRuns++; });
    Equal(ColorScheme.Light.Primary, Theme.Current.Primary);   // System mode, system is light

    app.SetColorMode(ColorMode.Dark);
    Equal(ColorScheme.Dark.Primary, primary);
    Equal(2, tokenRuns);
    Equal(1, otherRuns);

    app.SetColorMode(ColorMode.Dark);   // same mode: nothing re-runs
    Equal(2, tokenRuns);

    app.SetColorMode(ColorMode.Light);
    Equal(ColorScheme.Light.Primary, primary);
    Equal(3, tokenRuns);
}

static void SystemSchemeDrivesSystemMode()
{
    var app = new TestApp();
    uint surface = 0;
    int runs = 0;
    _ = new Effect(() => { surface = Theme.Current.Surface; runs++; });

    Theme.SetSystemDark(true);
    Equal(ColorScheme.Dark.Surface, surface);
    Equal(true, Theme.IsDark);

    app.SetColorMode(ColorMode.Light);
    Equal(ColorScheme.Light.Surface, surface);
    int before = runs;
    Theme.SetSystemDark(false);          // forced Light: the system scheme is ignored
    Theme.SetSystemDark(true);
    Equal(before, runs);
}

static void AppThemeIsInstalled()
{
    var backend = new FakeBackend();
    var app = new ThemedApp();
    var host = new FakeHost(app, backend);
    app.AttachHost(host);
    app.OnStart();

    Equal(true, Theme.IsCustomized);
    Equal(0xFF6D28D9u, Theme.Current.Primary);
    Equal(ColorScheme.Light.Error, Theme.Current.Error);   // untouched role keeps its default
    Equal(20f, Theme.Current.Shapes.Medium);

    // The page's tokens are bound to modifiers and follow the mode.
    var page = (FakeView)host.Pages[0].View;
    Equal(0xFF6D28D9u, page.Children[0].Background);
    app.SetColorMode(ColorMode.Dark);
    Equal(0xFFA78BFAu, page.Children[0].Background);
}

static void NoCreateThemeKeepsPlatformTheme()
{
    var backend = new FakeBackend();
    var app = new TestApp();
    var host = new FakeHost(app, backend);
    app.AttachHost(host);
    app.OnStart();
    Equal(false, Theme.IsCustomized);
    Equal(ColorScheme.Light.Primary, Theme.Current.Primary);   // tokens still resolve, to the defaults
}

static void ThemeWithOverridesWorks()
{
    var theme = Theme.Default with
    {
        Light = ColorScheme.Light with { Primary = 0xFF111111 },
        Typography = Typography.Default with { FontFamily = "Inter", Body = 18 },
    };
    Equal(0xFF111111u, theme.Light.Primary);
    Equal(ColorScheme.Dark.Primary, theme.Dark.Primary);
    Equal("Inter", theme.Typography.FontFamily);
    Equal(36f, theme.Typography.Display);
    Equal(ColorScheme.Light.Primary, Theme.Default.Light.Primary);   // the default is untouched
}

static void ModifiersReadThemeTokens()
{
    var backend = new FakeBackend();
    var app = new TestApp();
    int before = Reactive.LiveEffectCount;
    var view = (FakeView)new Owner().Run(() => backend.Mount(
        Text("x")
            .Background(() => Theme.Current.SurfaceVariant)
            .TextColor(() => Theme.Current.OnSurfaceVariant)
            .CornerRadius(() => Theme.Current.Shapes.Medium)));
    Equal(3, Reactive.LiveEffectCount - before);
    Equal(ColorScheme.Light.SurfaceVariant, view.Background);
    app.SetColorMode(ColorMode.Dark);
    Equal(ColorScheme.Dark.SurfaceVariant, view.Background);
    Equal(ColorScheme.Dark.OnSurfaceVariant, view.TextColor);
    Equal(12f, view.CornerRadius);
}

// ── ADR-009 C4 / C5 ──────────────────────────────────────────────────────

static FakeView MountFresh(XenoComponent node) =>
    (FakeView)new Owner().Run(() => new FakeBackend().Mount(node));

static void NoThemeNoDefaults()
{
    var text = MountFresh(Text("x"));
    var button = MountFresh(Button("b", () => { }));
    Equal(null, text.TextColor);
    Equal(null, text.FontSize);
    Equal(null, button.Background);
}

static void ControlsFollowAppTheme()
{
    var app = new ThemedApp();
    app.AttachHost(new FakeHost(app, new FakeBackend()));
    var text = MountFresh(Text("x"));
    var button = MountFresh(Button("b", () => { }));
    Equal(ColorScheme.Light.OnSurface, text.TextColor);
    Equal(16f, text.FontSize);
    Equal(0xFF6D28D9u, button.Background);
    Equal(ColorScheme.Light.OnPrimary, button.TextColor);
    Equal(20f, button.CornerRadius);
    app.SetColorMode(ColorMode.Dark);
    Equal(ColorScheme.Dark.OnSurface, text.TextColor);
    Equal(0xFFA78BFAu, button.Background);
}

static void ExplicitModifiersWin()
{
    var app = new ThemedApp();
    app.AttachHost(new FakeHost(app, new FakeBackend()));
    var text = MountFresh(Text("x", 30).TextColor(0xFF123456));
    var button = MountFresh(Button("b", () => { }).Background(0xFF00FF00));
    Equal(0xFF123456u, text.TextColor);
    Equal(30f, text.FontSize);
    Equal(0xFF00FF00u, button.Background);
    Equal(null, button.TextColor);   // the app took over the look: no variant mixed in
}

static void TextStylesUseTypography()
{
    var app = new ThemedApp();
    app.AttachHost(new FakeHost(app, new FakeBackend()));
    var title = MountFresh(Text("t").Style(TextStyle.Title));
    var label = MountFresh(Text("l").Style(TextStyle.Label));
    Equal(22f, title.FontSize);
    Equal(true, title.Bold);
    Equal(14f, label.FontSize);
    Equal(false, label.Bold);
}

static void ButtonVariantsFollowTheme()
{
    var app = new TestApp();
    var tonal = MountFresh(Button("a", () => { }).Tonal());
    var danger = MountFresh(Button("b", () => { }).Danger());
    var plain = MountFresh(Button("c", () => { }).Plain());
    Equal(ColorScheme.Light.SurfaceVariant, tonal.Background);
    Equal(ColorScheme.Light.Error, danger.Background);
    Equal(ColorScheme.Light.OnError, danger.TextColor);
    Equal(ColorScheme.Light.Primary, plain.TextColor);
    app.SetColorMode(ColorMode.Dark);
    Equal(ColorScheme.Dark.Error, danger.Background);
    Equal(ColorScheme.Dark.SurfaceVariant, tonal.Background);
}

static void DisabledButtonLook()
{
    var app = new TestApp();
    var enabled = UseState(false);
    var primary = MountFresh(Button("a", () => { }).Variant(ButtonVariant.Primary).Enabled(enabled));
    var plain = MountFresh(Button("b", () => { }).Plain().Enabled(() => enabled.Value));
    uint onSurface = ColorScheme.Light.OnSurface & 0x00FFFFFFu;
    Equal(onSurface | 0x1F000000u, primary.Background);
    Equal(onSurface | 0x61000000u, primary.TextColor);
    Equal(ColorScheme.Light.Surface, plain.Background);
    Equal(onSurface | 0x61000000u, plain.TextColor);
    enabled.Value = true;
    Equal(ColorScheme.Light.Primary, primary.Background);
    Equal(ColorScheme.Light.OnPrimary, primary.TextColor);
    Equal(ColorScheme.Light.Primary, plain.TextColor);
    enabled.Value = false;
    app.SetColorMode(ColorMode.Dark);
    Equal((ColorScheme.Dark.OnSurface & 0x00FFFFFFu) | 0x1F000000u, primary.Background);
}

static void MarginModifier()
{
    var both = MountFresh(Text("x").Padding(4, 6).Margin(10, 20));
    Equal(Thickness.Symmetric(4, 6), both.Padding);
    Equal(Thickness.Symmetric(10, 20), both.Margin);

    var none = MountFresh(Text("y").Margin(0));
    Equal(null, none.Margin);

    var size = UseState(8f);
    var live = MountFresh(Text("z").Margin(() => Thickness.All(size.Value)));
    Equal(Thickness.All(8), live.Margin);
    size.Value = 24;
    Equal(Thickness.All(24), live.Margin);
    Equal(null, live.Padding);
}

static void NavigationBarFlag()
{
    Equal(true, new HomeTestPage().ShowsNavigationBar);
    Equal(false, new HomeTestPage { ShowsNavigationBar = false }.ShowsNavigationBar);
}

static void PageBackgroundFollowsTheme()
{
    var app = new ThemedApp();
    var host = new FakeHost(app, new FakeBackend());
    app.AttachHost(host);
    var page = new ThemedPage();
    page.Render(new FakeBackend());
    uint seen = 0;
    page.BindBackground(argb => seen = argb);
    Equal(ColorScheme.Light.Background, seen);
    app.SetColorMode(ColorMode.Dark);
    Equal(ColorScheme.Dark.Background, seen);
}

// ── ADR-010 N1 / N2 / N3 ─────────────────────────────────────────────────

static void AnimTypes()
{
    var t = Transition.Fade + Transition.Slide(Edge.Top) + Transition.Scale(0.5f);
    Equal(true, t.Fades);
    Equal(Edge.Top, t.SlideFrom!.Value);
    Equal(0.5f, t.ScaleFrom!.Value);
    Equal(false, t.Expands);
    Equal(true, Anim.None.IsInstant);
    Equal(true, Anim.Tween(0).IsInstant);
    Equal(false, Anim.Spring().IsInstant);
    Equal(300, Anim.Default.DurationMs);
    Throws<ArgumentOutOfRangeException>(() => Anim.Tween(-1));
    Throws<ArgumentOutOfRangeException>(() => Anim.Spring(0));
}

static (FakeBackend Backend, FakeView Container, State<IReadOnlyList<int>> Items, List<State<int>> Rows) MountList(Transition? transition)
{
    var backend = new FakeBackend();
    var items = UseState<IReadOnlyList<int>>([1, 2, 3]);
    var rows = new List<State<int>>();
    var node = ForEach(items, i => i, row =>
    {
        rows.Add(row);
        return Text(() => $"row {row.Value}");
    });
    if (transition != null)
        node = node.Transition(transition);
    var container = (FakeView)new Owner().Run(() => backend.Mount(node));
    return (backend, container, items, rows);
}

static void RowLeavesAfterExit()
{
    var (backend, container, items, rows) = MountList(Transition.Fade);
    var leaving = container.Children[1];
    var state = rows[1];
    int effects = Reactive.LiveEffectCount;

    items.Value = [1, 3];
    Equal(3, container.Children.Count);              // still there, playing its exit
    Equal(true, leaving.Leaving);
    Equal(effects - 1, Reactive.LiveEffectCount);    // its text effect is already gone
    state.Value = 99;                                // nothing writes to a leaving view
    Equal("row 2", leaving.Text);

    backend.FinishExits();
    Equal(2, container.Children.Count);
    Equal(false, container.Children.Contains(leaving));
}

static void ReAddedKeyGetsNewEntry()
{
    var (backend, container, items, _) = MountList(Transition.Fade);
    var old = container.Children[1];

    items.Value = [1, 3];
    items.Value = [1, 2, 3];                         // key 2 comes back while the old view leaves
    Equal(4, container.Children.Count);
    Equal(true, old.Leaving);
    var fresh = container.Children.Single(c => c.Text == "row 2" && !c.Leaving);
    Equal(false, ReferenceEquals(fresh, old));

    backend.FinishExits();
    Equal(3, container.Children.Count);
    Equal(true, container.Children.Contains(fresh));
}

static void IndicesSkipLeaving()
{
    var (backend, container, items, _) = MountList(Transition.Fade);
    items.Value = [1, 3];                            // 2 leaves
    items.Value = [4, 1, 3];                         // new row goes first
    var order = container.Children.Where(c => !c.Leaving).Select(c => c.Text).ToArray();
    Equal("row 4,row 1,row 3", string.Join(",", order));
    backend.FinishExits();
    Equal(3, container.Children.Count);
}

static void NoTransitionRemovesAtOnce()
{
    var (backend, container, items, _) = MountList(null);
    items.Value = [1, 3];
    Equal(2, container.Children.Count);
    Equal(0, backend.PendingExits.Count);
}

static void ShowBranchLeaves()
{
    var backend = new FakeBackend();
    var on = UseState(true);
    var inner = UseState("a");
    var node = Show(() => on.Value, () => Text(() => inner.Value)).Transition(Transition.Fade);
    var slot = (FakeView)new Owner().Run(() => backend.Mount(node));
    var branch = slot.Children[0];
    int effects = Reactive.LiveEffectCount;

    on.Value = false;
    Equal(true, branch.Leaving);
    Equal(effects - 1, Reactive.LiveEffectCount);
    inner.Value = "b";
    Equal("a", branch.Text);                         // no write to a leaving view
    on.Value = true;                                 // back while the old one still leaves
    Equal(2, slot.Children.Count);
    backend.FinishExits();
    Equal(1, slot.Children.Count);
    Equal("b", slot.Children[0].Text);
}

static void AnimatedModifiers()
{
    var backend = new FakeBackend();
    var open = UseState(false);
    var spring = Anim.Spring();
    var animated = Text("x").Alpha(() => open.Value ? 1f : 0f).Scale(() => open.Value ? 1f : 0.5f).Animate(spring);
    var plain = Text("y").Alpha(() => open.Value ? 1f : 0f);
    var views = new Owner().Run(() => (backend.Mount(animated), backend.Mount(plain)));
    var a = (FakeView)views.Item1;
    var p = (FakeView)views.Item2;
    Equal(0f, a.Alpha);
    Equal(0, a.AnimatedWrites.Count);                // mount write is direct

    open.Value = true;
    Equal(1f, a.Alpha);
    Equal(0.5f + 0.5f, a.Scale);
    Equal(2, a.AnimatedWrites.Count);
    Equal(true, ReferenceEquals(a.AnimatedWrites[0], spring));
    Equal(0, p.AnimatedWrites.Count);                // no .Animate(): instant
    Equal(1f, p.Alpha);
}

static void EnterTransitionsSkipFirstBuild()
{
    var (backend, container, items, _) = MountList(Transition.Fade);
    Equal(0, backend.Entered.Count);                 // the first build does not animate
    items.Value = [1, 2, 3, 4];
    Equal(1, backend.Entered.Count);
    Equal(true, ReferenceEquals(backend.Entered[0].View, container.Children[3]));

    var on = UseState(false);
    var node = Show(() => on.Value, () => Text("x")).Transition(Transition.Scale());
    int before = backend.Entered.Count;
    new Owner().Run(() => backend.Mount(node));
    Equal(before, backend.Entered.Count);
    on.Value = true;
    Equal(before + 1, backend.Entered.Count);
}

static void OnWorker(Action action)
{
    Exception? error = null;
    var thread = new Thread(() => { try { action(); } catch (Exception ex) { error = ex; } });
    thread.Start();
    thread.Join();
    if (error != null) throw error;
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

static void True(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

static void Throws<TException>(Action action) where TException : Exception
{
    try
    {
        action();
    }
    catch (TException)
    {
        return;
    }
    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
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

/// <summary>A page with reactive text, a condition, a keyed list and a lazy list.</summary>
internal sealed class HeavyPage : XenoPage
{
    private readonly State<int> _count = UseState(0);
    private readonly State<bool> _open = UseState(true);
    private readonly State<IReadOnlyList<Item>> _items = UseList(new Item(1, "a"), new Item(2, "b"));

    public override XenoComponent Body() => Column(
        Text(() => $"{_count.Value}"),
        Show(_open, () => Text(() => $"open {_count.Value}")),
        ForEach(_items, i => i.Id, item => Text(() => item.Value.Label)),
        LazyColumn(_items, i => i.Id, item => Text(() => item.Value.Label)).Visible(() => _count.Value >= 0));
}

/// <summary>Styles as extension methods on concrete node types (ADR-009 level 2).</summary>
internal static class TestStyles
{
    public static ButtonNode Primary(this ButtonNode button) =>
        button.Background(0xFF6D28D9).TextColor(0xFFFFFFFF);

    public static TextNode Caption(this TextNode text) => text.TextColor(0xFF666666);
}

/// <summary>An app with its own theme and a page whose background reads a token.</summary>
internal sealed class ThemedApp : XenoApp
{
    public override Theme? CreateTheme() => Theme.Default with
    {
        Light = ColorScheme.Light with { Primary = 0xFF6D28D9 },
        Dark = ColorScheme.Dark with { Primary = 0xFFA78BFA },
        Shapes = Shapes.Default with { Medium = 20 },
    };

    public override void OnStart() => Navigate<ThemedPage>();
}

internal sealed class ThemedPage : XenoPage
{
    public override XenoComponent Body() => Column(Text("themed").Background(() => Theme.Current.Primary));
}
