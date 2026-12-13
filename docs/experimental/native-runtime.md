# Expérimentation : runtime natif XenoUI

> **Statut : exploration, branche `experimental/native-runtime`.** Rien ici n'engage le XenoUI principal
> (rendu Skia, ECS/DOD, `Body()` reconstruit). Cette branche part de `feat/dotnet11-coreclr-android`
> (.NET 11, CoreCLR sur Android) et conserve tout le code existant.

## 1. L'idée

Garder le DSL XenoUI que le développeur connaît (`Column`, `Text`, `Button`, `State<T>`…), mais au lieu de
dessiner chaque pixel avec SkiaSharp, **le traduire en vrais contrôles natifs** :

- Android : `TextView`, `Button`, `EditText`… via les bindings **.NET for Android**, créés en code (pas de XML) ;
- iOS : `UILabel`, `UIButton`, `UITextField`… via **.NET for iOS** (UIKit).

Le développeur n'écrit ni XML ni UIKit : il écrit du XenoUI. Le runtime joue le rôle du traducteur, comme
Entity Framework traduit `FirstOrDefault()` en `SELECT … LIMIT 1`.

On s'appuie sur ce que Microsoft maintient déjà (runtime .NET/CoreCLR, bindings Android et iOS, outillage)
pour ne maintenir que le DSL et le traducteur.

## 2. Ce que ça change par rapport au XenoUI actuel

| | XenoUI actuel | Runtime natif (expérimental) |
|---|---|---|
| Rendu | SkiaSharp, moteur propre | Vues natives de la plateforme |
| Modèle interne | ECS / DOD, scènes | Runtime léger : arbre de nœuds + liaisons |
| Mise à jour | `Body()` reconstruit, scène remplacée | Mises à jour fines + diff à clés limité au structurel |
| Accessibilité | Absente (P0) | Fournie par les vues natives (TalkBack, VoiceOver) |
| Apparence | Identique sur toutes les plateformes | Native, donc différente selon la plateforme |
| Effets sur mesure (ombres, transitions, overlays) | Dessinés par Skia | À refaire avec les API natives |

Ce n'est **pas** le modèle de Jetpack Compose : Compose dessine lui-même sur le Canvas Android, comme le
XenoUI actuel. Le modèle visé est plus proche de React Native (Fabric) ou des handlers .NET MAUI, mais sans
dépendre de MAUI.

## 3. Architecture en couches

```text
┌──────────────────────────────────────────────┐
│ 1. DSL XenoUI (inchangé pour le développeur)  │  Column, Row, Text, Button, State<T>
├──────────────────────────────────────────────┤
│ 2. Générateur Roslyn (compilation)            │  templates de création + liaisons, sans réflexion
├──────────────────────────────────────────────┤
│ 3. Runtime XenoUI (.NET)                      │  nœuds, liaisons fines, diff à clés, layout
├───────────────────────┬──────────────────────┤
│ 4a. Mount Android     │ 4b. Mount iOS        │  un "mapper" par contrôle
│ .NET for Android      │ .NET for iOS (UIKit) │
└───────────────────────┴──────────────────────┘
```

### 3.1 DSL

Le DSL reste le contrat public. Une description d'écran (aujourd'hui `Body()`, le nom pourra changer)
reste nécessaire : un diff ou une liaison a toujours besoin d'une description de départ. La différence est
qu'elle n'est **plus réexécutée** à chaque changement d'état.

### 3.2 Runtime : modèle hybride

Direction retenue : **fin pour les propriétés, diff à clés pour le structurel.**

- **Propriétés (modèle SolidJS)** : la description s'exécute une fois. Chaque `State<T>` est lié à une seule
  propriété native (`textView.Text`, `label.Text`, couleur, visibilité…). Un changement d'état = une
  affectation, sans arbre ni diff.
- **Structure (modèle React/Fabulous, localisé)** : conditions (`If`), listes (`ForEach`) et changements de
  page produisent un petit sous-arbre comparé par clé à l'ancien ; seules les vues ajoutées, déplacées ou
  supprimées sont touchées.

Pas d'ECS ni de tables DOD dans ce runtime.

### 3.3 Layout : natif (décidé)

Le layout est **natif** : `LinearLayout`, `FrameLayout` ou `ConstraintLayout` sur Android ; `UIStackView` et
Auto Layout sur iOS. Le moteur de layout XenoUI n'est pas utilisé dans cette expérimentation. On accepte
que le rendu diffère légèrement d'une plateforme à l'autre : c'est le prix du natif.

### 3.4 Mount : mappers par contrôle

Pour chaque contrôle du DSL, un mapper par plateforme : création de la vue native, liste des propriétés
liables et leur setter, abonnement aux événements (clic, saisie). Exemple : `Text` → `TextView` / `UILabel`.

### 3.5 Générateur Roslyn

Un générateur source ne peut qu'**ajouter** du code ; il ne réécrit pas une méthode existante. Deux leviers :

- générer, pour chaque page, le code de création des vues et le câblage des `State` (pas de réflexion,
  compatible AOT/trimming) ;
- utiliser les **interceptors** (API stable depuis Roslyn 4.12 / SDK .NET 9) pour remplacer les appels
  `Column(...)`, `Text(...)` par des versions spécialisées.

Le générateur est un optimiseur : le runtime doit fonctionner sans lui (mode interprété) pour le débogage
et les aperçus.

## 4. Coûts et contraintes

### 4.1 JNI sur Android

Les API .NET for Android (`TextView`, `Button`…) sont elles-mêmes des wrappers JNI : chaque
`textView.Text = …` traverse JNI. Réutiliser .NET for Android **cache** JNI, il ne le supprime pas. C'est le
même coût que toute application .NET for Android classique, donc acceptable, à condition de :

- ne toucher une vue que si la valeur change réellement ;
- regrouper les mises à jour par frame ;
- créer les vues en code (pas d'inflation XML).

Sur iOS, les appels Objective-C directs sont nettement moins chers.

### 4.2 GC

- jamais de reconstruction de l'arbre DSL à chaque changement d'état ;
- `State<T>` générique, pas de boxing ni d'`object` dans les chemins chauds, closures évitées ;
- Android : chaque vue native a un objet pair côté .NET, et le GC coordonne les deux machines virtuelles.
  Garder peu de pairs, les réutiliser (listes recyclées) et les libérer (`Dispose`) proprement.

### 4.3 SDK tiers (Firebase, etc.)

- bindings NuGet existants quand ils sont maintenus ;
- sinon **Native Library Interop** (slim bindings) : une fine couche Kotlin/Swift qui n'expose que le
  nécessaire avec des types simples, liée à .NET.

## 5. Travaux comparables

- **Comet** (Microsoft, maui-labs) : DSL C# fluide, signals, générateurs Roslyn ; repose sur les handlers MAUI.
- **MauiReactor** : composants MVU au-dessus de .NET MAUI.
- **Fabulous** : MVU en F# (modèle Elm), diff d'arbre appliqué aux contrôles MAUI / Avalonia.
- **React Native (Fabric)** : arbre d'ombre, layout Yoga, montage sur vues natives.
- **SolidJS** : pas de DOM virtuel, templates compilés et réactions fines.

Différence visée par XenoUI : pas de dépendance à MAUI, liaisons fines par défaut, générateur au centre.

## 6. Prototype proposé (étape 1)

Android uniquement :

1. Compteur : `Column`, `Text` lié à un `State<int>`, `Button`.
2. Mappers écrits à la main (`TextView`, `Button`, `LinearLayout`).
3. Liaison fine `State<T>` → propriété native.
4. Mesures : nombre d'appels JNI par changement d'état, allocations par mise à jour.
5. Puis : `If` et `ForEach` avec diff à clés, et un premier générateur.

## 7. Décisions

Principe directeur : **tout reste natif.**

| Sujet | Décision |
|---|---|
| Layout | Natif (conteneurs Android, `UIStackView` / Auto Layout sur iOS) |
| Navigation | Native : Activity/Fragment sur Android, `UINavigationController` et équivalents sur iOS |
| Thèmes et styles | Natifs : thèmes Material/AppCompat sur Android, apparence UIKit sur iOS |
| Mise à jour | Hybride : liaisons fines pour les propriétés, diff à clés pour le structurel |
| Aperçus `[Preview]` | Rendu headless **avec de vraies vues natives**, à partir de la description produite par le runtime (à concevoir, § 8) |

## 8. Aperçus : piste à étudier

Le runtime produit une description de la vue (arbre de nœuds et propriétés) indépendante de la
plateforme. C'est un gros avantage pour les aperçus : la description peut être produite sans appareil,
puis rendue par de vraies vues natives dans un environnement headless.

Pistes à évaluer :

- **Android** : rendre la description sur la JVM de bureau avec layoutlib, la bibliothèque de rendu
  utilisée par Android Studio (et par Paparazzi pour les captures sans émulateur). La description serait
  sérialisée côté .NET, puis rejouée par un petit hôte Kotlin qui crée les vues Android correspondantes.
- **iOS** : rendu dans le simulateur (capture d'écran d'une vue UIKit hors écran), ce qui exige un Mac.

Questions : format de sérialisation de la description, fidélité des thèmes natifs dans le rendu headless,
délai de rafraîchissement acceptable dans l'IDE.

## 9. Implémentation v0 (branche `experimental/feat/native-runtime-core`)

État : premier runtime de bout en bout, **non encore compilé ni lancé sur appareil** au moment de l'écriture
(environnement sans SDK .NET). Les tests du cœur sont prêts à tourner : `dotnet run --project tests/XenoUI.Native.RegressionTests`.

### Cœur (`XenoUI.Native`, `net11.0`, sans référence plateforme)

| Pièce | Fichiers | Rôle |
|---|---|---|
| Réactivité fine | `Reactivity/` | `State<T>` (lecture suivie, écriture notifiée), `Effect` (relancé quand un état lu change), `Owner` (durée de vie), `Reactive` (file d'effets, un flush par lot sur le thread UI, détection de boucle), `Bindable<T>` (constante ou calcul) |
| Description | `Components/` | Nœuds (`TextNode`, `ButtonNode`, `StackNode`, `ShowNode`…), DSL `Compose`, modificateurs fluides |
| Traduction | `Rendering/NativeBackend.cs` | Contrat minimal d'un backend : créer des vues, insérer / déplacer / retirer des enfants |
| Diff à clés | `Rendering/KeyedLists.cs` | `ForEach` : garde les vues des clés conservées, met à jour leur état d'item, monte les nouvelles, démonte les absentes, déplace le minimum |
| Liste virtualisée | `Rendering/LazyList.cs` | `LazyColumn` : lignes créées une fois, ré-associées par leur état d'item quand la plateforme les recycle |
| Application | `App/` | `XenoApp` (pile de pages, retour), `XenoPage` (`Body()` exécuté une fois), `INavigationHost` |

### Backends (`XenoUI.Native.Platforms`)

| | Android (`AndroidHost`) | iOS (`IosHost`) |
|---|---|---|
| Texte / bouton / champ | `TextView`, `Button`, `EditText` | `UILabel` (Dynamic Type), `UIButton` système, `UITextField` |
| Layout | `LinearLayout` (gap = séparateur transparent), `FrameLayout`, `ScrollView` | `UIStackView`, Auto Layout, `UIScrollView` |
| Liste virtualisée | `ListView` + `BaseAdapter` (recyclage `convertView`) | `UITableView` (cellules réutilisées, hauteur automatique) |
| Navigation | pile de pages dans l'Activity, barre d'action (titre, flèche Retour), retour système (API 33+ et antérieur) | `UINavigationController`, un `UIViewController` par page, swipe retour natif |
| Thème | thème de l'Activity (`Theme.DeviceDefault…`) | couleurs et polices système (clair / sombre) |
| Thread UI | `Handler` du main looper, runnable de flush en cache | `DispatchQueue.MainQueue` |

### Limites connues de la v0

- **Non compilé** : quelques noms d'API .NET for Android / iOS peuvent demander un ajustement au premier build.
- Android : pages = vues dans une seule Activity, pas encore des Fragments AndroidX ; `ListView` plutôt que
  `RecyclerView` (pas de dépendance AndroidX pour l'instant). Les insertions de liste ne sont pas animées.
- iOS : `UITableView` recharge toute la liste à chaque changement (pas encore de mises à jour par lot).
- Le haut de l'écran Android en edge-to-edge (Android 15+) est laissé à la barre d'action : à vérifier sur appareil.
- `Show` et `.Visible()` sur le même nœud se contredisent (les deux pilotent la visibilité).
- Pas encore de générateur Roslyn : le runtime fonctionne en mode « interprété », sans réflexion.
- Pas de `Xeno.SDK` : l'exemple est un projet .NET for Android / iOS classique avec ses points d'entrée.

### Prochaines branches de feature

1. Validation sur appareil + mesures (appels JNI par mise à jour, allocations).
2. Générateur Roslyn (templates de montage précompilés).
3. Navigation Android par Fragments, `RecyclerView` avec diff à clés animé.
4. Retour de `Xeno.SDK` et des templates pour le runtime natif.
5. Aperçus headless natifs (§ 8).
