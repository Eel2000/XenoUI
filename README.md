# XenoUI — native runtime (experimental branch)

> **Branch `experimental/native-runtime`.** Exploration: the XenoUI DSL is translated into **real native
> controls** (.NET for Android and UIKit) instead of being drawn with SkiaSharp. The drawn XenoUI (ECS/DOD,
> layout engine, Skia) stays on `master`. Design: [docs/experimental/native-runtime.md](docs/experimental/native-runtime.md).

## What is in the repository

| Project | Role |
|---|---|
| `XenoUI.Native` | Portable core (`net11.0`): DSL (`Column`, `Row`, `Text`, `Button`, `TextField`, `Show`, `ForEach`, `LazyColumn`…), fine-grained reactive state (`State<T>`, effects, owners), keyed reconciler, `XenoApp` / `XenoPage`. No platform reference. |
| `XenoUI.Native.Platforms` | Backends: `AndroidHost` (Android views created in code, `LinearLayout`, `ListView`, page stack in an Activity) and `IosHost` (`UILabel`, `UIStackView`, `UITableView`, `UINavigationController`, scenes). |
| `samples/NativeSample` | Sample: counter and list (virtualized `LazyColumn` or keyed `ForEach`). |
| `tests/XenoUI.Native.RegressionTests` | Core tests on an in-memory backend (reactivity, `Show`, keyed diff, recycled list, navigation). |
| `XenoUI.Tooling` | The `xeno` tool (Android devices, build + install + launch). |

Removed on this branch because they belong to the drawn engine: `XenoUI.Core`, `XenoUI.StandardLibrary`,
`XenoUI.Platforms`, `XenoUI.Media*`, the old `SampleApp`, the Skia previews (Visual Studio, VS Code),
`Xeno.SDK`, the templates and the pack scripts. They will come back, adapted, in feature branches.

## Try it

Prerequisites: .NET 11 SDK, Android workload (plus the iOS workload and Xcode on a Mac for iOS).

```powershell
# Core tests (no device needed)
dotnet run --project tests/XenoUI.Native.RegressionTests

# Android: build, then install and launch with xeno
dotnet build samples/NativeSample -f net11.0-android -p:XenoSkipIos=true
dotnet run --project XenoUI.Tooling -- devices
dotnet run --project XenoUI.Tooling -- run --project samples/NativeSample/NativeSample.csproj --device <id>

# iOS (Mac)
dotnet build samples/NativeSample -f net11.0-ios -t:Run
```

`XenoSkipIos=true` avoids requiring the iOS workload on a machine that does not have it. `xeno run` does not
forward MSBuild properties, so set it as an environment variable instead (`$env:XenoSkipIos = "true"` in
PowerShell): MSBuild reads environment variables as properties.

## The DSL, unchanged in spirit

```csharp
public sealed class CounterPage : XenoPage
{
    private readonly State<int> _count = UseState(0);

    public override XenoComponent Body() =>
        Column(
            Text($"Count: {_count}", 28),
            Button("+", () => _count.Value++),
            Button("Reset", () => _count.Value = 0).Visible(() => _count.Value != 0),
            Show(() => _count.Value >= 10, () => Text("Well done!"))
        ).Gap(16).Padding(24);
}
```

`Body()` runs **once**. Each `State` is bound directly to the native properties that read it: changing
`_count` updates the text of the `TextView` / `UILabel` and the button's visibility, with no virtual tree and
no diff. Only structure (`Show`, `ForEach`) uses a diff, which is limited and keyed.

Runtime working branch: `experimental/feat/native-runtime-core`.
