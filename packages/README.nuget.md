# XenoUI

XenoUI is a cross-platform UI framework for .NET 10. You write the interface as declarative
C#. XenoUI lays it out with its own engine and draws it with SkiaSharp on Android and iOS.
Keyboard, IME and clipboard stay native and are reached through a typed bridge called `NativeTunnel`.

> **Pre-V1 preview.** The API, SDK and tooling may still change.

## Get started

```
dotnet new install XenoUI.Templates
dotnet new xenoui -n MyApp
dotnet build MyApp -f net10.0-android
```

An application is an SDK-style project. The runtime packages below are referenced for you:

```xml
<Project Sdk="Xeno.SDK/0.1.0-preview.6">
  <PropertyGroup>
    <TargetFramework>net10.0-android</TargetFramework>
    <XenoAppId>com.example.myapp</XenoAppId>
  </PropertyGroup>
</Project>
```

```csharp
public sealed class HomePage : XenoPage
{
    private readonly State<int> _count = UseState(0);

    public override XenoComponent Body() =>
        Column(
            Text($"Count: {_count}", 28),
            Button("Increment", () => _count.Value++).Background(0xFF6D28D9).CornerRadius(14))
        .Gap(16).Padding(24);
}
```

## Packages

| Package | Role |
|---|---|
| `Xeno.SDK` | MSBuild SDK: references the runtime, generates entry points, embeds assets |
| `XenoUI.Core` | Composition, layout, rendering, state, navigation, `[Preview]` |
| `XenoUI.StandardLibrary` | Standard controls, overlays (Snackbar, Alert, Dialog, Popup, BottomSheet) and the scaffold TopBar |
| `XenoUI.Platforms` | Native Android and iOS hosts, one multi-targeted package (NuGet picks the app's platform) |
| `XenoUI.Media`, `XenoUI.Media.Android` | Media controller and Android playback (`<XenoEnableMedia>true</XenoEnableMedia>`) |
| `XenoUI.Templates` | `dotnet new` / Visual Studio templates: app, page, component |
| `XenoUI.Tooling` | `xeno` .NET tool: list Android devices, build, install and launch |

Documentation and source: <https://github.com/Eel2000/XenoUI>
