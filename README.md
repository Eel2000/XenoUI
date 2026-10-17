# XenoUI

XenoUI est un framework UI multiplateforme expérimental pour .NET 10. Il compose une interface déclarative en C#, exécute son propre moteur de layout, puis dessine avec SkiaSharp sur Android et iOS. Les services qui doivent rester natifs — clavier, IME, presse-papiers et, à terme, autres capacités système — passent par un pont typé appelé `NativeTunnel`.

> **Statut : pré-V1.** Android est aujourd’hui le parcours le mieux validé. Le runtime iOS (rendu Metal, lecteur AVPlayer, pont IME) existe et tourne dans le Simulateur ; il n’a pas encore été validé sur appareil réel. L’API, le SDK et l’outillage peuvent encore changer avant V1.

## Démarrage rapide

### Créer une application

Prérequis : SDK .NET 10, workload Android et un Android SDK fonctionnel. Pour iOS, il faut également macOS et Xcode. Tant que les packages ne sont pas publiés sur nuget.org, ils se produisent depuis ce dépôt :

```powershell
./tools/Pack-XenoSdk.ps1 -IncludeMedia -IncludeVisualStudio
dotnet new install ./artifacts/packages/XenoUI.Templates.0.1.0-preview.5.nupkg
dotnet new xenoui -n MyApp --feed "$PWD/artifacts/packages"
dotnet build MyApp -f net10.0-android
```

Le SDK et les runtimes sont restaurés automatiquement. Installation complète — packages, SDK, outil `xeno`, previewer Visual Studio, mises à jour et dépannage : [guide d’installation](docs/installation.md).

### Lancer le SampleApp du dépôt

```powershell
dotnet workload install android
./tools/Pack-XenoSdk.ps1 -SkipIos
dotnet restore samples/SampleApp/SampleApp.csproj -p:TargetFramework=net10.0-android
dotnet build samples/SampleApp/SampleApp.csproj -f net10.0-android
dotnet run --project XenoUI.Tooling/XenoUI.Tooling.csproj -- devices
```

Puis lancez l’application sur l’identifiant retourné :

```powershell
dotnet run --project XenoUI.Tooling/XenoUI.Tooling.csproj -- run `
  --project samples/SampleApp/SampleApp.csproj `
  --device <device-id>
```

Sous Bash, remplacez les accents graves de continuation PowerShell par `\`.

## Première page

```csharp
public sealed class App : XenoApp
{
    public override void OnStart()
    {
        Page<HomePage>();
        Navigate<HomePage>();
    }
}

public sealed class HomePage : XenoPage
{
    private readonly State<int> _count = UseState(0);

    public override XenoComponent Body() =>
        Column(
            Text($"Compteur : {_count}", 28),
            Button("Incrémenter", () => _count.Value++)
                .Background(0xFF6D28D9)
                .CornerRadius(14)
                .Padding(18, 14)
        )
        .Gap(16)
        .Padding(24)
        .CrossAxis(CrossAxisAlignment.Stretch);
}
```

Le projet d’exemple complet se trouve dans [`samples/SampleApp`](samples/SampleApp). Il couvre layout, images, icônes, boutons, effets, navigation, scrolling, listes et saisie de texte.

## Documentation officielle

| Besoin | Document |
|---|---|
| Installer les packages, le SDK, l’outil `xeno` et le previewer Visual Studio | [Installation](docs/installation.md) |
| Choisir le bon document et connaître son statut | [Index de la documentation](docs/README.md) |
| Installer, créer, coder, lancer et diagnostiquer une application | [Guide développeur](docs/developer-guide.md) |
| Utiliser le SDK NuGet sans imports locaux | [Xeno.SDK](docs/xeno-sdk.md) |
| Créer un projet depuis Visual Studio et prévisualiser ses composants avec `[Preview]` | [Visual Studio](docs/visual-studio.md) |
| Tester des appels HTTP et des données distantes | [Démonstration API du SampleApp](docs/sample-api.md) |
| Configurer piles, transitions, navigation adaptative, FAB, action centrale et RTL | [Navigation et NavigationScaffold](docs/navigation-scaffold.md) |
| Résoudre un problème par symptôme | [Dépannage](docs/troubleshooting.md) |
| Comprendre le runtime et contribuer au framework | [Module d’architecture](docs/architecture/README.md) |
| Comprendre le pont natif et la saisie de texte | [Architecture NativeTunnel et texte](docs/architecture/text-input-and-native.md) |
| Comprendre le SDK, les IDE et les appareils | [Architecture tooling et plateformes](docs/architecture/tooling-and-platforms.md) |
| Voir les décisions, limites et priorités V1 | [Décisions et trajectoire V1](docs/architecture/decisions-v1.md) |
| Consulter les mesures et reproduire le benchmark sur téléphone | [Benchmark Samsung A15](docs/runtime-benchmark-a15.md) |

## Capacités actuelles

- composition déclarative : `Column`, `Row`, `Box`, `ZStack`, `Text`, `Image`, `Icon`, `Spacer` ;
- layout flex-like, alignement, espacement, centrage et tailles en unités logiques ;
- couleurs ARGB, coins arrondis, élévation, ombres et modes d’échelle d’image ;
- état réactif lié au texte et reconstruction explicite pour les changements structurels ;
- navigation par pile et capture du bouton Retour natif Android ;
- `NavigationScaffold` adaptatif avec BottomBar, Rail, Drawer permanent, FAB et une pile persistante par destination ;
- transitions de navigation compilées et personnalisables par opération, page ou paire de pages ;
- scrolling borné avec inertie, rebond élastique, clipping et état persistant ;
- `LazyColumn<T>` et `LazyRow<T>` virtualisées, avec mesure automatique des items et fenêtre bornée ;
- `TextField` et `TextArea` dessinés par XenoUI, alimentés par l’IME natif Android/iOS ;
- sélection, composition, emoji, Unicode, presse-papiers, undo/redo et masquage personnalisable ;
- découverte et lancement sur appareils Android avec `xeno` ;
- templates `dotnet new` (projet, page, composant) visibles dans Visual Studio ;
- aperçus `[Preview]` rendus dans Visual Studio pendant la frappe, sans build ni lancement de l’app, par un serveur de rendu isolé de l’IDE ;
- intégration Visual Studio par les capacités MSBuild et extension VS Code expérimentale.

## Limites à connaître

- la virtualisation conserve les items communs entre fenêtres par clé/index, mais la matérialisation des nouveaux items alloue encore ;
- une reconstruction structurelle remplace la scène active, sans diff keyed ; les transitions conservent temporairement deux scènes ECS ;
- le moteur de layout actuel est interne, pas Yoga ;
- `Xeno.SDK` et ses runtimes sont packagés en previews locales ; ils ne sont pas encore publiés comme distribution NuGet stable ;
- l’outillage `xeno` ne découvre et ne lance actuellement que les cibles Android ;
- l’accessibilité ne dispose pas encore d’un arbre sémantique complet ;
- le geste Retour iOS (balayage depuis le bord) suit le doigt puis valide ou annule au relâchement ; il n’est vérifié que dans le Simulateur, pas sur appareil réel ;
- les frames stabilisées des scénarios mesurés n’allouent aucun octet managé sur le thread testé ; cela ne garantit pas zéro allocation pendant tout scroll ou toute composition, ni les FPS sur mobile.

## Mesures de performance

Référence mobile du 5 octobre 2026 : Samsung A15 SM-A155F, Android 16, .NET 10.0.12, Release sans AOT/trimming. Sur la surface OpenGL 1080 × 2340, chaque scénario comporte 300 frames mesurées après 120 frames de warm-up. Les temps sont ceux de `Refresh` côté CPU, pas des timings GPU.

| Scénario | Temps p95 par opération | Allocation managée moyenne |
|---|---:|---:|
| Rendu stable, 100 textes | 1,626 ms | 0 octet |
| Transition à mi-parcours, deux scènes de 100 textes | 8,602 ms | 0 octet |
| Lazy 10 000 items, fenêtre immobile | 0,731 ms | 0 octet |
| Scroll progressif, 16 dp/frame, nouveaux textes | 0,920 ms | 80 octets |
| Scroll progressif, libellé préparé constant | 0,924 ms | 0 octet |
| Sauts alternés, libellé préparé constant | 1,836 ms | 0 octet |

Le journal Lazy et la police de mesure sont maintenant réutilisés. Le scroll à nouveaux textes passe de 146,67 à 80 B/frame ; les sauts CPU de 11 365,94 à 4 880,30 B/op, sans GC dans la nouvelle fenêtre mesurée. Le zéro-allocation du diagnostic à libellé constant ne garantit pas celui de builders arbitraires ; les sauts aléatoires CPU de ce diagnostic gardent 0,73 B/op inexpliqué. Le mode d’écran observé est 90 Hz ; les intervalles entre callbacks GL ne garantissent **pas** les FPS réellement présentés. Voir le [rapport A15, startup, limites et reproduction](docs/runtime-benchmark-a15.md). La [baseline PC](docs/runtime-benchmark.md) reste disponible à titre comparatif.

## Vérification du dépôt

Les tests sont des exécutables de régression, pas des projets xUnit :

```powershell
dotnet run --project tests/XenoUI.Core.RegressionTests/XenoUI.Core.RegressionTests.csproj
dotnet run --project tests/XenoUI.Tooling.RegressionTests/XenoUI.Tooling.RegressionTests.csproj
dotnet build samples/SampleApp/SampleApp.csproj -f net10.0-android
```

Pour contribuer, commencez par le [guide développeur](docs/developer-guide.md#17-contribuer-au-framework), puis consultez le [module d’architecture](docs/architecture/README.md).
