# XenoUI — runtime natif (branche expérimentale)

> **Branche `experimental/native-runtime`.** Exploration : le DSL XenoUI est traduit en **vrais contrôles
> natifs** (.NET for Android et UIKit) au lieu d'être dessiné avec SkiaSharp. Le XenoUI dessiné (ECS/DOD,
> moteur de layout, Skia) reste sur `master`. Conception : [docs/experimental/native-runtime.md](docs/experimental/native-runtime.md).

## Ce qui est dans le dépôt

| Projet | Rôle |
|---|---|
| `XenoUI.Native` | Cœur portable (`net11.0`) : DSL (`Column`, `Row`, `Text`, `Button`, `TextField`, `Show`, `ForEach`, `LazyColumn`…), état réactif fin (`State<T>`, effets, owners), réconciliateur à clés, `XenoApp` / `XenoPage`. Aucune référence plateforme. |
| `XenoUI.Native.Platforms` | Backends : `AndroidHost` (vues Android créées en code, `LinearLayout`, `ListView`, pile de pages dans une Activity) et `IosHost` (`UILabel`, `UIStackView`, `UITableView`, `UINavigationController`, scènes). |
| `samples/NativeSample` | Exemple : compteur et liste (LazyColumn virtualisée ou ForEach à clés). |
| `tests/XenoUI.Native.RegressionTests` | Tests du cœur sur un backend en mémoire (réactivité, Show, diff à clés, liste recyclée, navigation). |
| `XenoUI.Tooling` | Outil `xeno` (appareils Android, build + installation + lancement). |

Retirés sur cette branche, car liés au moteur dessiné : `XenoUI.Core`, `XenoUI.StandardLibrary`,
`XenoUI.Platforms`, `XenoUI.Media*`, l'ancien `SampleApp`, les aperçus Skia (Visual Studio, VS Code),
`Xeno.SDK`, les templates et les scripts de pack. Ils reviendront, adaptés, dans des branches de feature.

## Essayer

Prérequis : SDK .NET 11, workload Android (et iOS + Xcode sur Mac pour iOS).

```powershell
# Tests du cœur (aucun appareil nécessaire)
dotnet run --project tests/XenoUI.Native.RegressionTests

# Android : build, puis installation et lancement avec xeno
dotnet build samples/NativeSample -f net11.0-android -p:XenoSkipIos=true
dotnet run --project XenoUI.Tooling -- devices
dotnet run --project XenoUI.Tooling -- run --project samples/NativeSample/NativeSample.csproj --device <id>

# iOS (Mac)
dotnet build samples/NativeSample -f net11.0-ios -t:Run
```

`XenoSkipIos=true` évite d'exiger le workload iOS sur une machine sans ce workload. Pour `xeno run`, qui ne
transmet pas de propriété MSBuild, définissez-la en variable d'environnement (`$env:XenoSkipIos = "true"`
sous PowerShell) : MSBuild lit les variables d'environnement comme des propriétés.

## Le DSL, inchangé dans l'esprit

```csharp
public sealed class CounterPage : XenoPage
{
    private readonly State<int> _count = UseState(0);

    public override XenoComponent Body() =>
        Column(
            Text($"Compteur : {_count}", 28),
            Button("+", () => _count.Value++),
            Button("Réinitialiser", () => _count.Value = 0).Visible(() => _count.Value != 0),
            Show(() => _count.Value >= 10, () => Text("Bravo !"))
        ).Gap(16).Padding(24);
}
```

`Body()` s'exécute **une fois**. Chaque `State` est lié directement aux propriétés natives qui le lisent :
changer `_count` met à jour le texte du `TextView` / `UILabel` et la visibilité du bouton, sans arbre virtuel
ni diff. Seules les structures (`Show`, `ForEach`) utilisent un diff, limité et à clés.

Branche de travail du runtime : `experimental/feat/native-runtime-core`.
