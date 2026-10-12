# Xeno.SDK

MSBuild SDK for XenoUI Android and iOS applications. It imports Microsoft.NET.Sdk,
references the matching runtime packages, supplies native entry points and embeds assets.

```xml
<Project Sdk="Xeno.SDK/0.1.0-preview.3">
  <PropertyGroup>
    <TargetFramework>net10.0-android</TargetFramework>
    <XenoAppId>com.example.app</XenoAppId>
    <XenoAppName>My App</XenoAppName>
  </PropertyGroup>
</Project>
```

Requires .NET 10 and the corresponding Android/iOS workload. Building and signing an
iOS application requires macOS/Xcode. Preview packages are currently produced locally;
they are not published to nuget.org.

See the [SDK guide](https://github.com/Eel2000/XenoUI/blob/codex/xeno-sdk/docs/xeno-sdk.md).
