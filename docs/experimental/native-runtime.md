# Experiment: XenoUI native runtime

> **Status: exploration, branch `experimental/native-runtime`.** Nothing here commits the main XenoUI
> (Skia rendering, ECS/DOD, rebuilt `Body()`). This branch starts from `feat/dotnet11-coreclr-android`
> (.NET 11, CoreCLR on Android).

## 1. The idea

Keep the XenoUI DSL developers already know (`Column`, `Text`, `Button`, `State<T>`…), but instead of
drawing every pixel with SkiaSharp, **translate it into real native controls**:

- Android: `TextView`, `Button`, `EditText`… through the **.NET for Android** bindings, created in code (no XML);
- iOS: `UILabel`, `UIButton`, `UITextField`… through **.NET for iOS** (UIKit).

Developers write neither XML nor UIKit: they write XenoUI. The runtime acts as the translator, the way
Entity Framework translates `FirstOrDefault()` into `SELECT … LIMIT 1`.

We build on what Microsoft already maintains (the .NET/CoreCLR runtime, the Android and iOS bindings,
the tooling) so that we only maintain the DSL and the translator.

## 2. What changes compared to the current XenoUI

| | Current XenoUI | Native runtime (experimental) |
|---|---|---|
| Rendering | SkiaSharp, own engine | The platform's native views |
| Internal model | ECS / DOD, scenes | Lightweight runtime: node tree + bindings |
| Updates | `Body()` rebuilt, scene replaced | Fine-grained updates + keyed diff for structure only |
| Accessibility | Missing (P0) | Provided by native views (TalkBack, VoiceOver) |
| Look | Identical on every platform | Native, so it differs per platform |
| Custom effects (shadows, transitions, overlays) | Drawn by Skia | To be rebuilt with native APIs |

This is **not** the Jetpack Compose model: Compose draws on the Android Canvas itself, like the current
XenoUI. The target model is closer to React Native (Fabric) or .NET MAUI handlers, without depending on MAUI.

## 3. Layered architecture

```text
┌──────────────────────────────────────────────┐
│ 1. XenoUI DSL (unchanged for developers)      │  Column, Row, Text, Button, State<T>
├──────────────────────────────────────────────┤
│ 2. Roslyn generator (compile time)            │  mount templates + bindings, no reflection
├──────────────────────────────────────────────┤
│ 3. XenoUI runtime (.NET)                      │  nodes, fine-grained bindings, keyed diff
├───────────────────────┬──────────────────────┤
│ 4a. Android mount     │ 4b. iOS mount        │  one "mapper" per control
│ .NET for Android      │ .NET for iOS (UIKit) │
└───────────────────────┴──────────────────────┘
```

### 3.1 DSL

The DSL remains the public contract. A screen description (today `Body()`, the name may change) is still
needed: a diff or a binding always needs a starting description. The difference is that it is **no longer
re-run** on every state change.

### 3.2 Runtime: hybrid model

Chosen direction: **fine-grained for properties, keyed diff for structure.**

- **Properties (SolidJS model)**: the description runs once. Each `State<T>` is bound to a single native
  property (`textView.Text`, `label.Text`, color, visibility…). A state change is one assignment, with no
  tree and no diff.
- **Structure (React/Fabulous model, localized)**: conditions (`Show`), lists (`ForEach`) and page changes
  produce a small subtree compared by key with the previous one; only added, moved or removed views are touched.

No ECS and no DOD tables in this runtime.

### 3.3 Layout: native (decided)

Layout is **native**: `LinearLayout`, `FrameLayout` or `ConstraintLayout` on Android; `UIStackView` and
Auto Layout on iOS. The XenoUI layout engine is not used in this experiment. We accept that rendering
differs slightly between platforms: that is the price of native.

### 3.4 Mount: one mapper per control

For each DSL control, one mapper per platform: creation of the native view, the list of bindable properties
and their setters, event subscriptions (click, input). Example: `Text` → `TextView` / `UILabel`.

### 3.5 Roslyn generator

A source generator can only **add** code; it does not rewrite an existing method. Two levers:

- generate, for each page, the code that creates the views and wires the `State`s (no reflection,
  AOT/trimming compatible);
- use **interceptors** (stable API since Roslyn 4.12 / .NET 9 SDK) to replace `Column(...)`, `Text(...)`
  calls with specialized versions.

The generator is an optimizer: the runtime must work without it (interpreted mode) for debugging and previews.

## 4. Costs and constraints

### 4.1 JNI on Android

The .NET for Android APIs (`TextView`, `Button`…) are themselves JNI wrappers: every `textView.Text = …`
crosses JNI. Reusing .NET for Android **hides** JNI, it does not remove it. It is the same cost as any
regular .NET for Android app, so it is acceptable, provided that we:

- only touch a view when the value actually changes;
- batch updates per frame;
- create views in code (no XML inflation).

On iOS, direct Objective-C calls are significantly cheaper.

### 4.2 GC

- never rebuild the DSL tree on a state change;
- generic `State<T>`, no boxing or `object` on hot paths, avoid closures;
- Android: every native view has a peer object on the .NET side, and the GC coordinates both virtual
  machines. Keep few peers, reuse them (recycled lists) and release them (`Dispose`) properly.

### 4.3 Third-party SDKs (Firebase, etc.)

- existing NuGet bindings when they are maintained;
- otherwise **Native Library Interop** (slim bindings): a thin Kotlin/Swift layer that exposes only what is
  needed with simple types, bound to .NET.

## 5. Related work

- **Comet** (Microsoft, maui-labs): fluent C# DSL, signals, Roslyn generators; built on MAUI handlers.
- **MauiReactor**: MVU components on top of .NET MAUI.
- **Fabulous**: MVU in F# (Elm model), tree diff applied to MAUI / Avalonia controls.
- **React Native (Fabric)**: shadow tree, Yoga layout, mounting onto native views.
- **SolidJS**: no virtual DOM, compiled templates and fine-grained reactions.

What sets XenoUI apart: no MAUI dependency, fine-grained bindings by default, the generator at the center.

## 6. Proposed prototype (step 1)

Android only:

1. Counter: `Column`, `Text` bound to a `State<int>`, `Button`.
2. Hand-written mappers (`TextView`, `Button`, `LinearLayout`).
3. Fine-grained `State<T>` → native property binding.
4. Measurements: JNI calls per state change, allocations per update.
5. Then: `Show` and `ForEach` with a keyed diff, and a first generator.

## 7. Decisions

Guiding principle: **everything stays native.**

| Topic | Decision |
|---|---|
| Layout | Native (Android containers, `UIStackView` / Auto Layout on iOS) |
| Navigation | Native: Activity/Fragment on Android, `UINavigationController` and equivalents on iOS |
| Themes and styles | Native: Material/AppCompat themes on Android, UIKit appearance on iOS |
| Updates | Hybrid: fine-grained bindings for properties, keyed diff for structure |
| `[Preview]` previews | Headless rendering **with real native views**, from the description produced by the runtime (to be designed, § 8) |

## 8. Previews: an avenue to explore

The runtime produces a platform-independent view description (a tree of nodes and properties). That is a
big advantage for previews: the description can be produced without a device, then rendered by real
native views in a headless environment.

Options to evaluate:

- **Android**: render the description on the desktop JVM with layoutlib, the rendering library used by
  Android Studio (and by Paparazzi for emulator-free snapshots). The description would be serialized on the
  .NET side, then replayed by a small Kotlin host that creates the matching Android views.
- **iOS**: render in the simulator (snapshot of an offscreen UIKit view), which requires a Mac.

Open questions: serialization format of the description, fidelity of native themes in headless rendering,
acceptable refresh latency in the IDE.

## 9. v0 implementation (branch `experimental/feat/native-runtime-core`)

Status: first end-to-end runtime, **not yet compiled or run on a device** at the time of writing (the
authoring environment had no .NET SDK). The core tests are ready to run:
`dotnet run --project tests/XenoUI.Native.RegressionTests`.

### Core (`XenoUI.Native`, `net11.0`, no platform reference)

| Piece | Files | Role |
|---|---|---|
| Fine-grained reactivity | `Reactivity/` | `State<T>` (tracked reads, notified writes), `Effect` (re-runs when a state it read changes), `Owner` (lifetime), `Reactive` (effect queue, one flush per batch on the UI thread, loop detection), `Bindable<T>` (constant or computation) |
| Description | `Components/` | Nodes (`TextNode`, `ButtonNode`, `StackNode`, `ShowNode`…), the `Compose` DSL, fluent modifiers |
| Translation | `Rendering/NativeBackend.cs` | Minimal backend contract: create views, insert / move / remove children |
| Keyed diff | `Rendering/KeyedLists.cs` | `ForEach`: keeps the views of kept keys, updates their item state, mounts new ones, tears down missing ones, moves as little as possible |
| Virtualized list | `Rendering/LazyList.cs` | `LazyColumn`: rows created once, re-bound through their item state when the platform recycles them |
| Application | `App/` | `XenoApp` (page stack, back), `XenoPage` (`Body()` runs once), `INavigationHost` |

### Backends (`XenoUI.Native.Platforms`)

| | Android (`AndroidHost`) | iOS (`IosHost`) |
|---|---|---|
| Text / button / field | `TextView`, `Button`, `EditText` | `UILabel` (Dynamic Type), system `UIButton`, `UITextField` |
| Layout | `LinearLayout` (gap = transparent divider), `FrameLayout`, `ScrollView` | `UIStackView`, Auto Layout, `UIScrollView` |
| Virtualized list | `ListView` + `BaseAdapter` (`convertView` recycling) | `UITableView` (reused cells, automatic height) |
| Navigation | page stack in the Activity, action bar (title, Up arrow), system back (API 33+ and older) | `UINavigationController`, one `UIViewController` per page, native swipe back |
| Theme | the Activity theme (`Theme.DeviceDefault…`) | system colors and fonts (light / dark) |
| UI thread | main looper `Handler`, cached flush runnable | `DispatchQueue.MainQueue` |

### Known limitations of v0

- **Not compiled**: a few .NET for Android / iOS API names may need adjusting on the first build.
  Update: Android built and ran on a Galaxy A15 (ADR-008 §1.3); the core and its 36 regression tests
  build and pass (checked with the .NET 10 SDK; CI uses .NET 11). iOS has still never been built.
- Android: pages are views inside a single Activity, not yet AndroidX Fragments; `ListView` rather than
  `RecyclerView` (no AndroidX dependency for now). List insertions are not animated.
- iOS: `UITableView` reloads the whole list on every change (no batched updates yet).
- Edge-to-edge: checked on a Galaxy A15 (Android 15) and a Galaxy S20 (Android 13). The host requests it on
  Android 11+, makes the system bars transparent and pads every page with the insets; see
  [Spacing, margins and window insets](spacing-and-insets.md). Not yet checked on an iPhone.
- ~~`Show` and `.Visible()` on the same node conflict~~: fixed, `.Visible()` on a `Show` is folded into its
  condition (plan 0.10).
- No Roslyn generator yet: the runtime works in "interpreted" mode, without reflection.
- No `Xeno.SDK`: the sample is a plain .NET for Android / iOS project with its own entry points.

### Next feature branches

1. On-device validation + measurements (JNI calls per update, allocations).
2. Roslyn generator (precompiled mount templates).
3. Android navigation with Fragments, `RecyclerView` with an animated keyed diff.
4. Bring back `Xeno.SDK` and the templates for the native runtime.
5. Native headless previews (§ 8).

## Developer guides

- [Gallery sample guide](gallery-guide.md): what the gallery contains, how each page is built, patterns and pitfalls.
- [Spacing, margins and window insets](spacing-and-insets.md): padding, margin, gap, clipping, insets and the
  per-page navigation bar.
