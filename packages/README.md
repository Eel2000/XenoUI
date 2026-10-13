# packages — release NuGet

Ce dossier reçoit les packages à publier sur nuget.org. Seuls ce fichier, `README.nuget.md` (page d'accueil NuGet des packages) et `icon.png` sont suivis par Git ; les `.nupkg` générés sont ignorés.

## Générer

Depuis la racine, sur un arbre de travail commité (Source Link enregistre le commit) :

```powershell
./tools/Pack-NuGet.ps1
```

Le script lit la version dans `Directory.Build.props` (`-Version` pour une autre), vide puis remplit `packages/<version>/` :

| Package | Contenu |
|---|---|
| `Xeno.SDK` | SDK MSBuild des applications |
| `XenoUI.Core`, `XenoUI.StandardLibrary` | Runtime portable |
| `XenoUI.Platforms` | Hôtes natifs Android et iOS, un seul package multi-cible (workloads Android et iOS requis pour packer) |
| `XenoUI.Media`, `XenoUI.Media.Android` | Média |
| `XenoUI.Templates` | Templates `dotnet new` / Visual Studio |
| `XenoUI.Tooling` | Outil .NET `xeno` |

Chaque `.nupkg` est accompagné de son `.snupkg` (symboles), et `SHA256SUMS` liste les empreintes. Avant de terminer, le script vérifie version, licence, icône, README, description, commit Source Link et que chaque dépendance XenoUI appartient à la même release ; au moindre écart il échoue.

`-AllowDirty` permet un essai sur un arbre non commité ; ne publiez pas ce résultat.

## Publier

Le script ne publie rien. Après relecture :

```powershell
dotnet nuget push "packages/<version>/*.nupkg" --api-key <NUGET_API_KEY> --source https://api.nuget.org/v3/index.json --skip-duplicate
```

Les `.snupkg` sont envoyés automatiquement avec leur `.nupkg`. Une version publiée sur nuget.org ne peut être ni remplacée ni supprimée (seulement masquée) : incrémentez `XenoPackageVersion` pour toute correction.

L'extension Visual Studio (`.vsix`) ne passe pas par NuGet : elle se publie sur le Visual Studio Marketplace (`./tools/Pack-XenoSdk.ps1 -IncludeVisualStudio`).
