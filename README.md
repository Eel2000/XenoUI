# XenoUI

> A zero-GC, cross-platform UI framework for .NET — powered by an Entity-Component-System engine and SkiaSharp rendering.

## What Is XenoUI?

XenoUI is a **from-scratch UI framework** that renders directly to an OpenGL/Metal surface via [SkiaSharp](https://github.com/mono/SkiaSharp). It uses no platform UI controls — every pixel is drawn by XenoUI's own layout and render pipeline.

The framework is built on three principles:

1. **Zero GC pressure** — All UI data lives in native memory via slab allocators (`NativeMemory.Alloc`). No heap allocations on the hot path.
2. **Declarative + Immediate rebuild** — UI is declared as a tree of structs. On state change, the entire tree is reconstructed (not diffed) using reused memory buffers.
3. **ECS architecture** — UI elements are integer entity IDs. Components (Style, Transform, Visual, Text, Interaction) are stored in parallel arrays. Systems (Layout, Render, Input) operate on those arrays.

---

## Quick Start

### Prerequisites

- [.NET 10.0 SDK](https://dotnet.microsoft.com/) or later
- Android SDK (for Android) or Xcode (for iOS)

### Hello World

A complete XenoUI app needs just 3 files:

**`MyApp.csproj`**
```xml
<Project Sdk="Microsoft.NET.Sdk">
  <Import Project="path/to/Sdk.props" />
  <PropertyGroup>
    <TargetFrameworks>net10.0-android;net10.0-ios</TargetFrameworks>
    <OutputType>Exe</OutputType>
    <XenoAppId>com.mycompany.myapp</XenoAppId>
    <SupportedOSPlatformVersion>13.0</SupportedOSPlatformVersion>
  </PropertyGroup>
  <Import Project="path/to/Sdk.targets" />
</Project>
```

**`App.cs`**
```csharp
public class App : XenoApp
{
    public override void OnStart()
    {
        Page<HomePage>();
        Navigate<HomePage>();
    }
}
```

**`Pages/HomePage.cs`**
```csharp
public class HomePage : XenoPage
{
    private int _count = 0;

    public override XenoComponent Body() =>
        Column(
            Text($"Count: {_count}")
                .FontSize(32)
                .TextColor(0xFFFFFFFF),
            Box(200, 60)
                .Background(0xFF4CAF50)
                .CornerRadius(12)
                .Clickable(() => { _count++; Rebuild(); })
        ).Padding(24).Background(0xFF121212);
}
```

No `MainActivity`, no `Main.cs`, no `Info.plist`, no `using` statements — the SDK injects everything.

### Build & Run

```bash
# iOS Simulator
dotnet build samples/SampleApp/SampleApp.csproj -t:Run -f net10.0-ios

# Android Emulator
dotnet build samples/SampleApp/SampleApp.csproj -t:Run -f net10.0-android
```

---

## API Overview

### Layout Primitives

| Factory | Description |
|---|---|
| `Column(...)` | Vertical layout container |
| `Row(...)` | Horizontal layout container |
| `Box(w, h)` | Colored rectangle |
| `Text("...", fontSize)` | Text display (auto-sized) |
| `Spacer()` | Flexible space (FlexGrow=1) |

### Modifiers (Fluent Chaining)

```csharp
Box(200, 100)
    .Background(0xFF2196F3)       // ARGB color
    .CornerRadius(16)             // Rounded corners
    .Padding(12)                  // Inner spacing (all sides)
    .Margin(8)                    // Outer spacing (all sides)
    .FlexGrow(1)                  // Consume remaining space
    .Clickable(() => DoSomething()) // Tap handler
```

**Layout modifiers**: `.Padding()`, `.Margin()`, `.Width()`, `.Height()`, `.Size()`, `.FlexGrow()`, `.Gap()`, `.MainAxis()`, `.CrossAxis()`, `.AlignSelf()`

**Visual modifiers**: `.Background()`, `.CornerRadius()`

**Text modifiers**: `.TextColor()`, `.FontSize()`

**Interaction**: `.Clickable(Action)`

### Conditional Rendering

```csharp
Column(
    Text("Always visible"),
    showDetails ? Text("Details here") : XenoComponent.None
)
```

---

## Project Structure

```
XenoUI/
├── XenoUI.Core/                  # Platform-agnostic engine
│   ├── Compositor/               # App, Page, Compose API, XenoComponent
│   │   ├── XenoApp.cs            # Base app class — lifecycle, navigation, rebuild
│   │   ├── XenoPage.cs           # Base page class — stateful, self-contained
│   │   ├── XenoAppDiscovery.cs   # Assembly reflection to find app subclass
│   │   ├── Compose.cs            # Static factory (Column, Row, Box, Text, Spacer)
│   │   └── Widgets/
│   │       └── XenoComponent.cs  # 8-byte struct handle + fluent modifiers
│   ├── Components/               # ECS data structs
│   │   ├── Primary/              # StyleComponent, TransformComponent, VisualComponent,
│   │   │                         # EntityState, LayoutCache, TextComponent, InteractionComponent
│   │   └── Enums/                # LayoutDirection, MainAxisAlignment, CrossAxisAlignment,
│   │                             # LayoutDirtyFlags
│   ├── Doddb/                    # Data-Oriented Database
│   │   └── XenoUICacheMemory.cs  # 7 parallel XenoSlabs + hierarchy map
│   ├── Memory/                   # Memory management
│   │   ├── XenoSlab.cs           # Unsafe slab allocator (NativeMemory)
│   │   ├── StringTable.cs        # Managed string storage
│   │   └── CallbackTable.cs      # Managed Action storage
│   └── Pillars/                  # Engine systems
│       ├── XenoEngine.cs         # Orchestrator — frame loop, dirty tracking
│       ├── LayoutSystem.cs       # Two-pass layout (Measure + Arrange)
│       ├── RenderSystem.cs       # SkiaSharp rendering with paint caching
│       └── InputSystem.cs        # Hit testing + press feedback
│
├── XenoUI.Android/               # Android platform bridge
│   └── Xeno/XenoView.cs          # SKGLSurfaceView — touch, density, paint loop
│
├── XenoUI.Ios/                   # iOS platform bridge
│   └── Xeno/XenoView.cs          # UIViewController + SKGLView — touch, density, paint
│
├── XenoUI.StandardLibrary/       # Pre-built widgets (placeholder)
│
├── XenoUI.BuildTasks/            # MSBuild task for manifest generation
│
├── Sdk.props                     # SDK early imports (references, global usings)
├── Sdk.targets                   # SDK late imports (entry points, manifests)
├── platforms/                    # Injected entry points (Main.cs, MainActivity.cs)
│
├── samples/
│   └── SampleApp/                # Working demo app with pages + components
│
└── docs/                         # Technical documentation
    ├── architecture.md           # Engine internals, ECS, memory, dirty flags
    ├── sdk-and-project-setup.md  # Build pipeline, SDK system, configuration
    └── app-lifecycle.md          # Boot sequence, navigation, state, platform integration
```

---

## Architecture at a Glance

```
┌─────────────────────────────────────────────────────┐
│                   Your App Code                      │
│   XenoApp → XenoPage → Body() → Compose.Column()   │
└──────────────────────┬──────────────────────────────┘
                       │ creates entities
┌──────────────────────▼──────────────────────────────┐
│              XenoUICacheMemory (DODDB)               │
│   7 parallel XenoSlabs in native memory              │
│   [Styles] [Transforms] [Visuals] [LayoutCache]     │
│   [EntityStates] [Texts] [Interactions]              │
└──────────────────────┬──────────────────────────────┘
                       │ reads/writes
┌──────────────────────▼──────────────────────────────┐
│                   XenoEngine                         │
│   LayoutSystem ──► RenderSystem ──► SKCanvas         │
│   InputSystem ──► Hit test + callbacks               │
└──────────────────────┬──────────────────────────────┘
                       │ SkiaSharp
┌──────────────────────▼──────────────────────────────┐
│              Platform (Android / iOS)                 │
│   XenoView: density, touch events, paint surface     │
└─────────────────────────────────────────────────────┘
```

---

## Technical Documentation

| Document | Description |
|---|---|
| [Architecture Deep Dive](docs/architecture.md) | ECS internals, slab allocator, dirty flags, layout algorithm, render pipeline |
| [SDK & Project Setup](docs/sdk-and-project-setup.md) | Build pipeline, Sdk.props/targets, configuration, how to run |
| [App Lifecycle & Navigation](docs/app-lifecycle.md) | Boot sequence, page lifecycle, navigation stack, state management, platform integration |

---

## Current Status

| Feature | Status |
|---|---|
| ECS engine + slab allocator | ✅ Complete |
| Fluent Compose API | ✅ Complete |
| Flexbox-style layout (Measure + Arrange) | ✅ Complete |
| SkiaSharp rendering | ✅ Complete |
| Text rendering + measurement | ✅ Complete |
| Touch/click input | ✅ Complete |
| Multi-page navigation | ✅ Complete |
| SDK build system (auto manifests, entry points) | ✅ Complete |
| Android support | ✅ Complete |
| iOS support | ✅ Complete |
| Dirty flag optimization | ✅ Complete |
| State management hooks (`useState<T>`) | 🔲 Planned |
| Standard widget library | 🔲 Planned |
| Animation system | 🔲 Planned |
| Scrolling containers | 🔲 Planned |
| Image rendering | 🔲 Planned |

---

## License

XenoUI is licensed under the **Boost Software License - Version 1.0**. See [LICENSE.txt](LICENSE.txt) for details.
