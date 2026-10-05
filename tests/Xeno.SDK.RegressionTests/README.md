# Xeno.SDK — tests de package

[Guide SDK](../../docs/xeno-sdk.md)

Ces fixtures sont copiées hors du dépôt par `tools/Test-XenoSdk.ps1` ; elles ne sont pas construites comme des projets internes de la solution. Cela évite un faux succès causé par les `Directory.Build.props`, imports et références source du checkout.

```powershell
./tools/Pack-XenoSdk.ps1
./tools/Test-XenoSdk.ps1
```

Le test vérifie les références NuGet, le design-time, les overrides natifs, la désactivation des usings/assets/entrées natives, les manifests personnalisés inchangés et la fusion des permissions. Il compile ensuite un APK Android. iOS est évalué et son plist est généré, mais ce n'est pas un test de compilation/signature/exécution iOS.

`-SkipAndroidBuild` permet d'exécuter seulement les contrats MSBuild. `-SkipIos` réduit le périmètre aux contrats Android. Les dossiers temporaires de consommation et de cache sont conservés pour diagnostic ; leur chemin apparaît dans le rapport ignoré par Git `artifacts/xeno-sdk-verification.json`.
