# SDK, plateformes, appareils et IDE

[Architecture](README.md) · [Runtime](runtime.md) · [Texte et NativeTunnel](text-input-and-native.md) · [Décisions V1](decisions-v1.md)

## 1. Trois couches, trois responsabilités

```mermaid
flowchart LR
    IDE[Visual Studio / VS Code]
    CLI[XenoUI.Tooling - xeno]
    MSBuild[MSBuild + Sdk.props/targets]
    App[Application compilée]
    Host[Hôte XenoUI.Android / XenoUI.Ios]
    Tunnel[NativeTunnel runtime]
    OS[OS / appareil]

    IDE --> CLI
    IDE --> MSBuild
    CLI --> MSBuild
    CLI --> OS
    MSBuild --> App
    App --> Host --> Tunnel --> OS
```

- **SDK/MSBuild** transforme le projet source en application plateforme.
- **Tooling/IDE** découvre une cible, choisit une configuration, déclenche le build et déploie.
- **NativeTunnel** existe dans le processus de l’application pour appeler des capacités OS.

Le CLI ne doit pas être référencé par l’app. NativeTunnel ne doit pas exécuter `adb`. L’extension IDE ne doit pas réimplémenter la détection d’ABI ou la recherche d’APK.

## 2. Évaluation MSBuild actuelle

Le projet consommateur est un `Microsoft.NET.Sdk` classique qui importe des fichiers locaux :

1. `Sdk.props` avant les propriétés du consommateur ;
2. propriétés et TFM de l’application ;
3. `Sdk.targets` après les propriétés.

### `Sdk.props`

- active nullable, implicit usings et langage latest ;
- marque `XenoUIProject` et la capacité IDE `XenoUI` ;
- définit `OutputType=Exe` par défaut ;
- référence Core, StandardLibrary et l’hôte correspondant au TFM ;
- injecte les using globaux/factories ;
- définit identifiant, nom et minimums OS par défaut ;
- collecte `Assets/**/*` comme `XenoAsset` ;
- fournit le manifest Android par défaut pour l’évaluation design-time.

### `Sdk.targets`

- fixe tardivement `ApplicationId` et les minimums OS ;
- marque Android comme application ;
- injecte `MainActivity.cs` ou `Main.cs` ;
- fournit `Info.plist` iOS si absent ;
- transforme `XenoAsset` en `EmbeddedResource` sous `XenoAsset/` ;
- invoque la build task de manifests pour iOS.

### Incohérences actuelles

- `XenoSdkTasksPath` vise le dossier `bin/Debug` du dépôt : impossible pour un package propre.
- le target iOS peut écrire `Info.plist` dans le projet consommateur.
- `GenerateManifests` produit des artefacts intermédiaires Android/iOS alors que seul le chemin iOS est appelé et que le plist généré n’est pas clairement la source finale.
- l’import local n’est pas une expérience `Project Sdk="XenoUI.Sdk/..."` distribuable.

Avant V1, les props/targets/tasks doivent être packagés ensemble, versionnés et testés dans un projet consommateur hors dépôt.

## 3. Hôte Android

Le SDK lie le `MainActivity` par défaut. L’hôte :

- crée la surface et `XenoEngine` ;
- enregistre les capacités IME/clipboard ;
- instancie l’`App` consommatrice ;
- convertit taille/densité et événements tactiles ;
- invalide les frames tant que scrolling/caret nécessitent une animation ;
- configure `AdjustResize` ;
- raccorde le retour natif à `TryGoBack`.

Retour :

- Android 7–12 : `OnBackPressed` ;
- Android 13+ : `OnBackInvokedDispatcher`, callback actif uniquement si `CanGoBack` ;
- racine : délégation au comportement OS.

Le Debug conserve le mécanisme de fast deployment standard du workload. Ne forcez pas `EmbedAssembliesIntoApk=true` sans raison de packaging Release.

## 4. Hôte iOS

Le SDK lie le point d’entrée iOS et l’hôte initialise surface, engine et capacités UIKit. La saisie repose sur un `UITextView` caché.

Contraintes :

- compilation/runtime sur macOS avec Xcode ;
- signature/provisioning Apple pour appareils ;
- `Info.plist` actuellement fourni/copié par le SDK si absent ;
- pas de provider `xeno devices/run` iOS ;
- pas encore d’intégration navigation controller/interactive back équivalente à Android.

L’architecture doit rester prête pour SceneDelegate/multi-window, mais `Compose.Engine` statique constitue aujourd’hui un obstacle au multi-engine simultané.

## 5. CLI `xeno`

`XenoUI.Tooling` est un .NET tool packable (`ToolCommandName=xeno`), mais non publié. Commandes :

```text
xeno devices [--json] [--watch]
xeno run --project <path> --device <id>
         [--framework net10.0-android]
         [--configuration Debug]
         [--no-build]
```

### Discovery Android

`AndroidDeviceProvider` localise `adb`, lit les cibles et enrichit chaque entrée : ID, nom, émulateur/physique, état, API et ABIs. États modélisés : online, offline, unauthorized, bootloader, recovery, unknown.

`--watch` sonde chaque seconde et n’émet que si le JSON logique change. `--json` est le contrat machine utilisé par l’extension ; toute évolution doit être versionnée ou rétrocompatible.

### Run Android

```mermaid
sequenceDiagram
    participant User as Utilisateur/IDE
    participant CLI as xeno
    participant ADB as adb/provider
    participant Build as dotnet build/MSBuild
    participant Device as Appareil Android

    User->>CLI: run --project --device
    CLI->>ADB: devices + API/ABI/state
    ADB-->>CLI: cible online arm64-v8a
    CLI->>Build: build -f TFM -c Config -p:RuntimeIdentifier=android-arm64
    CLI->>Build: getProperty ApplicationId
    CLI->>CLI: localiser *-Signed.apk
    CLI->>Device: adb install -r -t
    CLI->>Device: lancer package launcher
```

Échecs explicites : cible absente/non online, ABI inconnue, build non nul, `ApplicationId` vide, APK signé absent ou install/launch ADB échoué.

### Extensions nécessaires

- abstraction `IDeviceProvider` partagée et testable ;
- provider iOS (simulateurs et appareils via outils Apple) ;
- annulation/process timeout structurés ;
- logs/deploy/debug distincts ;
- découverte de projets/configurations multi-target ;
- contrat JSON versionné ;
- package global/local tool et auto-resolution de version.

## 6. Visual Studio

Visual Studio s’appuie d’abord sur MSBuild et les workloads standard. XenoUI expose :

- `ProjectCapability Include="XenoUI"` ;
- cible Android reconnue et `AndroidApplication=true` ;
- projet `SampleApp` marqué `<Deploy />` dans `XenoUI.slnx`.

Il n’existe pas encore d’extension Visual Studio XenoUI dédiée. La liste d’appareils affichée provient donc des outils Android/.NET de Visual Studio, pas directement de `XenoUI.Tooling`.

Conséquence : un appareil visible par `xeno devices` valide ADB, mais pas automatiquement l’état du sélecteur Visual Studio. Le diagnostic doit comparer SDK Android, workload, TFM actif, projet de démarrage et évaluation MSBuild.

## 7. VS Code

`tools/vscode-xenoui` fournit une extension légère :

- activation uniquement dans un workspace XenoUI Android ;
- status bar cible ;
- refresh périodique ;
- Quick Pick de sélection ;
- commande run déléguée au CLI.

Dans le monorepo, l’extension peut utiliser :

```text
dotnet run --project XenoUI.Tooling/XenoUI.Tooling.csproj -- ...
```

Dans un projet consommateur, elle résout `xenoui.cliPath` ou `xeno` dans le `PATH`. L’extension doit traiter stdout JSON comme donnée non fiable : erreur de parsing, version incompatible et process interrompu doivent produire un message actionnable.

La fréquence de refresh ne doit pas créer plusieurs processus concurrents ni monopoliser ADB. Une future version devrait utiliser `xeno devices --watch` avec un process long-lived correctement arrêté à la désactivation.

## 8. Assets et manifests

MSBuild embarque chaque `XenoAsset` avec un nom logique stable. Le runtime charge depuis les assemblies, puis met images/polices en cache.

Le pipeline manifeste doit converger avant V1 vers :

- sources du consommateur jamais modifiées par un build ;
- génération entièrement sous `obj/` ;
- merge de permissions/capacités déterministe ;
- inputs/outputs MSBuild déclarés pour incrémentalité ;
- diagnostics avec fichier/propriété responsable ;
- tests de package sur Windows/macOS.

## 9. Matrice de responsabilités de test

| Couche | Tests automatiques | Validation intégration |
|---|---|---|
| Core | exécutable de régression | sample frame/input |
| Android host | compilation + tests contractuels | téléphone arm64 + émulateur x64 |
| iOS host | compilation macOS | simulateur + appareil selon capacité |
| BuildTasks/SDK | projets fixture, propriétés/outputs | projet externe packagé |
| Tooling | parsing/command tests | ADB réel, états offline/unauthorized |
| VS Code | tests TypeScript/command mocking | Extension Host + appareil |
| Visual Studio | évaluation solution/projet | sélecteur cible + F5/deploy |

## 10. Sécurité et fiabilité

- Ne jamais concaténer une commande shell avec les valeurs projet/appareil ; utiliser `ArgumentList`.
- Valider que le projet et l’APK résolus appartiennent au projet/configuration demandés.
- Ne pas journaliser secrets de signature, contenu de champs sécurisés ou tokens ADB/Apple.
- Fixer des timeouts et propager l’annulation aux processus enfants.
- Ne pas lancer automatiquement sur un appareil `unauthorized/offline`.
- Rendre toute opération destructive explicite ; `adb install -r` doit préserver les données tant que le package/signature le permet.

## 11. Contrat V1 visé

Une expérience installable cohérente devrait devenir :

```text
dotnet new install XenoUI.Templates::<version>
dotnet tool install --global XenoUI.Tooling --version <version>
dotnet new xenoui -n MyApp
xeno devices
xeno run --project MyApp/MyApp.csproj --device <id>
```

Ce bloc décrit la cible de design, pas des commandes disponibles aujourd’hui. La release doit publier SDK/runtime/tool/template avec une même version et une matrice de compatibilité explicite.
