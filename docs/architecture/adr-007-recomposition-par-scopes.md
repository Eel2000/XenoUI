# ADR-007 — Smart recomposition tracked by state reads (preview.7)

[Architecture](README.md) · [Runtime](runtime.md) · [V1 decisions](decisions-v1.md) · [Compose comparison](../compose-comparison.md)

**Status:** Proposed
**Date:** 2026-11-19
**Deciders:** runtime maintainer (`XenoUI.Core`), DX/SDK lead
**Supersedes / refines:** ADR-004 ("correct full rebuild first"), §5 of [decisions-v1.md](decisions-v1.md)

> **Target milestone: `0.1.0-preview.7`** (the current version is `0.1.0-preview.6`, see `Directory.Build.props`). Decisions of the deciders, integrated: slice 1 only in preview.7, `Observer` in preview.8, the API is named `Observer`, **no** ZStack host (a dedicated transparent layout mode instead), page-level tracking settled after reading about Compose/SwiftUI (§1.5, §11).

---

## 1. Context

### 1.1 The gap to close

[compose-comparison.md:33](../compose-comparison.md) says it in one line: Compose does *smart recomposition, tracked by state reads*; XenoUI does **explicitly bound `State<T>` plus a page `Rebuild()`**. Concretely, today:

| Need | Current mechanism | Limit |
|---|---|---|
| A text, a color, a progress value follows a state | `Text(state)`, `.Background(state)`, `.TextColor(state)`, `LinearProgress(state)`, `ImageFile(state)`, `.NativeVideo(state)` | **Closed** list of entry points; each one copies the same `engine.Subscribe(...)` block (`Compose.cs:162,185,208,310,658`; `XenoComponent.cs:74,94,311,327`) |
| A **structure** depends on a state (branch, list, computed color) | `Rebuild()` → `ReplaceActiveTree` (`XenoEngine.cs:528`, `XenoApp.cs:290`) | Cost = **the whole page**; granularity = whichever developer remembers to call `Rebuild()` |
| A derived value | Computed in `Body()` or a second `State` updated by hand ([state.md §6](../state.md)) | No `derivedStateOf` |
| Reading `state.Value` in `Body()` | Creates no dependency ([state.md §10](../state.md)) | Trap no. 2 in the traps table |

The `State<T>` getter is a plain accessor (`State.cs:28-39`): **no read is observable**. That is the missing piece.

### 1.2 What the code already offers (and we reuse)

The analysis shows most of the infrastructure exists, because lazy lists had to solve the same problem (rebuild part of the tree without breaking the frame):

| Building block | Where | Why it helps |
|---|---|---|
| **Versioned, generation-checked** subscription | `Engine.Subscribe`, `XenoEngine.cs:322-343` | Guard against late callbacks (`_treeVersion` + `IsAlive(handle)`) |
| Subscription **ownership** per entity | `RegisterEntitySubscription` (`:345`), released by `DestroyEntitySubtree` (`:1386`) | Destroying a subtree already releases everything attached to it, so a nested scope dies with its parent "for free" |
| Complete subtree destruction | `DestroyEntitySubtree` (`:1375-1428`) | Chains, callbacks, editors, scroll, lazy lists, recycled ECS slot with generation |
| **Detached build + journal + rollback + swap** | `TryRewindowLazyList` (`:2866-2964`) | This is *exactly* the protocol of a subtree recomposition: build aside, `catch` → destroy the journal and keep the old tree, otherwise swap |
| Structural work **off the render thread** | `_rewindowQueued`, `DeferStructuralWorkToControlThread` (`:309-320`, `:2317-2324`) | Developer code never runs on the GL thread |
| Atomic replacement of a sub-scene | `ReplaceScaffoldTopBar` (`:109-136`) | A precedent of an "invalidatable subtree" already in production |
| `InsertChild` / `RemoveChild` / `MarkDirty` | `:1230`, `:1314-1336` | Tree surgery is already available |
| ZStack + Stretch model | `LayoutSystem.cs:190`, `:583-587` | Semantic reference for the host (size = child, the child fills). **Decision: do not use it as is**; a dedicated `LayoutDirection.Contents` mode takes over these semantics (§5.2) |
| Scope identity for implicit lazy states | `EnterLazyItemScope`, `ResolveLazyListState` (`:912-959`) | A reusable `(owner, parent, key, call site, occurrence)` model |

### 1.3 Constraints imposed by existing decisions

[decisions-v1.md §5](decisions-v1.md) sets the requirements for any future recomposition. This ADR's answers:

| §5 requirement | Answer |
|---|---|
| Node identity | **Scope identity**, not node identity: `(parent scope, call site, occurrence)`. A scope's children are replaced as a block (no keyed diff, consistent with ADR-004). |
| Subscription ownership | A scope is owned by its **host entity**; it is released through `RegisterEntitySubscription`. |
| Measure / render invalidation | Reuses `MarkDirty`; the host is marked `All` after the swap. |
| Transactions that publish a consistent tree | Detached build + swap under `_syncRoot`, like the rewindow. |
| Navigation and persistent pages | Scopes belong to a **scene**; invisible retained scenes are deferred (§5.4). |
| Reallocatable slabs | No `ref` reference is kept between runs; everything goes through `EntityHandle`. |
| Behavior if composition throws | Journal rollback, old subtree kept, `CompositionFailed` (§5.8). |
| Tooling / debugging | Per-scope counters plus the invalidation cause (§5.9). |
| "No positional hooks until multi-rebuild identity is tested" | **Respected**: no positional `remember`; state stays in fields. |

### 1.4 What makes the problem hard here (and not in Compose)

1. **Modifiers chain on the result** (`Foo().Padding(8)`), after the function returns. Compose passes the `Modifier` *into* the composable function. If we replace a scope's root entity, the outer modifiers are lost. → the **anchor** problem (§5.2).
2. **No positional slots**: `UseState` in `Body()` creates a new object on every call. Upside: a scope has *no implicit state to find again* when it recomposes alone (everything lives in page fields). Downside: no `remember`.
3. **Composition under a lock**: developer code writes into slabs shared with the render thread, so it holds `_syncRoot` while it runs (like the rewindow). Scope size therefore directly determines jitter.
4. **`State<T>` setters are not thread-safe** with respect to the existing bindings ([state.md §10](../state.md)). The "scope" path, on the other hand, must be triggerable from anywhere without corruption.
5. **Semantics already documented as snapshot**: `bool canSubmit = _name.Value.Text.Length > 0` in `Body()` is a *recommended* pattern today. Tracking that read by default would rebuild the page on every keystroke. → tracking must be **opt-in** (§5.1).

### 1.5 What Jetpack Compose and SwiftUI offer

Research done on 2026-11-19; sources at the end of the section. I only read summary pages (Android docs, articles, WWDC23 session 10149 through summaries), not the runtimes' code.

**Jetpack Compose**
- **Observable state + recomposition scopes**: only `State` objects are tracked; a read inside a composable registers a dependency of the current scope. This is the model of option C.
- **Three phases (composition → layout → draw) and deferred reads**: the Android docs recommend reading state as late as possible, for example through the lambda variants of modifiers (`Modifier.offset { … }`, `graphicsLayer { … }`), which lets Compose **skip composition and layout** when only a late phase is affected.
- **Skipping by parameter stability**: a composable re-runs only if its inputs changed. "Strong skipping mode" (the default since Kotlin 2.0.20 according to the official docs) compares unstable parameters by reference (`===`) and stable ones by `equals`. This depends on a **compiler plugin**.
- **`derivedStateOf`**: the derived value only triggers a recomposition when its result changes (for example a "scrolled past a threshold" boolean).
- **Tooling**: recomposition counters and stability diagnostics.

**SwiftUI**
- **Observation (`@Observable`, iOS 17+)**: properties read while evaluating `body` are tracked **per property and per instance**; only the view that read the changed property is invalidated (unlike `ObservableObject`, which invalidates on any `@Published`).
- **Known trap, symmetrical to ours**: a read made inside a content closure (a `List` row, for example) creates no dependency for the parent view. You move it into the `body` of a subview. The unit of tracking is therefore the **small view**.
- **Outside SwiftUI**: `withObservationTracking` explicitly records reads (the equivalent of our `ReadTracker`).
- Reported limits: tracking covers stored properties; an in-place mutation of a collection may not count as a write depending on the declaration.

**What we take from it for XenoUI**

| Finding | Consequence in this ADR |
|---|---|
| Compose gains the most by **moving the read to the cheapest phase** | Slice 1 (lambda bindings that write the slab directly and the `Visual`/`Measure` dirty flags) is the exact equivalent of lambda modifiers. **It delivers most of the gain at low risk** and justifies shipping it alone in preview.7. Plan lambda overloads for the common style properties (`.Padding(() => …)`, `.Width(() => …)`, `.Alpha`/transform once they exist). |
| Compose's **parameter skipping** relies on the compiler | We do not reproduce it (option E rejected). The XenoUI "skip" is: a scope only runs if one of **its read dependencies** changed. |
| SwiftUI and Compose track **by default** in the render function, but their unit is small (view / composable) | Our default unit (the whole page) is too big: **page-level tracking stays opt-in** (slice 3). It becomes the default only if `Observer` and an analyzer have shown that a `Body()` split into scopes is the norm. |
| SwiftUI "read in a closure" trap | Here, lazy list items are built under **their own** scope (§5.7): same discipline, but without the developer having to create a subview. To be documented. |
| `derivedStateOf`: propagates only if the result changes | `UseComputed` compares the result (equality) before invalidating its readers, which also solves the A→B→A false positive for derived values (§5.1). |
| Both ecosystems ship recomposition counters | Confirms §5.9 as a requirement, not an option. |

Sources: [Compose — stability](https://developer.android.com/jetpack/compose/performance/stability) · [Compose — best practices and deferred reads](https://developer.android.com/develop/ui/compose/performance/bestpractices) · [Compose — phases](https://developer.android.com/develop/ui/compose/performance/phases) · [Strong skipping (AndroidX design notes)](https://android.googlesource.com/platform/frameworks/support/+/androidx-main/compose/compiler/design/strong-skipping.md) · [WWDC23 "Discover Observation in SwiftUI"](https://developer.apple.com/videos/play/wwdc2023/10149) · [Swift forums: reads in closures](https://forums.swift.org/t/observable-in-swiftui-confusion/65407) · [Observation: Equatable properties](https://nilcoalescing.com/blog/EquatablePropertiesInObservableClasses).

---

## 2. Decision

**Introduce a read-tracking core and two consumers, delivered in slices, behind an API marked experimental:**

1. **Tracking core**: `State<T>.Value` reports its reads to a *current observer* (thread-local). Outside a scope, nothing changes.
2. **Tracked bindings** (`Text(() => …)`, `.Background(() => …)`, `UseComputed`): one *effect* per property, with no structural change (slice 1).
3. **Reactive scopes** `Observer(() => …)`: a subtree that recomposes in isolation, with a stable transparent-layout host (`LayoutDirection.Contents`), detached build and atomic swap (slice 2, preview.8).
4. **Page-level tracking** (`Body()` itself tracked): **out of preview.7**, opt-in per page (slice 3).

No existing behavior changes until the developer writes `Observer` or a lambda binding.

```mermaid
flowchart TB
    subgraph Authoring[Developer API]
      O["Observer(() =&gt; …)"]
      B["Text(() =&gt; …) / .Background(() =&gt; …)"]
      C["UseComputed(() =&gt; …)"]
    end
    subgraph Kernel[Tracking core - new]
      T["ReadTracker (thread-local)"]
      S["State&lt;T&gt;.Value get → Track()"]
      N["Setter → Invalidate() observers"]
    end
    subgraph Engine[XenoEngine - reused]
      Q["Invalidation queue + _recomposeQueued"]
      R["Recompose: detached build → journal → swap"]
      D["DestroyEntitySubtree / RegisterEntitySubscription"]
      M["MarkDirty → layout → render"]
    end
    O --> T
    B --> T
    C --> T
    S --> T
    N --> Q --> R --> D
    R --> M
```

---

## 3. Options considered

### Option A — Sugar and analyzers only
A Roslyn analyzer that flags "`.Value` read in `Body()` without a binding" plus documentation.

| Dimension | Assessment |
|---|---|
| Complexity | Low |
| Performance gain | None |
| Risk of breakage | None |
| Alignment with §5 | Neutral |

**+** No runtime risk. **−** Does not close the gap; granularity stays "page".

### Option B — Page level: any read in `Body()` triggers `Rebuild()`
The implicit root is the page. A state read in `Body()` invalidates the page, coalesced into one `Rebuild()`.

| Dimension | Assessment |
|---|---|
| Complexity | Low (tracking core + 1 observer) |
| Performance gain | **None** (same cost as a manual `Rebuild()`) |
| Risk of breakage | **High** if enabled by default (keystroke → rebuild → focus lost) |
| Alignment with §5 | Good |

**+** Removes the `Rebuild()` boilerplate (21 occurrences in `SampleApp/Pages`). **−** "Smart" only in appearance: no work is skipped. Useful as a **degenerate case** of C (scope = page), not as an end in itself.

### Option C — Reactive scopes (subtree recomposition) ← **recommended, together with D**
`Observer` creates a stable host; reads are tracked while the scope runs; invalidation rebuilds only that subtree.

| Dimension | Assessment |
|---|---|
| Complexity | Medium-high (concurrency, scenes, identity) |
| Performance gain | **Real**: cost proportional to the scope |
| Risk of breakage | Low (opt-in) |
| Alignment with §5 | Good: reuses the rewindow protocol |

**+** Solves "a structure depends on a state" locally; **lazy list rows become reactive without engine code** (§5.7). **−** Lock held during the build; keyboard focus inside a recomposed scope (§8).

### Option D — Tracked expression bindings (signals style)
`Text(() => $"{a.Value} / {b.Value}")`, `.Background(() => ok.Value ? A : B)`. One effect per property, dependencies rediscovered on every run.

| Dimension | Assessment |
|---|---|
| Complexity | Low-medium |
| Performance gain | Excellent (one slab write, no rebuild) |
| Risk of breakage | Very low |
| Alignment with §5 | Very good: no structural change → no identity question |

**+** Fills the `derivedStateOf` gap, removes the 10 copies of the subscription block, generalizes the closed list of bindings. **−** Does not change structure: C is needed for branches and lists.

### Option E — Full Compose style (positional memoization, skipping by parameter stability)
Requires a code transformation (a compiler plugin). C# source generators do not rewrite method bodies; interceptors do not cover this need.

| Dimension | Assessment |
|---|---|
| Complexity | Very high |
| Risk | Very high; **contradicts §5** ("no positional hooks") |

**Rejected** for preview.7 and for V1.

### Trade-off analysis

C alone makes simple cases (text, color) pay for a subtree rebuild when a slab write would do; D alone does not cover branches. **D first (low risk, useful immediately), then C (the core of the gain)**, with B remaining a setting of C for V1. E is set aside because it would require giving up guarantees we have just documented.

---

## 4. Deep dive: the five hard problems

| # | Problem | Why it is hard here | Answer |
|---|---|---|---|
| P1 | **Start/end of a scope and chained modifiers** | `Observer(...).Padding(8)` modifies the entity *after* it returns | A stable `Contents` host receives the outer modifiers; the content is its single child (§5.2) |
| P2 | **Subscription ownership** | A scope listens to N states; it must release exactly once | The scope registers on its host (`RegisterEntitySubscription`); `DestroyEntitySubtree` does the rest |
| P3 | **Transactions and threads** | Developer code must not run on the GL thread; a state write can come from anywhere | Thread-safe invalidation queue + drain on the control thread under `_syncRoot` |
| P4 | **Coexistence of `Rebuild()` / scenes / lists** | Several concurrent sources of rebuilds | A `Rebuild()` destroys the scene → its scopes are released; the queue is filtered by `IsDisposed` |
| P5 | **Semantic traps of tracking** | Reads in handlers, loops, over-subscription | Tracking **only while a scope runs**; write guard during composition; `Peek()` |

---

## 5. Detailed design

### 5.1 Tracking core

```csharp
// XenoUI.Core/Reactive/ReadTracker.cs  (internal)
internal static class ReadTracker
{
    [ThreadStatic] private static ReactiveRun? t_current;
    internal static ReactiveRun? Current => t_current;
    internal static ReactiveRun? Enter(ReactiveRun run) { var p = t_current; t_current = run; return p; }
    internal static void Exit(ReactiveRun? previous) => t_current = previous;
}

// State<T>
public T Value
{
    get { ReadTracker.Current?.Track(this); return _value; }   // the only change on the read path
    set { /* equality unchanged */ ... _version++; OnChanged?.Invoke(); NotifyObservers(); }
}
public T Peek() => _value;                                    // untracked read
```

Rules:

- **Opt-in by construction**: `Current` is non-null only while a scope or a binding runs. `Clickable(() => …)`, async callbacks and `Body()` are **never** tracked. Reading `.Value` in a handler remains a snapshot.
- **Dynamic dependencies**: the source list is rebuilt on each run (epoch incremented; at the end of a run we unsubscribe from sources not seen again). An `if (a.Value) … else b.Value` branch only listens to what it actually read.
- **Writes during composition are forbidden**: if `Current != null` in the setter → `Trace.TraceWarning` + mark the scope dirty with a cap of passes per flush (3), then `CompositionFailed("reactive loop")`. This avoids a silent fixed point.
- **The existing `OnChanged` event stays intact** (the 10 current bindings keep working). Notification order: classic events first (immediate update), then scope observers.
- **Cost**: one thread-local read on the hot path of `Value`. To be measured with `RuntimeBenchmark`; escape hatch: a global `s_activeRuns` counter tested before the TLS access.
- **A→B→A false positive**: two writes in the same frame that bring the value back to its initial one bump the version twice → one useless recomposition. Accepted (rare); a possible improvement is typed per-dependency snapshots.

### 5.2 Scope host and subtree swap (the core of option C)

**The host is a single-child entity with a new `LayoutDirection.Contents` mode** (decision: no disguised ZStack). Semantics, modeled on what ZStack + Stretch already does (`LayoutSystem.cs:190-195`, `:583-587`) but without going through a container's axes and alignments:

- *Measure*: desired size = that of the single child (+ the host's margins/padding/explicit size, the usual box model).
- *Arrange*: the child receives exactly the host's content box.
- No `Gap`, no main/cross axes, so nothing from a container "leaks" into the content.
- Rendering and hit-testing: the host behaves like a normal container (paints its background if it has one, delegates to its children).

Work this implies (slice 2): `LayoutSystem` (Measure ~`:160-200`, Arrange ~`:346-360`), `RenderSystem`/`InputSystem` (child traversal, already generic through `ChildrenMap`), dedicated layout tests (empty host, host inside a Row/Column with `FlexGrow`, RTL, constraints). The geometry contract stays verifiable in isolation, as milestone M4 of the V1 plan recommends.

```csharp
public static XenoComponent Observer(Func<XenoComponent> content,
    [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
{
    var host = Contents();                                         // receives the outer .Padding/.FlexGrow/.Clickable
    var scope = Engine.CreateScope(host, content, $"{file}:{line}");
    scope.RunInitial();                                            // runs content() under tracking, AddChild(host, child)
    return host;
}
```

Layout rule (documented, with a debug warning like `RegisterScrollState`): **modifiers that affect the parent (`FlexGrow`, `AlignSelf`, `Margin`, `Width/Height`) go on `Observer(...)`, not on the root returned by the lambda.** This is XenoUI's equivalent of Compose's `modifier` parameter.

Recomposition protocol (derived from `TryRewindowLazyList`):

```mermaid
sequenceDiagram
    participant S as State.Value setter
    participant Q as Invalidation queue
    participant C as Control thread
    participant E as Engine (_syncRoot)
    participant R as Render thread

    S->>Q: scope.Invalidate() (Interlocked, once per scope)
    Q->>C: dispatcher.Post(_recomposeOnControlThread) if not already posted
    C->>E: lock(_syncRoot)
    E->>E: sort by depth; skip disposed scopes
    E->>E: Compose.Enter + _buildingSceneId + journal
    E->>E: DETACHED build: content() under ReadTracker
    alt exception
        E->>E: destroy the journal; keep the old subtree; CompositionFailed
    else success
        E->>E: RemoveChild(host, old) ; AddChild(host, new)
        E->>E: DestroyEntitySubtree(old) → releases nested subscriptions
        E->>E: MarkDirty(host, All) ; commit dependencies
    end
    E-->>C: unlock ; FlushEvents ; RedrawRequested
    R->>E: Refresh() (same lock) sees the old OR the new tree
```

Points of attention from reading the code (to handle in the implementation):

1. **False warning from `RegisterScrollState`** (`XenoEngine.cs:1152-1163`): it warns when the state's old container is alive *in the same scene*. During a scope recomposition the old subtree is destroyed **after** the new one is built (needed for rollback) → a systematic warning. Entities inside the subtree being replaced must be ignored.
2. **Pointer target**: `ReplaceActiveTree` calls `InputSystem.OnTreeReplaced`; the rewindow calls `PrepareForLazyMutation`. A scope swap during a gesture must cancel or re-attach the target if it is in the old subtree. Add an `InputSystem.OnSubtreeReplaced(oldRoot)`.
3. **Text editors**: `DestroyEntitySubtree` removes the editor node and closes the IME if it was active (`:1396-1408`). A scope containing a focused `TextField` **loses focus** on every recomposition. `ReplaceTreeCore` already knows how to check that the controller survives (`:1004-1013`); plan the same "controller handover" before destruction. For preview.7: document "do not put an input field in a scope that recomposes while typing" + a test.
4. **Nested scopes**: if parent and child are both dirty in the same flush, process **parents first** (depth stored at creation); destroying the subtree releases the child, which is then skipped (`IsDisposed`).

### 5.3 Scheduling and frame transaction

- Queue: `ConcurrentQueue<ReactiveScope>` + a `_recomposeQueued` flag (`Interlocked.CompareExchange`, same pattern as `_rewindowQueued`, `:2323`).
- **No scope runs on the render thread.** Host with a `ControlDispatcher` → `Post(_recomposeOnControlThread)`. Host without a dispatcher (tests, `PreviewRenderer`) → synchronous drain at the start of `Refresh`, before layout, like the `else` path of `:2326-2337`.
- **Coalescing**: `Invalidate()` enqueues a scope only once (`_dirty` 0→1); N state writes = one run. Scopes are drained in a single pass under a single lock.
- **Lock**: the build holds `_syncRoot` while developer code runs (essential, because `CreateEntity` writes into slabs that rendering reads). Consequence: **a scope's recomposition time = the time rendering can be blocked**. Hence a performance gate (§9) and a "small scopes" guideline.

### 5.4 Scenes, navigation, overlays

- Scopes belong to their host's scene (`EntityState.SceneId`). `Rebuild()` destroys the active scene → its scopes are released by `DestroyEntitySubtree` → entries already queued are ignored (`IsDisposed`). **`Rebuild()` therefore supersedes scopes with no extra code.**
- **Retained, non-visible destinations** (scaffold): recomposing immediately would be invisible work. We mark the scope `Stale` and flush it before publishing the scene in `ActivateRetainedScene` (`:788`). Careful: "interactive" is **not** "visible" (a modal overlay makes the scenes below inert but visible, see `IsEntityInteractive`, `:1182`); a `SceneIsVisible` notion is needed (active scene, chrome, top bar, overlays, incoming/outgoing scenes of a transition).

### 5.5 Threads — who can do what

| Operation | Thread | Note |
|---|---|---|
| Write a `State` read by a scope | **Any thread** | Only enqueues; safe |
| Write a `State` bound by `Text(state)` (existing path) | Control only | Unchanged (documented) |
| Run a scope / a lambda binding | Control (or the `Refresh` caller when headless) | Never the GL thread |
| Swap the tree | Under `_syncRoot` | Atomic with respect to `Refresh` |

### 5.6 Identity

A scope's identity = `(path of parent scopes, call site, occurrence)`. Used for: (a) the identity of **implicit** lazy list states composed inside the scope (same model as `ImplicitLazyIdentity`, `:27-28`); (b) diagnostics. Occurrence counters are **local to the scope** and reset on every run, otherwise a site called in a loop before the scope would shift the numbers. A scope's children have no identity across recompositions (block replacement, as in ADR-004).

`UseState()` inside a scope lambda recreates the state on every run, exactly as in `Body()`: same rule, same documentation. A `Remember(key, factory)` indexed by scope identity is the natural follow-up (preview.8), not a prerequisite.

### 5.7 Lazy lists: per-row reactivity without engine changes

A list item that returns `Observer(...)` returns the host: the host *is* the item's entity (`LazyItemEntry.EntityId`). The list measures the host, so the learned size stays valid. The rewindow already builds items under `EnterLazyItemScope`: the scope identity and the lazy context are captured at creation and restored on recomposition (to be stored in the scope). The "duplicated row states + closures" pattern of [state.md §8](../state.md) becomes:

```csharp
// _following : State<ImmutableHashSet<int>> — the reference is replaced on every toggle.
private XenoComponent PersonRow(int index) =>
    Observer(() =>
    {
        bool following = _following.Value.Contains(index);          // tracked read → dependency of this row
        return Row(
            Text(Names[index], 14),
            Text(following ? "Following" : "Follow", 12)
                .Background(following ? Theme.SurfaceHigh : Theme.Accent)
                .Clickable(() => _following.Value = Toggle(_following.Value, index)));  // handler: not tracked
    });
```

Only the touched row recomposes; the rest of the page and the scroll position are not rebuilt.

### 5.8 Composition failure

Journal rollback (`:2922`); old subtree kept; `CompositionFailed` published once (`EnqueueEvent`, never under the lock). The scope becomes `Faulted`: it keeps its old dependencies **plus** those read during the failed run, so a later state change reruns it. **No automatic retry within the same flush.**

### 5.9 Tooling

- Per-scope counters: call site, number of runs, last duration, **cause** (state name; optional `UseState(initial, name: …)`).
- A "recompositions" debug overlay (the equivalent of Compose's *recomposition counts*) in `PreviewRenderer`/SampleApp.
- `Trace`: `reactive.recompose scope=File.cs:42 deps=3 cause=_followingSet ms=0.4`.

### 5.10 API surface (slice 1: preview.7; slice 2: preview.8; `[Experimental]`, namespace `XenoUI.Core.Reactive`)

```csharp
// Slice 1 — tracked bindings
Text(Func<string> read, float size = 14)
XenoComponent.Background(Func<uint> read) / .TextColor(Func<uint> read)
Computed<T> Hooks.UseComputed<T>(Func<T> derive)      // derivedStateOf: lazy, cached by versions
T State<T>.Peek()                                      // untracked read
void Untracked(Action body)

// Slice 2 — scopes
XenoComponent Observer(Func<XenoComponent> content, [CallerFilePath] .., [CallerLineNumber] ..)

// Slice 3 (out of preview.7)
protected virtual ReadTracking XenoPage.ReadTracking => ReadTracking.ScopesOnly;   // .Page = Body() tracked
```

### 5.11 Slice 1 — generalize the existing binding

Replace the 10 copied blocks with **one** path:

```csharp
engine.Bind(entityId, read: () => state.Value, apply: v => { …write the slab… }, flags: Measure|Arrange|Visual);
```

`Bind` runs `read` under `ReadTracker`, rediscovers dependencies, and applies synchronously on the control thread (the same behavior as today, but with dynamic dependencies). The current `State<T>` overloads become sugar over `Bind(() => state.Value, …)`; `ReactiveString` stays for compatibility. A side benefit: `Text($"{a} / {b}")` with an arbitrary expression, without a magic interpolation handler.

---

## 6. Consequences

**Becomes easier**
- Branches, lists and computed colors react without a page `Rebuild()`, at a cost proportional to the scope.
- `derivedStateOf` exists (`UseComputed`).
- Lazy list rows become individually reactive.
- Bindings are no longer a closed list; 10 copies of code disappear.
- The setter toward a scope can be used from any thread.

**Becomes harder**
- The runtime now has a **recomposition scheduler** (queue, depth, deferred scenes) to maintain.
- A scope's build time blocks rendering (lock): a "small scopes" discipline has to be taught.
- Two mental models coexist (explicit binding *and* tracked read): the docs `state.md §4/§6/§10`, `thinking-in-xenoui.md §3` and `compose-comparison.md` must be rewritten.

**To revisit**
- The default of page-level tracking (slice 3) at V1, after measurement and an analyzer.
- The `Contents` host remains one more entity per scope; measure its layout cost, and later consider mirroring the child's flex properties instead of requiring them on `Observer(...)`.
- Text editor focus handover across a swap.
- Update ADR-004: "any incremental recomposition must first preserve atomicity" → satisfied by §5.2.

---

## 7. Delivery plan

| Slice | Content | Size | In preview.7? |
|---|---|---|---|
| **1** | `ReadTracker`, instrumented `State`, `Engine.Bind`, lambda bindings, `UseComputed`, `Peek` | Small | Yes |
| **2** | `Observer`, `Contents` layout mode, invalidation queue, swap, rollback, scene deferral, diagnostics, lazy items | Large | **No: preview.8** (experimental) |
| **3** | Opt-in page tracking, "`.Value` in `Body()`" analyzer, `Remember(key)`, focus handover | Medium | No (preview.8) |

**preview.7 = slice 1 only** (immediate value, minimal risk, no structure touched). `Observer` and `Contents` arrive in preview.8, which leaves preview.7 to validate the tracking core and its read cost on a device.

### Actions

1. [ ] Verify the "to confirm" points (§10) by reading `InputSystem`, `LazyListTable`, `Compose.Enter`.
2. [ ] Micro-benchmark the instrumented `State.Value` read (`RuntimeBenchmark.cs`).
3. [ ] Slice 1: core + `Bind` + migration of the 10 sites + tests.
4. [ ] Slice 2: `Observer` + engine + concurrency/rollback tests.
5. [ ] Update FR **and** EN: `state.md`, `thinking-in-xenoui.md`, `compose-comparison.md`, `runtime.md §3`, `decisions-v1.md` (ADR-004).
6. [ ] A SampleApp demo page + a recomposition overlay.

---

## 8. Risks

| Risk | Severity | Mitigation |
|---|---|---|
| Lock held during the build → jank | High | Small scopes, a p95 metric per scope, a debug warning above budget |
| Loss of keyboard focus in a recomposed scope | High | Docs + test; controller handover in slice 3 |
| State writes during composition (loops) | Medium | Pass cap + `CompositionFailed` |
| Observer leak (scope not released) | Medium | Release through `RegisterEntitySubscription`; test "1,000 rebuilds, observers == live scopes" |
| False `RegisterScrollState` warning | Low | Exclude the replaced subtree (§5.2 pt 1) |
| Double work (tracked read + explicit binding) | Low | Guide: do not read inside a scope what a binding displays |
| Confusion about `UseState` in a lambda | Medium | Same rule as `Body()`, analyzer in slice 3 |

---

## 9. Test strategy and performance gates

The harness is `tests/XenoUI.Core.RegressionTests` (a list of tuples in `Program.cs`, run with `dotnet run`). Tests to add (invariants, not implementation):

1. A tracked read in a scope recomposes it; a read in a handler **has no effect**.
2. Three writes in one turn → **one** run.
3. Writing an equal value → no run.
4. Parent + child dirty → the child is not run (destroyed by the parent).
5. `Rebuild()` supersedes: no run of a scope from the old scene.
6. Exception in the scope → old subtree intact, `CompositionFailed` once, next state change → a new attempt.
7. 1,000 recompositions → the number of entities, chains, callbacks and observers is **stable** (no slab growth).
8. Write from another thread → run on the control thread (fake `IUiDispatcherCapability`).
9. Late callback after scene destruction → ignored (generation/version).
10. Lazy `Observer` item + reordering by key → learned size kept.
11. `ScrollState` kept across a swap, with no spurious warning.
12. `Observer(...).Padding().FlexGrow().Clickable()`: the host's modifiers survive N recompositions.
13. Focused text field in a scope: documented behavior (focus lost or handed over depending on the slice).
14. Retained invisible scene: scopes deferred, applied on activation.
15. `Peek()` / `Untracked` create no dependency.
16. Benchmark: a stable frame with inactive scopes = **0 managed bytes** (see [runtime.md](runtime.md)).

**Gates** (values to be set after a baseline measurement, no numeric promise here): `State.Value` read cost, p95 recomposition of a ~50-entity scope on the A15 reference, comparison with a page `Rebuild()` on `FeedPage`.

---

## 10. To confirm before implementation (not verified in this analysis)

- `InputSystem`: the exact behavior of a pointer target / gesture whose entity is destroyed by a subtree swap (§5.2 pt 2).
- `LazyListTable` / `LazyListNode`: the host as an item entity does not break the size index or retention by key.
- `Compose.Enter`: re-entrancy when a scope runs while another composition is in progress (a scope nested at creation).
- Definition of `SceneIsVisible` (scaffold, overlays, transitions) from `SceneRecord`.
- `PreviewRenderer` / `PreviewHost`: does the synchronous drain at the top of `Refresh` cover headless rendering?
- Real cost of `ThreadStatic` under CoreCLR/Android (.NET 11) for `State.Value`.

## 11. Decisions taken (2026-11-19)

| # | Question | Decision |
|---|---|---|
| 1 | Milestone | **`0.1.0-preview.7`** |
| 2 | Is slice 2 mandatory for this milestone? | No: **slice 1 only in preview.7**, `Observer` in preview.8 *(answer "yes" to "is slice 1 enough"; to be corrected if the intent was the opposite)* |
| 3 | API name | **`Observer`** |
| 4 | ZStack host (one more entity)? | **No**: dedicated layout mode `LayoutDirection.Contents` (§5.2) |
| 5 | Page tracking by default in V1? | Deferred to the Compose/SwiftUI review (§1.5): **opt-in**, revisited after preview.8 |
