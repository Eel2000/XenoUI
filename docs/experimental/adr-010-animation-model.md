# ADR-010 — Animation: described in C#, run by the platform

[Native runtime design](native-runtime.md) · [ADR-008 — runtime boundaries](adr-008-native-runtime-boundaries.md) · [ADR-009 — customization](adr-009-customization-model.md) · [Preview plan](native-preview-plan.md)

**Status:** Proposed
**Date:** 2026-12-14
**Amended by:** [ADR-011](adr-011-reactive-threading-and-flush.md) (A3: `WithAnimation` flushes synchronously inside the native transaction; nested calls join the outer batch)
**Scope:** `XenoUI.Native` (animation specs, batching, structural teardown), `XenoUI.Native.Platforms` (native animators)
**Builds on:** ADR-008 (effects, owners, backend contract), ADR-009 (modifiers, theme tokens)

---

## 1. Context

The native runtime updates views through owner-scoped effects: a state change writes one native property
(ADR-008 R2). Animation means that write should happen **over time**, and that structural changes (`Show`,
`ForEach`, navigation) should **enter and leave** visibly.

### 1.1 Constraints

- **No render loop of our own.** Views belong to the platform; frames are produced by Android's
  `Choreographer` / RenderThread and iOS Core Animation.
- **JNI cost.** Driving an animation from C# means one JNI call per property per frame on Android
  (60–120 per second per property), on the main thread.
- **Two animation systems:** `ViewPropertyAnimator`, `ValueAnimator`, AndroidX `SpringAnimation`,
  `TransitionManager`, `RecyclerView.ItemAnimator` on Android; `UIViewPropertyAnimator`, `UIView.Animate`,
  Core Animation, `UISpringTimingParameters`, diffable data sources on iOS.
- **Teardown is immediate today.** `Show` disposes the branch owner and empties its slot at once
  (`Nodes.cs`, `ShowNode`); `KeyedReconciler` removes the child view, then disposes its owner
  (`KeyedLists.cs`). An exit animation needs the view to stay a little longer.
- **Accessibility.** Users can turn animations off (Android animator duration scale, iOS Reduce Motion).

---

## 2. Decision

**Animations are described in C# and run by the platform's animators.** C# sets a target value and a curve
once; the platform interpolates on its own timing. C# never drives an animation frame by frame in the preview.

### 2.1 Animation spec

```csharp
Anim.Tween(durationMs: 200, Easing.Standard)
Anim.Spring(dampingRatio: 0.8f, stiffness: Stiffness.Medium)
Anim.Default                      // = Theme.Current.Motion.Medium
Anim.None
```

| Spec | Android | iOS |
|---|---|---|
| `Tween` | `ViewPropertyAnimator` / `ValueAnimator` + `PathInterpolator` | `UIViewPropertyAnimator` + `UICubicTimingParameters` |
| `Spring` | AndroidX `SpringAnimation` (dynamicanimation) | `UIViewPropertyAnimator` + `UISpringTimingParameters` |

Easing curves are a small fixed set (`Standard`, `Emphasized`, `Decelerate`, `Accelerate`, `Linear`) with
the same cubic-bezier values on both platforms.

### 2.2 Level 1 — Animated properties

```csharp
Text("Saved").Alpha(() => _saved.Value ? 1 : 0).Animate(Anim.Tween(200))
Box(...).Scale(() => _pressed.Value ? 0.96f : 1).Animate(Anim.Spring())
```

- **Rule A1** — `.Animate(spec)` changes *how* the node's property effects write: the first write (mount)
  is direct; every later change animates from the **current on-screen value** to the new target.
- **Rule A2** — only these properties animate: alpha, translation X/Y, scale, rotation, background colour,
  corner radius, and size where the platform supports it. Others still update instantly; this list is
  documented and enforced by the conformance suite.
- New modifiers `Alpha`, `Translation`, `Scale`, `Rotation` are added (bindable, ADR-009 M1).

### 2.3 Level 2 — Animate a state change

```csharp
Button("Details", () => WithAnimation(Anim.Spring(), () => _expanded.Value = !_expanded.Value))
```

- **Rule A3** — `WithAnimation(spec, action)` runs `action` inside a reactive batch (`Reactive.BeginBatch` /
  `EndBatch`). The flush that follows runs **inside one native animation transaction**: every property write
  and every layout change caused by that batch animates with `spec`.
  - iOS: the flush runs in `UIViewPropertyAnimator` animations followed by `LayoutIfNeeded()` on the root.
  - Android: `TransitionManager.BeginDelayedTransition(root, transition)` before the flush, plus property
    animators for the A2 properties.
- A node's own `.Animate()` wins over the transaction's spec (closest wins, as in ADR-009 §2.7).

### 2.4 Level 3 — Enter / exit transitions

```csharp
Show(_error, () => Banner(...)).Transition(Transition.Fade + Transition.Slide(Edge.Top))
ForEach(_items, f => f.Id, Row).Transition(Transition.Fade)
```

- Built-in transitions: `Fade`, `Slide(edge)`, `Scale(from)`, `Expand` (height/width), combinable with `+`.
- **Rule A4 — effects stop now, views leave later.** When a branch or row is removed, its `Owner` is
  disposed **immediately** (no effect may write to a leaving view; ADR-008 R3 holds). The view is
  **detached from the reactive tree but kept in its container** until the exit animation ends, then the
  backend removes it. A leaving view ignores input and is excluded from accessibility.
- **Rule A5 — keyed lists know about leaving views.** `KeyedReconciler` tracks leaving entries separately: a
  key that comes back while its old view is still leaving gets a **new** entry (the leaving view finishes its
  exit); indices for `InsertChild` / `MoveChild` skip leaving views.
- **Rule A6 — lazy lists use the platform.** `LazyColumn` animations come from `RecyclerView` +
  `DiffUtil` + `ItemAnimator` and `UICollectionView` diffable data sources; `.Transition()` on a lazy list only
  selects the platform's item animation style.
- Backend contract additions (ADR-008 R4 justification: removal timing is native): `AnimateIn(view, transition)`,
  `AnimateOut(view, transition, onDone)`, `BeginTransaction(spec)` / `CommitTransaction()`, `AnimateProperty(...)`.

### 2.5 Level 4 — Page transitions

Native by default: Fragment transitions on Android, `UINavigationController` push / pop and interactive
swipe back on iOS. Modal pages use the platform's sheet / modal presentation. Custom page and shared-element
transitions are **not** in the preview.

### 2.6 Level 5 — Gestures and complex animations

- Swipe to delete, pull-to-refresh, bottom-sheet drag: **native components** that track the finger themselves.
- Custom drag (later): a native gesture primitive (`.Draggable(state)`) that moves the view natively and writes
  the **final** value to state, never per frame.
- Lottie / vector animations: `Native<T>` with existing Lottie bindings (ADR-008 R8).

### 2.7 Runtime-wide rules

- **Rule A7 — reduced motion.** If the system disables or reduces animations (Android animator duration
  scale = 0, iOS Reduce Motion), every spec resolves to an instant change, or a short cross-fade for structural
  transitions. Apps do nothing.
- **Rule A8 — interruption.** A new target during an animation continues from the current on-screen value
  (velocity preserved for springs). No jump, no queue.
- **Rule A9 — motion tokens.** `Theme.Motion` (`Short`, `Medium`, `Long`, `Emphasized` specs) extends
  ADR-009's theme; `Anim.Default` and built-in transitions read them.
- **Rule A10 — deterministic tests.** The in-memory backend and headless previews complete every animation
  instantly; conformance tests assert end states and that leaving views are removed after `onDone`.

### 2.8 Not provided in the preview

| Not provided | Why | Instead |
|---|---|---|
| Frame-by-frame C# animation values (`UseAnimatedValue` ticking in C#) | JNI per frame, main-thread load | Levels 1–2 |
| Custom page / shared-element transitions | Large native surface on both platforms | Native page transitions |
| Keyframes, path animations, physics beyond springs | Rare; large API | `.Android()` / `.iOS()` (ADR-009 level 6) or `Native<T>` |
| Custom drag primitive | Needs gesture design | Native components (swipe, sheet, refresh) |

---

## 3. Consequences

### Positive

- Smooth at 60–120 Hz on mid-range phones: one call per animation, interpolation on the platform's
  timing, no per-frame JNI.
- Fits the existing core: `WithAnimation` reuses reactive batching; `.Animate()` changes only how an effect writes.
- Native feel for free: platform springs, list animations, page transitions, reduced motion.
- Tests stay deterministic (A10).

### Negative / accepted costs

- **Teardown becomes two-phase** (A4, A5): the hardest change, in `ShowNode` and `KeyedReconciler`.
- **Layout animation differs per platform:** `TransitionManager` and `LayoutIfNeeded` don't animate exactly
  the same; conformance checks end states and duration, not identical frames.
- **Limited animatable set** (A2); anything else needs level 6 escape hatches.
- **AndroidX dynamicanimation** becomes a dependency (already accepted for AndroidX, plan §3.4).

---

## 4. Implementation

| # | Task | Exit |
|---|---|---|
| N1 | `Anim`, `Easing`, `Transition` types; in-memory backend completes instantly (A10) | Core tests compile against the API |
| N2 | **Two-phase teardown** in `ShowNode` and `KeyedReconciler` (A4, A5), prototyped on the in-memory backend first | Tests: owner disposed at once, view removed after `onDone`; key re-added while leaving gets a new entry; indices skip leaving views |
| N3 | Animated properties (A1, A2): `Alpha`, `Translation`, `Scale`, `Rotation` modifiers, `.Animate()`, native animators on both platforms | Gallery: tween and spring on each property, interrupted mid-way (A8) |
| N4 | `WithAnimation` transaction (A3) on both platforms | Expand/collapse card animates size and content |
| N5 | Enter/exit transitions on both platforms (`Fade`, `Slide`, `Scale`, `Expand`) | `Show` and `ForEach` demo on both platforms |
| N6 | Lazy list animations via `DiffUtil` / diffable data source (A6) | Insert, remove, move, shuffle animate in a 200-row list |
| N7 | Reduced motion (A7) and motion tokens (A9) | With animations off, everything jumps to end state |
| N8 | Native page transitions and modal presentation verified (level 4) | Push / pop / swipe back on both platforms |
| N9 | Measurements: frame drops during a list shuffle and a spring on the A15 | Numbers in `native-runtime.md` §9 |
| N10 | Guide "Animations" (levels, specs, what is not provided) | Published with the preview |

---

## 5. Open questions

1. Should `.Animate()` apply to a node's whole subtree (SwiftUI-like) or only to the node itself? Proposed: node only.
2. Android layout animation: `TransitionManager` (simple, sometimes approximate) vs measuring before/after and
   animating bounds ourselves. Decide after N4.
3. When a parent is removed with a transition, do its children's own exit transitions run? Proposed: no, only
   the outermost leaving node animates.
