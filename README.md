# XenoUI

XenoUI est un framework UI multiplateforme expérimental pour .NET 10. Il compose une interface déclarative en C#, exécute son propre moteur de layout, puis dessine avec SkiaSharp sur Android et iOS. Les services qui doivent rester natifs — clavier, IME, presse-papiers et, à terme, autres capacités système — passent par un pont typé appelé `NativeTunnel`.

> **Statut : pré-V1.** Android est aujourd’hui le parcours le mieux validé. Le runtime iOS et son pont IME existent, mais leur validation complète exige macOS et Xcode. L’API, le SDK et l’outillage peuvent encore changer avant V1.

## Démarrage rapide

Prérequis : SDK .NET 10, workload Android et un Android SDK fonctionnel. Pour iOS, il faut également macOS et Xcode.

```powershell
dotnet workload install android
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
    private readonly XenoUI.Core.Hooks.State<int> _count = UseState(0);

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
| Choisir le bon document et connaître son statut | [Index de la documentation](docs/README.md) |
| Installer, créer, coder, lancer et diagnostiquer une application | [Guide développeur](docs/developer-guide.md) |
| Configurer piles, transitions, navigation adaptative et FAB | [Navigation et NavigationScaffold](docs/navigation-scaffold.md) |
| Résoudre un problème par symptôme | [Dépannage](docs/troubleshooting.md) |
| Comprendre le runtime et contribuer au framework | [Module d’architecture](docs/architecture/README.md) |
| Comprendre le pont natif et la saisie de texte | [Architecture NativeTunnel et texte](docs/architecture/text-input-and-native.md) |
| Comprendre le SDK, les IDE et les appareils | [Architecture tooling et plateformes](docs/architecture/tooling-and-platforms.md) |
| Voir les décisions, limites et priorités V1 | [Décisions et trajectoire V1](docs/architecture/decisions-v1.md) |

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
- intégration Visual Studio par les capacités MSBuild et extension VS Code expérimentale.

## Limites à connaître

- la virtualisation reconstruit actuellement la fenêtre d’overscan entière à son déplacement ; les clés conservent les mesures, mais pas encore les sous-arbres d’items ;
- une reconstruction structurelle remplace la scène active, sans diff keyed ; les transitions conservent temporairement deux scènes ECS ;
- le moteur de layout actuel est interne, pas Yoga ;
- le SDK est importé depuis ce dépôt et n’est pas encore distribué comme SDK/NuGet stable ;
- l’outillage `xeno` ne découvre et ne lance actuellement que les cibles Android ;
- l’accessibilité ne dispose pas encore d’un arbre sémantique complet ;
- le geste Retour iOS n’est pas intégré comme le bouton Retour Android ;
- les promesses de performance « zero-GC » ne sont pas encore garanties sur tout le chemin chaud et doivent être mesurées avant V1.

## Vérification du dépôt

Les tests sont des exécutables de régression, pas des projets xUnit :

```powershell
dotnet run --project tests/XenoUI.Core.RegressionTests/XenoUI.Core.RegressionTests.csproj
dotnet run --project tests/XenoUI.Tooling.RegressionTests/XenoUI.Tooling.RegressionTests.csproj
dotnet build samples/SampleApp/SampleApp.csproj -f net10.0-android
```

Pour contribuer, commencez par le [guide développeur](docs/developer-guide.md#17-contribuer-au-framework), puis consultez le [module d’architecture](docs/architecture/README.md).
