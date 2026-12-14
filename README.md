# XenoUI Native

**SwiftUI / Compose-style C#, real native controls, without MAUI's layers.**

XenoUI Native translates a C# DSL directly into native .NET for Android and UIKit controls
(`TextView`, `UILabel`, `RecyclerView`, `UINavigationController`…). There are no handlers, no mappers, no XAML
and no virtual tree to diff: `Body()` runs once, and each state change updates only the native properties that read it.

> **Status: experimental.** Branch `experimental/feat/native-runtime-core`. First on-device run on
> 2026-12-14 (Galaxy A15, Android 16): navigation, reactive updates, `Show`, keyed lists and virtualized lists
> work. iOS has not been built yet. The drawn XenoUI (SkiaSharp, ECS, own layout engine) stays on `master`.
> Road to the first preview: [native-preview-plan.md](docs/experimental/native-preview-plan.md).

```csharp
public sealed class CounterPage : XenoPage
{
    private readonly State<int> _count = UseState(0);

    public override XenoComponent Body() =>
        Column(
            Text(() => $"Count: {_count.Value}", 28).Bold(),
            Row(
                Button("−", () => _count.Value--),
                Button("+", () => _count.Value++).Background(0xFF6D28D9).TextColor(0xFFFFFFFF)
            ).Gap(12),
            Button("Reset", () => _count.Value = 0).Visible(() => _count.Value != 0),
            Show(() => _count.Value >= 10, () => Text("Well done!"))
        ).Gap(16).Padding(24);
}
```

Tapping **+** runs three tiny effects: the label's text, the reset button's visibility and the `Show`
condition. No page is rebuilt, and nothing is diffed.

---

## Why another UI framework for .NET?

| | Native views | Updates without re-rendering a tree | C# without XAML |
|---|---|---|---|
| .NET MAUI | yes, through handlers + mappers | no: bindings / `INotifyPropertyChanged` | possible, XAML-first |
| MauiReactor, Comet | yes, on top of MAUI | no: re-render + diff | yes |
| Avalonia, Uno | drawn (Skia); Uno partly native | no: bindings | XAML-first |
| Flutter | drawn | no: widget rebuild | Dart |
| React Native | yes | no: re-render + diff, JS runtime | JavaScript / TypeScript |
| Compose Multiplatform | drawn on iOS | smart recomposition | Kotlin |
| **XenoUI Native** | **yes, created directly** | **yes: fine-grained effects** | **yes** |

*This is our reading of each framework's default model, to explain where XenoUI fits, not a benchmark.
Corrections are welcome.*

## How it works

- **The DSL is the only contract.** App code uses `Column`, `Text`, `Button`, `State<T>`, modifiers and hooks.
  Everything platform-specific lives in the runtime. ([ADR-008](docs/experimental/adr-008-native-runtime-boundaries.md))
- **Nodes are descriptions, not live controls.** They are read once to create native views. Dynamic values
  reach the views only through **effects**, one per property that actually changes. Static values cost nothing
  after the first frame.
- **Owners clean up.** A page, a `Show` branch or a list row owns its effects. Removing it stops them, so a
  removed view never updates again.
- **Structure is diffed only where it changes.** `Show` and keyed `ForEach` reconcile only their own children;
  `LazyColumn` uses the platform's recycling list.
- **One small backend per platform** instead of one handler per control. A new platform (or a headless
  preview) implements a single class.
- **No runtime reflection**, so it stays trimming- and AOT-friendly.

### Customizing controls: plain C#, six levels ([ADR-009](docs/experimental/adr-009-customization-model.md))

```csharp
Button("Save", Save).Background(Theme.Primary).CornerRadius(14)        // 1. modifiers
Button("Save", Save).Primary()                                         // 2. styles = extension methods
public override Theme CreateTheme() => Theme.Default with { … }        // 3. theme tokens → native theme
Button("Delete", Remove).Variant(ButtonVariant.Outlined)               // 4. native variants
static XenoComponent Card(string title, string body) => Column(…)      // 5. your controls = functions
Button("Pay", Pay).Android(b => …).iOS(b => …)                         // 6. the real native view
```

The closest one wins. There are no handlers to override, no resource dictionaries and no selectors.

### Animation: described in C#, run by the platform ([ADR-010](docs/experimental/adr-010-animation-model.md))

```csharp
Box(…).Scale(() => _pressed.Value ? 0.96f : 1).Animate(Anim.Spring())
Button("Details", () => WithAnimation(Anim.Spring(), () => _expanded.Value = !_expanded.Value))
Show(_error, () => Banner(…)).Transition(Transition.Fade + Transition.Slide(Edge.Top))
```

C# sets a target and a curve once. Android's and iOS's own animators do the frames, so there's no per-frame C#.
Reduced-motion settings are respected automatically.

> Customization and animation are **designed, not implemented yet**: the snippets above show the target API.

---

## What is in the repository

| Project | Role |
|---|---|
| `XenoUI.Native` | Portable core (`net11.0`): DSL, fine-grained reactivity (`State<T>`, effects, owners), keyed reconciler, `XenoApp` / `XenoPage`. No platform reference. |
| `XenoUI.Native.Platforms` | Backends: Android (`TextView`, `LinearLayout`, `ListView`, page stack in an Activity) and iOS (`UILabel`, `UIStackView`, `UITableView`, `UINavigationController`). |
| `samples/NativeSample` | Home, counter and list (virtualized `LazyColumn` or keyed `ForEach`, 200 items). |
| `tests/XenoUI.Native.RegressionTests` | Core tests on an in-memory backend: reactivity, `Show`, keyed diff, recycled list, navigation. |
| `XenoUI.Tooling` | The `xeno` tool (Android devices, build + install + launch). |
| `docs/experimental` | Design, ADR-008 to ADR-010, preview plan. |

The drawn engine's projects (`XenoUI.Core`, `XenoUI.StandardLibrary`, `XenoUI.Media*`, Skia previews,
`Xeno.SDK`, templates) are not on this branch. Some will come back, adapted to the native runtime.

## Try it

Prerequisites: .NET 11 SDK, the Android workload and the Android SDK platform 37 (plus the iOS workload and
Xcode on a Mac for iOS).

```powershell
# Core tests (no device needed)
dotnet run --project tests/XenoUI.Native.RegressionTests

# Android: build, install and run on a connected device
dotnet build samples/NativeSample -f net11.0-android -p:XenoSkipIos=true -t:Install
dotnet run --project XenoUI.Tooling -- devices
dotnet run --project XenoUI.Tooling -- run --project samples/NativeSample/NativeSample.csproj --device <id>

# iOS (Mac)
dotnet build samples/NativeSample -f net11.0-ios -t:Run
```

- `XenoSkipIos=true` avoids requiring the iOS workload. `xeno run` does not forward MSBuild properties: set it as
  an environment variable instead (`$env:XenoSkipIos = "true"`).
- If the build says `android.jar` for API 37 is missing, point it at an SDK that has it:
  `-p:AndroidSdkDirectory=<path to your Android SDK>`.

### Known issues

- On Android 15+ (edge-to-edge), page content starts under the status bar and the app bar. Fix planned in
  phase 0 of the plan.
- Two compile fixes in `AndroidBackend.cs` (`Orientation` ambiguity, `SetDividerDrawable`) are needed with
  current .NET for Android bindings.
- iOS has never been built.

---

## Coming soon

### Road to `0.1.0-native-preview.1`

Full detail, exit criteria and risks: [native-preview-plan.md](docs/experimental/native-preview-plan.md).

| Phase | What | Status |
|---|---|---|
| 0 | Foundation: compile fixes, edge-to-edge insets, **first iOS build**, CI, conformance and leak tests, `RecyclerView` / `UICollectionView`, `Native<T>` escape hatch, trimming / AOT checks, baseline measurements | Next |
| 1 | UI completeness: customization (theme, styles, variants), animation, primitives, overlays, navigation, accessibility | Planned |
| 2 | Device services as hooks: permissions, storage, secure storage, share, connectivity, haptics… | Planned |
| 3 | Media: video, audio with background and lock-screen controls, recording, camera and photo picker | Planned |
| 4 | Maps and location | Planned |
| 5 | Notifications: local and push (FCM / APNs) | Planned |
| 6 | `Xeno.SDK`, `dotnet new` template, previews, guides, Showcase app, **preview release** | Planned |

### Beyond the code

What we believe decides whether a framework gets adopted, alongside the roadmap:

- **Reliability first.** Same behaviour on Android and iOS, checked by a conformance suite on real devices,
  and no platform workarounds in app code. Every quirk is fixed in the runtime.
- **Hot Reload.** Change a page's code and see it without losing state. It needs its own design, since `Body()`
  runs once.
- **A gradual path in.** Host a XenoUI page inside an existing .NET MAUI or native .NET app, and host native or
  MAUI views inside XenoUI through `Native<T>`, so teams can try it one screen at a time.
- **Published numbers.** Startup time, 10 000-row scroll, list animations and app size, measured next to .NET MAUI
  on the same mid-range phone, with the code to reproduce them.
- **Open design.** Decisions are written as ADRs in `docs/experimental` before they are built, and feedback on
  them is welcome.
- **A steady cadence.** Regular preview releases and a public roadmap.

## License

See [LICENSE.txt](LICENSE.txt).
