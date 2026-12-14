# XenoUI

**Declarative, Compose-style UI for .NET 10 — written in pure C#. No XAML. No MAUI handlers.**

XenoUI composes your UI in C#, runs its own layout engine, and draws with SkiaSharp on Android and iOS. Anything that must stay native — keyboard, IME, clipboard — goes through a typed bridge called `NativeTunnel`.

[Français](README.fr.md) · [V1 checklist](docs/v1-checklist.md) · [Install](docs/installation.md) · [MAUI → XenoUI in 15 minutes](docs/maui-to-xenoui.md) · [Roadmap](ROADMAP.md) · [Contributing](CONTRIBUTING.md)

| Area | Status |
|---|---|
| Android | Works today; the best-validated path. Fine for experiments and prototypes |
| iOS | Runtime and IME bridge exist; full validation needs macOS + Xcode |
| Core, StandardLibrary, tooling | **Pre-V1**: APIs may change |
| Media, VS Code extension | Opt-in, Android-first; area branches `skia/*`, see [BRANCHES.md](BRANCHES.md) |
| Native backend (real platform controls) | Separate research line on `experimental/*` branches. Not part of V1 |
| NuGet | Preview `0.1.0-preview.6`, built locally for now. nuget.org publishing is next on the [roadmap](ROADMAP.md) |

## Why XenoUI (and not MAUI)?

- **One language.** Pure C# declarative UI. No XAML, no bindings, no `INotifyPropertyChanged`.
- **Modern DX.** If you know Jetpack Compose, SwiftUI, Flutter or React, the model will feel familiar: `State<T>`, composable functions, fluent modifiers.
- **Pixel control.** XenoUI owns layout and rendering (Skia), so your UI looks the same on every device.
- **Built on .NET for Android / .NET for iOS** directly.
- **Fast, measured.** On a Samsung A15, stable-frame CPU `p95` is 1.6 ms for 100 texts and 0.73 ms for a 10,000-item lazy list, with zero managed allocation in steady state ([report](docs/runtime-benchmark-a15.md)). These are CPU timings, not guaranteed FPS.
- **IDE preview.** `[Preview]` renders components inside Visual Studio while you type, with no build and no device ([guide](docs/visual-studio.md)).

Trade-off: drawn controls are not platform widgets. Accessibility has no full semantic tree yet. Be aware of that before you adopt.

## Quick start

Prerequisites: .NET 10 SDK, the Android workload and a working Android SDK (iOS also needs macOS + Xcode). Until the packages are on nuget.org, pack them from this repo:

```powershell
./tools/Pack-XenoSdk.ps1 -IncludeMedia -IncludeVisualStudio
dotnet new install ./artifacts/packages/XenoUI.Templates.0.1.0-preview.6.nupkg
dotnet new xenoui -n MyApp --feed "$PWD/artifacts/packages"
dotnet build MyApp -f net10.0-android
```

Full details (SDK, `xeno` CLI, Visual Studio previewer, troubleshooting): [Installation](docs/installation.md). On Bash, replace PowerShell's backtick line continuations with `\`.

## Your first page

```csharp
public sealed class App : XenoApp
{
    public override void OnStart()
    {
        Page<HomePage>();
        Navigate<HomePage>();
    }
}

public sealed class HomePage : XenoPage
{
    private readonly State<int> _count = UseState(0);

    public override XenoComponent Body() =>
        Column(
            Text($"Count: {_count}", 28),
            Button("Increment", () => _count.Value++)
                .Background(0xFF6D28D9)
                .CornerRadius(14)
                .Padding(18, 14)
        )
        .Gap(16)
        .Padding(24)
        .CrossAxis(CrossAxisAlignment.Stretch);
}
```

A full sample lives in [`samples/SampleApp`](samples/SampleApp): layout, images, icons, buttons, navigation, scrolling, lazy lists, text input and overlays.

## What you get today

- Declarative composition: `Column`, `Row`, `Box`, `ZStack`, `Text`, `Image`, `Icon`, `Spacer`
- Flex-like layout, rounded corners, elevation, shadows
- Reactive `State<T>` bound to text; explicit rebuild for structural changes
- Stack navigation plus an adaptive `NavigationScaffold` (BottomBar, Rail, Drawer, FAB, TopBar, one stack per destination)
- Compiled, customizable navigation transitions
- Overlays: `Snackbar`, `Alert`, `Dialog`, `Popup`, `BottomSheet`
- Bounded scrolling with inertia; virtualized `LazyColumn<T>` / `LazyRow<T>`
- `TextField` / `TextArea` drawn by XenoUI, fed by the native IME (selection, composition, emoji, Unicode, clipboard, undo/redo)
- `xeno` CLI for Android device discovery and launch; `dotnet new` templates (project, page, component)

## Known limits

- Structural rebuilds replace the active scene (no keyed diffing yet).
- Layout engine is internal (not Yoga).
- `xeno` discovers and launches Android targets only.
- No complete accessibility tree yet; the iOS back gesture is not wired like Android's Back button.
- Packages are previews, not a stable NuGet distribution.

## Documentation

[Docs index](docs/README.md) · [Developer guide](docs/developer-guide.md) · [MAUI → XenoUI](docs/maui-to-xenoui.md) · [Navigation](docs/navigation-scaffold.md) · [Overlays](docs/overlays.md) · [Troubleshooting](docs/troubleshooting.md) · [Architecture](docs/architecture/README.md) · [Decisions and V1 trajectory](docs/architecture/decisions-v1.md)

Most deep-dive docs are currently in French; English translations are tracked in the [roadmap](ROADMAP.md).

## Verify the repo

```powershell
dotnet run --project tests/XenoUI.Core.RegressionTests/XenoUI.Core.RegressionTests.csproj
dotnet run --project tests/XenoUI.Tooling.RegressionTests/XenoUI.Tooling.RegressionTests.csproj
dotnet build samples/SampleApp/SampleApp.csproj -f net10.0-android
```

Contributing: see [CONTRIBUTING.md](CONTRIBUTING.md).
