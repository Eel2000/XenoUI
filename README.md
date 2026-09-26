# XenoUI

> A zero-GC, cross-platform UI framework for .NET — powered by an Entity-Component-System engine and SkiaSharp rendering.

## What Is XenoUI?

XenoUI is a **from-scratch UI framework** that renders directly to an OpenGL/Metal surface via [SkiaSharp](https://github.com/mono/SkiaSharp). It uses no platform UI controls — every pixel is drawn by XenoUI's own layout and render pipeline.

The framework is built on three principles:

1. **Zero GC pressure** — All UI data lives in native memory via slab allocators (`NativeMemory.Alloc`). No heap allocations on the hot path.
2. **Declarative + Immediate rebuild** — UI is declared as a tree of structs. On state change, the entire tree is reconstructed (not diffed) using reused memory buffers.
3. **ECS architecture** — UI elements are integer entity IDs. Components (Style, Transform, Visual, Text, Image, Interaction) are stored in parallel arrays. Systems (Layout, Render, Input) operate on those arrays.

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
    private readonly State<int> _count = Hooks.UseState(0);

    public override XenoComponent Body() =>
        Column(
            Text($"Count: {_count}")
                .FontSize(32)
                .TextColor(0xFFFFFFFF),
            Button("Increment", () => { _count.Value++; })
                .Background(0xFF4CAF50)
                .CornerRadius(12)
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
| `ZStack(...)` | Z-axis stacking container (overlays, badges, backgrounds) |
| `Box(w, h)` | Colored rectangle (leaf or container) |
| `Text("...", fontSize)` | Text display (auto-sized) |
| `Text(state)` | Reactive text — auto-updates when `State<T>` changes |
| `Image("asset")` | Embedded image display (auto-sized to natural dimensions) |
| `Icon(Icons.Home)` | Font icon glyph (Material Icons built-in) |
| `Spacer()` | Flexible space (FlexGrow=1) |
| `LazyColumn(scroll, count, height, builder)` | Scrollable vertical list |
| `LazyRow(scroll, count, width, builder)` | Scrollable horizontal list |

### Modifiers (Fluent Chaining)

```csharp
Box(200, 100)
    .Background(0xFF2196F3)       // ARGB color
    .CornerRadius(16)             // Rounded corners
    .Padding(12)                  // Inner spacing (all sides)
    .Margin(8)                    // Outer spacing (all sides)
    .FlexGrow(1)                  // Consume remaining space
    .Elevation(4)                 // Material drop shadow
    .Clickable(() => DoSomething()) // Tap handler
```

**Layout modifiers**: `.Padding()`, `.Margin()`, `.Width()`, `.Height()`, `.Size()`, `.FlexGrow()`, `.Gap()`, `.MainAxis()`, `.CrossAxis()`, `.AlignSelf()`, `.CenterContent()`

**Visual modifiers**: `.Background()`, `.CornerRadius()`, `.Elevation()`, `.Shadow()`

**Text modifiers**: `.TextColor()`, `.FontSize()`, `.FontFamily()`, `.TextAlign()`

**Image modifiers**: `.ScaleMode()`

**Interaction**: `.Clickable(Action)`, `.Scrollable(ScrollState)`

### Reactive State Management

XenoUI provides fine-grained reactivity inspired by React's `useState` and SolidJS Signals:

```csharp
// Create a reactive state variable
private readonly State<int> _count = Hooks.UseState(0);

public override XenoComponent Body() =>
    Column(
        // Reactive interpolated string — auto-updates without Rebuild()
        Text($"Count: {_count}").FontSize(24),

        // Direct state binding — also auto-updates
        Text(_count).FontSize(32),

        Button("Increment", () => _count.Value++)
    );
```

When a `State<T>.Value` changes, only the bound components are remeasured and redrawn — no tree rebuild required.

### Scrollable Containers

```csharp
private readonly ScrollState _scroll = new();

public override XenoComponent Body() =>
    LazyColumn(_scroll, items.Length, 48f, i =>
        Text(items[i], 16).Padding(12)
    );
```

Features: momentum scrolling, overscroll bounce, velocity tracking (exponentially-weighted ring buffer), viewport clipping for hit-testing, and persistent scroll state across rebuilds.

Any container can also be made scrollable with the `.Scrollable()` modifier:

```csharp
Column(
    Text("Item 1"), Text("Item 2"), Text("Item 3")
).Height(200).Scrollable(_scroll)
```

### Images & Icons

```csharp
// Embedded images — place in Assets/Images/, reference by short name
Image("avatar")
    .Size(80, 80)
    .CornerRadius(40)     // circular
    .Elevation(4)         // drop shadow

// Font icons — Material Icons built-in, extensible
Icon(Icons.Home).TextColor(0xFFFFFFFF)
Icon(Icons.Settings, 32)
Icon("\uE88A", "MaterialIcons-Regular", 24)  // raw unicode
```

Custom icon fonts: drop a `.ttf` in `Assets/Fonts/` and create your own constants.

### Standard Library Widgets

```csharp
// Button with automatic press feedback and default styling
Button("Save", () => Save())
    .Background(0xFF4CAF50)    // override default color
    .CornerRadius(16)          // override default radius
    .Padding(24, 16)           // override default padding
    .Elevation(8)              // floating button shadow
```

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
│   │   ├── XenoApp.cs            # Base app class — lifecycle, navigation, back stack
│   │   ├── XenoPage.cs           # Base page class — stateful, self-contained
│   │   ├── XenoAppDiscovery.cs   # Assembly reflection to find app subclass
│   │   ├── Compose.cs            # Static factory (Column, Row, ZStack, Box, Text,
│   │   │                         #   Image, Icon, Spacer, LazyColumn, LazyRow)
│   │   ├── ScrollState.cs        # Scroll offset, velocity, overscroll, virtualization
│   │   └── Widgets/
│   │       └── XenoComponent.cs  # 8-byte struct handle + fluent modifiers
│   ├── Components/               # ECS data structs
│   │   ├── Primary/              # StyleComponent, TransformComponent, VisualComponent,
│   │   │                         # EntityState, LayoutCache, TextComponent,
│   │   │                         # InteractionComponent, ImageComponent
│   │   └── Enums/                # LayoutDirection, MainAxisAlignment, CrossAxisAlignment,
│   │                             # LayoutDirtyFlags, TextAlignment, ImageScaleMode
│   ├── Doddb/                    # Data-Oriented Database
│   │   └── XenoUICacheMemory.cs  # Parallel XenoSlabs + hierarchy map + ImageTable
│   │                             # + FontTable + ScrollTable
│   ├── Hooks/                    # Reactive state management
│   │   ├── Hooks.cs              # UseState<T> factory
│   │   ├── State.cs              # Reactive container with OnChanged event
│   │   └── ReactiveString.cs     # Interpolated string handler tracking State<T>
│   ├── Memory/                   # Memory management
│   │   ├── XenoSlab.cs           # Unsafe slab allocator (NativeMemory) — bounds-checked
│   │   ├── StringTable.cs        # Managed string storage
│   │   ├── CallbackTable.cs      # Managed Action storage
│   │   ├── ImageTable.cs         # SKImage cache (decoded once, zero per-frame cost)
│   │   └── FontTable.cs          # SKTypeface cache (loaded once at startup)
│   └── Pillars/                  # Engine systems
│       ├── XenoEngine.cs         # Orchestrator — frame loop, dirty tracking,
│       │                         # thread-safe tree mutations (SynchronizeTree)
│       ├── LayoutSystem.cs       # Two-pass layout (Measure + Arrange)
│       ├── RenderSystem.cs       # SkiaSharp rendering — depth-first Z-order,
│       │                         # elevation shadows, scroll translation
│       ├── InputSystem.cs        # Hit testing + press feedback + scroll gestures
│       │                         # (momentum, overscroll bounce, viewport clipping)
│       └── AssetLoader.cs        # Embedded resource loader for images & fonts
│
├── XenoUI.Android/               # Android platform bridge
│   └── Xeno/XenoView.cs          # SKGLSurfaceView — touch, density, paint loop
│
├── XenoUI.Ios/                   # iOS platform bridge
│   └── Xeno/XenoView.cs          # UIViewController + SKGLView — touch, density, paint
│
├── XenoUI.StandardLibrary/       # Pre-built widgets & icons
│   ├── Controls/                 # Button (ZStack-based with press feedback)
│   └── Icons/                    # Material Icons constants (70+ glyphs)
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
├── tests/
│   └── XenoUI.Core.RegressionTests/  # Executable regression suite
│
└── docs/                         # Technical documentation
    ├── architecture.md           # Engine internals, ECS, memory, dirty flags
    ├── sdk-and-project-setup.md  # Build pipeline, SDK system, configuration
    ├── app-lifecycle.md          # Boot sequence, navigation, state, platform integration
    └── v1-roadmap-and-architecture.md  # V1 roadmap, milestones, API decisions
```

---

## Architecture at a Glance

```
┌─────────────────────────────────────────────────────┐
│                   Your App Code                      │
│   XenoApp → XenoPage → Body() → Compose.Column()   │
│   Hooks.UseState<T>() → State<T> → ReactiveString   │
└──────────────────────┬──────────────────────────────┘
                       │ creates entities
┌──────────────────────▼──────────────────────────────┐
│              XenoUICacheMemory (DODDB)               │
│   Parallel XenoSlabs in native memory                │
│   [Styles] [Transforms] [Visuals] [LayoutCache]     │
│   [EntityStates] [Texts] [Interactions] [Images]     │
│   + StringTable, CallbackTable, ImageTable, FontTable│
│   + ScrollTable                                      │
└──────────────────────┬──────────────────────────────┘
                       │ reads/writes (thread-safe)
┌──────────────────────▼──────────────────────────────┐
│                   XenoEngine                         │
│   SynchronizeTree() ──► atomic mutations             │
│   LayoutSystem ──► RenderSystem ──► SKCanvas         │
│   InputSystem ──► Hit test + scroll + callbacks      │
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
| [V1 Roadmap & Architecture](docs/v1-roadmap-and-architecture.md) | V1 milestones, API decisions, test strategy, versioning plan |

---

## Current Status

| Feature | Status |
|---|---|
| ECS engine + slab allocator (bounds-checked) | ✅ Complete |
| Fluent Compose API | ✅ Complete |
| Flexbox-style layout (Measure + Arrange) | ✅ Complete |
| SkiaSharp rendering (depth-first Z-order) | ✅ Complete |
| Text rendering + measurement | ✅ Complete |
| Touch/click input + pointer cancellation | ✅ Complete |
| Multi-page navigation (`Navigate`, `GoBack`, `TryGoBack`) | ✅ Complete |
| SDK build system (auto manifests, entry points) | ✅ Complete |
| Android support | ✅ Complete |
| iOS support | ✅ Complete |
| Dirty flag optimization | ✅ Complete |
| ZStack (overlays, badges, backgrounds) | ✅ Complete |
| Reactive state management (`UseState<T>`, `State<T>`, `ReactiveString`) | ✅ Complete |
| Scrolling containers (LazyColumn, LazyRow, `.Scrollable()`) | ✅ Complete |
| Momentum scrolling + overscroll bounce | ✅ Complete |
| Image rendering + embedded asset loading | ✅ Complete |
| Font icon support (Material Icons, custom fonts) | ✅ Complete |
| Elevation & shadow system | ✅ Complete |
| Text alignment | ✅ Complete |
| Standard library: Button widget | ✅ Complete |
| Thread-safe tree mutations (`SynchronizeTree`) | ✅ Complete |
| Regression test suite | ✅ Complete |
| Animation system | 🔲 Planned |
| Text input (IME, keyboard) | 🔲 Planned |
| Accessibility (TalkBack, VoiceOver) | 🔲 Planned |
| Item recycling for virtualized lists | 🔲 Planned |

---

## License

XenoUI is licensed under the **Boost Software License - Version 1.0**. See [LICENSE.txt](LICENSE.txt) for details.
