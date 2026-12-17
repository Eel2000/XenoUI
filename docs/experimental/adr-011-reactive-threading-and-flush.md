# ADR-011 — Reactive threading, flush and animation transactions

[Native runtime design](native-runtime.md) · [ADR-008 — runtime boundaries](adr-008-native-runtime-boundaries.md) · [ADR-009 — customization](adr-009-customization-model.md) · [ADR-010 — animation](adr-010-animation-model.md) · [Preview plan](native-preview-plan.md)

**Status:** Proposed
**Date:** 2026-12-14
**Deciders:** XenoUI maintainers (to confirm)
**Amends:** ADR-008 R10; ADR-010 A3
**Scope:** `XenoUI.Native` (`Reactive`, `Effect`, `State<T>`, `LazyColumnNode`)

## 1. Context
ADR-008 R10 says state writes from any thread are accepted and effects run on the UI thread. In v0 (`State.cs`, `Reactive.cs`, `Effect.cs`):

1. **Data race on the value.** An off-thread write assigns `_value` directly while the UI thread may be reading it. A `T` wider than a machine word (a struct) can be read torn, and there is no memory barrier.
2. **Lost updates.** `State.Update(f)` reads and writes `_value` on the calling thread. Two background `Update(x => x + 1)` calls can both read the same value.
3. **Wrong equality check.** The "equal values are ignored" check runs against the stored value at write time. With writes in flight this can drop a write that should win.
4. **`Reactive.Batch` uses a static depth counter**, which is corrupted by off-thread use.
5. **No synchronous flush.** On Android `EndBatch` posts the flush to the Handler. ADR-010 A3 needs the flush to run *inside* a native animation transaction.
6. **A throwing effect breaks others.** If an effect throws during `Flush`, effects queued behind it keep `_dirty = true` and are never re-enqueued. The throwing effect has already cleared its dependencies, so it never runs again.
7. **Row binding during a flush is skipped.** `LazyColumnNode.Row.Bind` calls `Reactive.Flush()`, which returns at once when a flush is already running. This becomes a real path with §2.4: on iOS, `LayoutIfNeeded()` inside an animation transaction makes `UITableView` request cells synchronously, i.e. during the flush.

On the UI thread itself, "a value is visible before its effects have run" is normal and stays: effects run at the next flush. This ADR does not change that.

## 2. Decision

### 2.1 Single UI thread, single runtime
One reactive runtime per process, one UI thread. `Reactive` stays static. Multi-window and multi-engine are out of scope for the preview, and the guide says so. `Owner`, `Effect` and all view access are UI-thread only.

### 2.2 Off-thread writes are posted operations
- `Value = v` off the UI thread posts the **write operation** (assignment, equality check, notification) to the UI thread. Writes are applied in call order.
- `Update(f)` off the UI thread posts **`f` itself**, applied to the value current on the UI thread, so concurrent updates are not lost.
- The equality check always runs on the UI thread, at apply time.
- `.Value` read off the UI thread returns the last applied value (read through a volatile reference or a lock for wide `T`) and is never tracked. A background read-after-write may return the previous value; `await state.SetAsync(v)` completes once the write is applied.
- `Reactive.Batch(action)` off the UI thread posts the whole `action`.

### 2.3 Two flush modes
1. **Posted** (default): one flush per batch through `IUiDispatcher.ScheduleFlush`.
2. **Synchronous**: `Reactive.FlushNow()` drains the queue inline. It is used only by `WithAnimation` and by lazy-row binding.

### 2.4 Animation transactions (mechanics for ADR-010 A3)
`WithAnimation(spec, action)` on the UI thread, outside a flush and outside a batch:

1. `FlushNow()`: earlier pending writes are applied without animation.
2. Run `action` in a batch.
3. `backend.BeginTransaction(spec)`; `FlushNow()`; `backend.CommitTransaction()`.

Only changes caused by `action` (and the effects they trigger, across flush passes) are animated.

If `WithAnimation` is called **inside a flush or an outer batch** (e.g. from an effect), `action` joins the current batch and is not animated. A debug-build warning says so. Off the UI thread, the whole call is posted.

### 2.5 Effect failure isolation
- Each effect runs in its own `try/catch`; a failure never prevents other queued effects from running.
- Dependencies are collected into a new list during a run. On success it replaces the old list. On failure the effect keeps the **union** of old and newly read sources, so a change to any of them retries it.
- Failures are collected and reported once, after the flush, through `Reactive.UnhandledException`. The default handler rethrows on the UI thread (the app crashes, as for any unhandled .NET exception); apps may replace it to log instead.
- The loop-detection error (ADR-008) stays a hard failure.

### 2.6 Owner-scoped flush for recycled rows
Each `Effect` records its `Owner`. `Reactive.FlushOwner(owner)` runs the dirty effects that belong to `owner` or its descendants, even inside an outer flush (bounded re-entrancy depth). `Row.Bind` uses it, so a recycled row is up to date before it is drawn, whatever the caller.

## 3. Options considered
| Option | Assessment |
|---|---|
| A. Keep v0: assign on caller thread, post notification | Simple; data race, lost updates, no transactions |
| B. UI-thread-only writes (throw otherwise) | Strongest; hostile to `async` code and service hooks (location, media) that complete on background threads |
| **C. Posted write operations, applied in order on the UI thread (chosen)** | One rule; no races; background reads may be stale |
| D. Lock-based atomic publish (v1 ADR-004 style) | Not applicable: there is no tree to publish |

## 4. Consequences
- Easier: effects only see values applied on the UI thread; `Update` is safe from any thread; animation transactions are well defined; service hooks can complete on any thread.
- Harder: background read-after-write semantics must be documented; `Effect` grows an owner reference.
- Revisit: multi-window (needs a per-UI-thread runtime, so `Reactive` becoming an instance).

## 5. Action items
1. [x] `State<T>`: posted write and update operations; UI-thread equality; safe off-thread read; `SetAsync`.
2. [x] `Reactive.Batch` off-thread posting; `FlushOwner`; `Effect.Owner`. (`FlushNow` waits for `WithAnimation`, item 4.)
3. [x] Effect failure isolation; `Reactive.UnhandledException`.
4. [ ] `WithAnimation` per §2.4, with in-memory backend tests (ADR-010 A10), including the nested case.
5. [x] Regression tests: concurrent `Update` from 8 threads × 10 000; throw in the middle of a flush then recover; `Row.Bind` during a flush.
6. [x] Separate fixes found in the same review: `GetItemId` through a key→id table instead of `GetHashCode()`; `KeyedReconciler` checks duplicate keys before mutating anything.
