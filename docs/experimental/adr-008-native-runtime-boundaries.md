# ADR-008 — Native runtime: the DSL is the only contract, the runtime carries the platforms

[Native runtime design](native-runtime.md)

**Status:** Proposed
**Date:** 2026-12-14
**Amended by:** [ADR-011](adr-011-reactive-threading-and-flush.md) (R10: threading and flush), [ADR-012](adr-012-platform-specific-code.md) (platform code behind R8), [ADR-013](adr-013-live-theme-switching.md) (`Body()` runs once per mount, not once per page)
**Scope:** `XenoUI.Native`, `XenoUI.Native.Platforms` (branch `experimental/feat/native-runtime-core`)
**Builds on:** [native-runtime.md](native-runtime.md) §3 (layers), §7 (decisions), §9 (v0)

---

## 1. Context

XenoUI's native runtime translates the C# DSL (`Column`, `Text`, `Button`, `State<T>`…) into real
.NET for Android and .NET for iOS controls (`TextView`, `UILabel`, `ListView`, `UITableView`…).
The goal is to give developers native apps **without the handler / mapper architecture** that
.NET MAUI uses, and to concentrate the platform-specific effort in one place: the runtime.

### 1.1 Why not handlers

In MAUI, a cross-platform control (`Button`) lives for the whole lifetime of the screen next to its
native view. A *handler* plus a *property mapper* keeps the two in sync: every property, on every
control, goes through a dictionary of mapper actions, whether it ever changes or not. Extending
the framework means writing or customising handlers. That design gives:

- two object graphs to keep consistent (virtual control + native view);
- a per-property cost paid even for static values;
- a large public extension surface (handlers, mappers, `AppendToMapping`) that becomes API to support forever;
- runtime lookup that is harder to trim and AOT-compile.

### 1.2 What v0 already proves

The v0 runtime (§9 of the design doc) already works without handlers:

- **Nodes are descriptions, not live controls.** `TextNode`, `ButtonNode`, `StackNode`… are consumed
  by `NativeBackend.Mount` and keep no two-way link with the view.
- **Fine-grained updates.** `Body()` runs once. A `Bindable<T>` that is a computation becomes an
  `Effect` that writes **one native property** (`Reactive`, `Effect`, `Owner`).
- **One backend per platform.** `NativeBackend` is a single abstract class of ~15 members
  (`CreateText`, `CreateButton`, `CreateStack`, `InsertChild`, `MoveChild`, `RemoveChild`,
  `CreateSlot`, `CreateLazyList`…), implemented once by `AndroidBackend` and once by `IosBackend`.
- **Structure is driven by the core.** `Show`, `ForEach` (keyed diff, `KeyedLists.cs`) and
  `LazyColumn` (recycling, `LazyList.cs`) are platform-neutral; backends only insert, move or remove.

### 1.3 First on-device run (2026-12-14, Galaxy A15, Android 16)

`samples/NativeSample` was built and run on a phone for the first time:

| Result | Detail |
|---|---|
| Works | Navigation (Up and system back), `Show` mount/unmount at 10, `.Visible(() => …)`, reactive text and colour, `ForEach`/`LazyColumn` with 200 rows, disabled state from a computation |
| Did not compile | `AndroidBackend.cs`: `Orientation` ambiguous between `Android.Content.Res` and `Android.Widget`; `LinearLayout.DividerDrawable` is read-only (use `SetDividerDrawable`) |
| Layout bug | Edge-to-edge (Android 15+ / target SDK 35+): page content starts at y=0, **under the status bar and the action bar**. On the list page the text field and "Ajouter" cannot be reached |

Both failures are platform quirks that leaked out of the backend. That is the class of problem this
ADR assigns to the runtime, and they show it needs conformance tests on real devices.

---

## 2. Decision

**The DSL is the only public contract. Everything platform-specific belongs to the runtime.**
There are no handlers, no mappers and no per-control extension classes in the public API.

### 2.1 Layers and ownership

```text
┌────────────────────────────────────────────────────────────┐
│ App code: XenoApp, XenoPage, Body(), DSL, modifiers,       │  what developers write
│ UseState / UseList, Native<T>(…) escape hatch              │
├────────────────────────────────────────────────────────────┤
│ Core (XenoUI.Native, net11.0, no platform reference)       │
│  · Reactivity: State, Effect, Owner, Reactive (batching)   │  platform-neutral,
│  · Description: nodes, Compose DSL, modifiers              │  unit-tested headless
│  · Structure: Show, ForEach keyed diff, LazyList sources   │
│  · App model: page stack, navigation requests              │
├────────────────────────────────────────────────────────────┤
│ Backend contract: NativeBackend + INavigationHost +        │  small, closed,
│ IUiDispatcher                                              │  internal to XenoUI
├──────────────────────────────┬─────────────────────────────┤
│ Android backend              │ iOS backend                 │  the runtime's
│ Android.Widget, insets, back,│ UIKit, safe area, keyboard, │  hard work
│ Activity lifecycle, IME      │ UINavigationController      │
└──────────────────────────────┴─────────────────────────────┘
```

### 2.2 Rules

**R1 — Nodes are build-time descriptions.**
A node is read once while mounting and is not kept in sync with the view afterwards. Dynamic values reach
the view only through effects. A static modifier (`.Padding(24)`) is applied once and costs nothing
afterwards.

**R2 — One effect per dynamic property, written directly to the native view.**
`Text(() => $"Compteur : {_count}")` becomes `effect(() => textView.Text = compute())` under the current
`Owner`. That effect is the only "mapper" in the system, and it exists only for properties that are
actually dynamic.

**R3 — Every effect has an owner.**
A page owns its tree; a `Show` branch, a `ForEach` item and a lazy row each own their subtree. Disposing
an owner stops its effects and runs its cleanups (event unsubscription, native view release). No effect
may outlive the view it writes to. (Already in v0: `Owner.cs`.)

**R4 — The backend contract is small and closed.**
`NativeBackend` holds *primitives* only: views that need native behaviour (text, button, text input,
image, scroll, stack, box, slot, lazy list) and child operations (insert, move, remove). A new DSL
component is first written as a **composition** of existing primitives. A primitive is added only when
it needs native behaviour that composition cannot give (input method, accessibility semantics,
recycling, platform pickers). The contract is `internal` to XenoUI. App developers never implement it.

**R5 — Structure lives in the core, never in a backend.**
Conditions, keyed reconciliation and lazy-list bookkeeping are written once, in `XenoUI.Native`.
A backend never decides *what* to insert or remove, only *how*.

**R6 — Platform quirks are fixed in the backend, not worked around in app code.**
Insets and edge-to-edge, keyboard avoidance, system back, Dynamic Type / font scale, RTL, dark mode and
OS-version differences are the backend's responsibility. A sample needing a workaround means a backend bug.

**R7 — Native layout stays (per §3.3 / §7 of the design doc), with a written contract.**
Stacks map to `LinearLayout` and `UIStackView`. Each layout modifier (`Gap`, `Weight`, `CrossAxis`,
`Padding`, `FillsMainAxis`) gets a written definition and a conformance test. Small rendering
differences between platforms are accepted; differences in *meaning* (a child that stretches on one
platform and not the other) are bugs.

**R8 — One escape hatch instead of extensible handlers.**
For the rare platform-specific need:

```csharp
// Android
Native(ctx => new MaterialSwitch(ctx),
       update: sw => sw.Checked = _enabled.Value)
```

That's a factory plus an optional update closure that runs as an effect, so it follows R2 and R3
automatically. It is platform-specific code by design (in `Platforms/Android` or `#if ANDROID`).
It replaces custom handlers, `AppendToMapping` and platform effects.

**R9 — No runtime reflection.**
The core and backends stay trimming- and NativeAOT-safe in interpreted mode. The planned Roslyn
generator (§3.5) is an *optimiser* for mount templates, never a requirement.

**R10 — The UI thread is owned by the runtime.**
State writes from any thread are accepted; notifications and effects run on the UI thread through
`IUiDispatcher`, one flush per batch (already in v0: `Reactive.cs`).

### 2.3 What app developers see

| Concept | Public | Notes |
|---|---|---|
| `XenoApp`, `XenoPage`, `Body()` | yes | `Body()` runs once per page |
| DSL functions and modifiers | yes | the contract |
| `State<T>`, `UseState`, `UseList`, computed `Bindable` | yes | tracked reads, batched writes |
| `Native<T>(…)` | yes | platform-specific, opt-in |
| `NativeBackend`, `INavigationHost`, `IUiDispatcher` | **no** | runtime internals |
| Handlers, mappers, renderers | **do not exist** | |

---

## 3. Consequences

### Positive

- **Less work per update:** a state change runs only the effects that read it: one property write each,
  no tree diff, no mapper lookup.
- **Small runtime surface:** adding a platform (or a headless preview backend, §8) means implementing one
  class of ~15 members, not one handler per control.
- **Testable core:** reactivity, keyed diff and lazy-list logic run in `XenoUI.Native.RegressionTests`
  with an in-memory backend, without a device.
- **Small public API:** no handler API to version, document and keep compatible.
- **AOT/trimming friendly** from the start (R9).

### Negative / accepted costs

- **The runtime team carries every platform quirk.** §1.3 shows it from the first run: binding API
  differences and edge-to-edge insets. Most of the effort goes here, and this ADR accepts that on purpose.
- **Fewer extension points.** Third parties cannot restyle a built-in control through a mapper. They
  compose, or use `Native<T>`. Theming (§7: native themes) must be good enough that people rarely want to.
- **Native layout differs slightly between platforms** (R7). Conformance tests bound the difference; they
  do not remove it.
- **Closed primitive set needs discipline.** Pressure to add primitives must go through R4.

### Risks to watch

- **JNI cost on Android** (§4.1): many small property writes cross JNI. Measure calls per update in the
  on-device benchmarks before optimising (generator, batched setters).
- **Owner leaks:** an effect created outside any owner, or a native event left subscribed, keeps views
  alive. The regression tests must assert disposal for `Show`, `ForEach` removal and page pop.
- **`Show` + `.Visible()` on the same node** (known v0 limitation) breaks R2's "one effect per property":
  resolve by wrapping the `Show` content in its own slot.

---

## 4. Alternatives considered

| Option | Why not |
|---|---|
| **MAUI-style handlers + mappers** | Two object graphs, per-property cost on static values, large extension API (§1.1) |
| **Virtual tree + diff on every change** (React / Comet / MauiReactor) | Re-runs `Body()` and diffs the page for each change; v0 shows fine-grained effects plus a localised keyed diff do the same work for less |
| **Drawn rendering (Skia + own layout)**, the current XenoUI | Pixel-identical, but not native: accessibility, text input, platform look and third-party views must be rebuilt by hand. Kept as the other XenoUI line, not this runtime |
| **Public backend API** (let apps implement primitives) | Turns internals into a compatibility promise; `Native<T>` covers the real need |

---

## 5. Implementation plan

| Step | Content | Done when |
|---|---|---|
| 1 | Land the two compile fixes in `AndroidBackend.cs`; apply window insets (status bar + action bar) to the page root on Android 15+ | `NativeSample` builds from a clean checkout; no content under the app bar on the A15 |
| 2 | Write the modifier contract (R7) and a **conformance suite**: the same scenarios run through `AndroidBackend` and `IosBackend` on device/simulator (gap, weight, stretch, `Show` toggle, keyed move/remove, keyboard over a text field) | Suite green on one Android and one iOS device |
| 3 | Ownership tests (R3): page pop, `Show` false, `ForEach` removal, lazy row recycle all dispose their effects | Regression tests assert zero live effects after teardown |
| 4 | `Native<T>(…)` escape hatch (R8) with owner-scoped update effect | Sample page using a platform view with a reactive property |
| 5 | Measurements: JNI calls and allocations per update, list scroll at 200 and 10 000 rows on a mid-range phone | Numbers recorded in `native-runtime.md` §9 |
| 6 | Roslyn generator for mount templates (§3.5), only if step 5 shows the need | Same tests green in generated and interpreted modes |

---

## 6. Open questions

1. **Layout precision vs native layout.** If the conformance suite (step 2) shows that `LinearLayout`
   and `UIStackView` cannot honour the same `Weight`/`Stretch` semantics, do we keep native containers
   with workarounds, or add one custom native container per platform (own measure/arrange, native leaf
   views)? Revisit after step 2; this ADR keeps §7's decision until then.
2. ~~**Android lists:** `ListView` (no AndroidX) vs `RecyclerView` (animated keyed diff, needs AndroidX).~~
   **Decided:** AndroidX is mandatory for the preview ([preview plan](native-preview-plan.md) §3.4: media, maps and
   navigation need it), so lists move to `RecyclerView` + `DiffUtil` in plan item 0.7.
3. **Relation to the drawn XenoUI:** separate product line, or a second backend under the same DSL? The
   DSL is close but not identical today (`Bindable`, `Show`). Decide before `Xeno.SDK` is brought back.
