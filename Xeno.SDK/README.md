# Xeno.SDK

MSBuild SDK for XenoUI Android and iOS applications. It imports Microsoft.NET.Sdk,
references the matching runtime packages, supplies native entry points and embeds assets.

```xml
<Project Sdk="Xeno.SDK/0.1.0-preview.6">
  <PropertyGroup>
    <TargetFramework>net10.0-android</TargetFramework>
    <XenoAppId>com.example.app</XenoAppId>
    <XenoAppName>My App</XenoAppName>
  </PropertyGroup>
</Project>
```

Requires .NET 10 and the corresponding Android/iOS workload. Building and signing an
iOS application requires macOS/Xcode. Start a new app with the templates:

```
dotnet new install XenoUI.Templates
dotnet new xenoui -n MyApp
```

See the [SDK guide](https://github.com/Eel2000/XenoUI/blob/master/docs/xeno-sdk.md) and the
[Visual Studio guide](https://github.com/Eel2000/XenoUI/blob/master/docs/visual-studio.md).
