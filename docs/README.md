# Documentation XenoUI

[Accueil du dépôt](../README.md) · [Guide développeur](developer-guide.md) · [Dépannage](troubleshooting.md) · [Architecture](architecture/README.md)

Cet index est le point d’entrée officiel de la documentation du dépôt. Il distingue les documents de référence actuels des notes historiques afin d’éviter qu’un ancien plan soit pris pour le comportement du code.

## Sur cette branche : .NET 11 et CoreCLR

- `Xeno.SDK` et toutes les bibliothèques ciblent `net11.0` / `net11.0-android` / `net11.0-ios`.
- Les applications Android s’exécutent sur **CoreCLR** (`UseMonoRuntime=false`, retour à Mono possible avec
  `UseMonoRuntime=true`). Prérequis : SDK .NET 11, workload Android 37, plateforme Android API 37. Voir
  [Guide développeur §2](developer-guide.md#2-prérequis).
- Nouveaux guides : [Créer un composant](components.md), [Personnaliser](customization.md),
  [Animations et mouvement](animations.md).

## Nouveautés de la 0.1.0-preview.6

- **Overlays** : `Snackbar`, `Alert`, `Dialog`, `Popup`, `BottomSheet`, animations personnalisables
  (`OverlayAnimation`), glisser pour fermer, popup qui suit son ancre. Voir [Overlays et TopBar](overlays.md).
- **TopBar du scaffold** : barre d'application fixe au-dessus de la page, reconstruite à chaque page,
  animée avec elle. Voir [Barre du haut](navigation-scaffold.md#barre-du-haut-topbar).
- **Navigation** : le retour est le miroir exact de l'aller (la page qui part reste au-dessus), les
  transitions démarrent à leur première image, le tiroir modal garde la barre d'onglets sous son voile,
  le fondu enchaîné ne laisse plus voir le fond de l'hôte.
- **SDK** : imports implicites `XenoUI.StandardLibrary.Overlays` et `XenoUI.StandardLibrary.Shell`, alias
  `Dialog` sur Android ; `NativeWindowMetrics.SafeAreaTop` (encoche iOS).

## Parcours recommandés

### Développeur d’application

1. [Installation](installation.md) : packages, SDK, templates, outil `xeno` et previewer Visual Studio ou VS Code, depuis nuget.org ou un feed local.
2. [Guide développeur](developer-guide.md) : création d’un projet, API, état, navigation, assets, texte, appareils et IDE.
3. [Dépannage par symptôme](troubleshooting.md) : appareil absent, build, écran vide, scroll, clavier, assets et navigation.
4. [Navigation et NavigationScaffold](navigation-scaffold.md) : piles, transitions, navigation adaptative, FAB, action centrale, formes et RTL.
5. [`SampleApp`](../samples/SampleApp) : démonstration exécutable des capacités actuelles.
6. [Xeno.SDK](xeno-sdk.md) : SDK NuGet, feed local, projet hors dépôt et personnalisation du build.
7. [Démonstration API](sample-api.md) : HTTP portable, liste distante, annulation et tests, sans SQLite.
8. [Texte contraint et paramètres typés](text-layout-navigation.md) : wrap, ellipsis, AutoSize, payloads de navigation et espace réservé à la BottomBar.
9. [Visual Studio](visual-studio.md) : templates de projet et d’éléments, `[Preview]` et fenêtre XenoUI Preview.
10. [Visual Studio Code](vscode.md) : XenoUI Preview, création de projets, pages et composants sur macOS, Linux et Windows.
11. [Overlays et TopBar](overlays.md) : `Snackbar`, `Alert`, `Dialog`, `Popup`, `BottomSheet`, animations personnalisables et barre d’application.
12. [Créer un composant](components.md) : forme, paramètres, état, slots, layout, interaction, listes, aperçus, recettes et pièges.
13. [Personnaliser un composant](customization.md) : modificateurs, options, formes, ombres, thème, polices, variantes, états visuels.
14. [Animations et mouvement](animations.md) : transitions de pages, sélection de navigation, overlays, animations d’application, mouvement réduit.
15. [Apprendre par le SampleApp](sample-app.md) : parcours guidé de l’application de référence, motifs à copier, précautions et exercice pas à pas.
16. [Penser en XenoUI](thinking-in-xenoui.md), [État](state.md), [Cycle de vie](lifecycle.md), [Effets de bord](side-effects.md), [Mises en page](layouts.md) : les fondamentaux.
17. [Architecture d’une application](app-architecture.md), [Tester](testing.md), [Performance](performance.md), [De Jetpack Compose à XenoUI](compose-comparison.md).

### Contributeur framework

1. [Vue d’ensemble de l’architecture](architecture/README.md).
2. [Runtime, composition et rendu](architecture/runtime.md).
3. [Navigation et scènes ECS](architecture/navigation-and-scenes.md).
4. [Texte, IME et NativeTunnel](architecture/text-input-and-native.md).
5. [SDK, plateformes et outillage](architecture/tooling-and-platforms.md).
6. [Décisions, dette et trajectoire V1](architecture/decisions-v1.md).
7. [Benchmark A15](runtime-benchmark-a15.md) : référence mobile Release, CPU/thread OpenGL, allocations et startup ; [baseline PC comparative](runtime-benchmark.md).
8. [Suivi de stabilisation](runtime-critical-stabilization.md) : correctifs vérifiés et gates encore ouverts.
9. [Plan lecteurs vidéo et audio](media-playback-implementation.md) : socle portable, audio foreground Android, interop GPU et gates préalables au feed Shorts. [Contrôleur média](media-controller.md) : API, SDK, threading et limites actuelles.
10. [Reprise graphique Android](android-graphics-lifecycle.md) : perte du contexte EGL, ownership GPU et conservation des scènes après verrouillage.

## Statut des documents

| Document | Statut | Rôle |
|---|---|---|
| [Installation](installation.md) | **Canonique, preview locale** | Installer et mettre à jour packages, SDK, templates, `xeno` et previewer |
| [Guide développeur](developer-guide.md) | **Canonique** | Contrat d’usage public constaté dans le code actuel |
| [Xeno.SDK](xeno-sdk.md) | **Canonique, preview locale** | Configuration et distribution du SDK MSBuild |
| [Visual Studio](visual-studio.md) | **Canonique, preview locale** | Templates, `[Preview]` et extension XenoUI Preview |
| [Visual Studio Code](vscode.md) | **Canonique, preview locale** | Extension XenoUI multiplateforme : aperçus, projets, pages, composants |
| [Navigation et NavigationScaffold](navigation-scaffold.md) | **Canonique** | API de navigation, transitions, Scaffold et lifecycle |
| [Overlays et TopBar](overlays.md) | **Canonique** | Couche overlay, widgets modaux et non modaux, animations |
| [Créer un composant](components.md) | **Canonique** | Écrire un composant réutilisable |
| [Personnaliser un composant](customization.md) | **Canonique** | Adapter apparence et comportement |
| [Animations et mouvement](animations.md) | **Canonique** | Ce que le framework anime, et comment animer le reste |
| [Apprendre par le SampleApp](sample-app.md) | **Canonique** | Parcours guidé de l’application de référence |
| [Dépannage](troubleshooting.md) | **Canonique** | Diagnostic opérationnel |
| [Module d’architecture](architecture/README.md) | **Canonique** | Référence interne et guide de contribution |
| [Benchmark runtime](runtime-benchmark.md) | Mesures locales datées | Baseline CPU/allocation du checkpoint testé ; pas une garantie mobile |
| [Benchmark A15](runtime-benchmark-a15.md) | Référence mobile mesurée | CPU, thread OpenGL, startup et conditions thermiques sur SM-A155F |
| [Stabilisation runtime](runtime-critical-stabilization.md) | Suivi du checkpoint | Tests, correctifs et travail restant avant validation complète |
| [Lecteurs vidéo et audio](media-playback-implementation.md) | Audio Android validé ; vidéo native de référence | Architecture, phases et validation média avant la démo Shorts |
| [SDK et setup projet](sdk-and-project-setup.md) | Historique | Anciens imports locaux ; utiliser le guide Xeno.SDK |
| [Flutter-style text input](flutter-style-text-input.md) | Note de conception | Recherche ayant guidé le tunnel IME ; pas un contrat public |
| [Plan text input](text-input-implementation.md) | Historique | Proposition antérieure à l’implémentation actuelle |
| [Architecture historique](architecture.md) | Remplacé | Conservé pour traçabilité ; utiliser le module d’architecture |
| [Cycle de vie historique](app-lifecycle.md) | Historique | Peut contenir des détails obsolètes |
| [Roadmap V1 historique](v1-roadmap-and-architecture.md) | Historique | Intentions initiales, pas état d’avancement officiel |

## Source de vérité

En cas de contradiction, appliquer cet ordre :

1. code et tests de la branche courante ;
2. documentation canonique ;
3. notes de conception ;
4. plans et roadmaps historiques.

Le dépôt est pré-V1 : un comportement observé n’est stable que s’il est couvert par un test et explicitement présenté comme contrat. Les limitations connues sont centralisées dans [Décisions et trajectoire V1](architecture/decisions-v1.md#3-dette-technique-et-risques).

## Conventions

- Les dimensions publiques sont exprimées en unités logiques : dp Android, points iOS.
- Les couleurs sont des entiers ARGB `0xAARRGGBB`.
- Les positions de texte utilisent des offsets UTF-16, comme les API natives Android/iOS.
- Les commandes sont montrées depuis la racine du dépôt.
- Les blocs PowerShell et Bash signalent les différences de syntaxe quand elles comptent.
