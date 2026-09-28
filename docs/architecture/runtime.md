# Runtime, composition, layout et rendu

[Architecture](README.md) · [Texte et NativeTunnel](text-input-and-native.md) · [Tooling et plateformes](tooling-and-platforms.md) · [Décisions V1](decisions-v1.md)

## 1. Le moteur

`XenoEngine` agrège :

- `XenoUICacheMemory`, stockage de l’arbre courant ;
- `LayoutSystem`, mesure et arrangement ;
- `RenderSystem`, dessin Skia ;
- `InputSystem`, hit-testing, gestes, clics et scrolling ;
- moteur de paragraphes et coordination de l’édition texte ;
- verrou de cohérence, root courant, version d’arbre et abonnements.

Le moteur reçoit de l’hôte une taille physique et une densité. Le layout travaille en unités logiques ; le rendu convertit vers la surface.

## 2. Composition et représentation orientée données

`Compose.Mount(engine)` associe temporairement les factories statiques au moteur. Chaque factory :

1. alloue un ID ;
2. écrit les composants de base ;
3. enregistre les données managées éventuelles ;
4. rattache les enfants ;
5. retourne un `XenoComponent` léger contenant l’ID.

Les modificateurs réécrivent les composants associés à cet ID avant la fin de la composition.

```mermaid
flowchart TB
    Factory[Column / Text / Image / ...]
    ID[ID entier]
    Style[Style slab]
    Transform[Transform slab]
    Visual[Visual slab]
    Layout[Layout cache slab]
    State[Entity state slab]
    Side[Tables managées: texte, callbacks, images, enfants, scroll, éditeurs]

    Factory --> ID
    ID --> Style
    ID --> Transform
    ID --> Visual
    ID --> Layout
    ID --> State
    ID --> Side
```

Les slabs `XenoSlab<T>` utilisent une zone native contiguë, doublent leur capacité lorsque nécessaire et réutilisent la mémoire après `Clear`. Une référence empruntée devient invalide après `Push`, `Clear` ou `Dispose`; elle ne doit jamais être mise en cache dans un objet long-lived.

La formulation historique « zero-GC » doit être comprise comme un objectif de pression GC réduite sur les données chaudes. Les tables managées, delegates, strings, pages, contrôleurs et opérations de composition peuvent allouer. Une garantie plus forte exige des benchmarks d’allocation publiés.

## 3. Reconstruction atomique

Le premier build appelle `XenoEngine.ReplaceTree`. Une reconstruction remplace ensuite uniquement la scène active avec `ReplaceActiveTree`. Une navigation animée publie une scène entrante tout en retenant temporairement la scène sortante.

```mermaid
sequenceDiagram
    participant Caller as Page/App
    participant Engine as XenoEngine
    participant Old as Arbre N
    participant Compose as Body/Compose
    participant New as Arbre N+1

    Caller->>Engine: ReplaceTree(factory)
    Engine->>Engine: lock(syncRoot)
    Engine->>Old: conserver jusqu'à publication
    Engine->>Compose: factory()
    Compose->>New: créer arbre complet
    Engine->>Engine: valider/publier root
    Engine->>Old: détruire la scène remplacée
    Engine->>Engine: unlock
```

Mesure, rendu, refresh et mises à jour coordonnées utilisent le même verrou. Une frame doit donc voir l’ancien arbre complet ou le nouveau, jamais un arbre partiellement reconstruit.

### Invariants

- `_treeVersion` change lors du reset ; les abonnements capturent leur version et ignorent les callbacks périmées.
- Le root n’est publié qu’après composition réussie.
- Les objets durables restent hors du cache transitoire : page, `State`, `ScrollState`, `TextEditController`.
- Un `XenoComponent` ne doit pas survivre à `Body()` ; seule sa description logique peut être reconstruite.

### Limite actuelle

Il n’existe pas de diff keyed ni de recomposition de sous-arbre à la Compose/SwiftUI. Une modification structurelle remplace l’arbre complet. Les liaisons `Text(State<T>)` constituent une optimisation fine séparée : elles mettent à jour le texte et les dirty flags sans `Body()`.

`Compose.Engine` étant un montage statique, plusieurs engines composant simultanément dans le même processus sont une zone de risque. La cible V1 doit introduire un contexte explicite ou garantir/faire respecter le modèle single-engine.

## 4. Dirty flags et mises à jour fines

Trois catégories pilotent le travail :

- `Measure` : taille désirée potentiellement modifiée ;
- `Arrange` : position/taille finale à recalculer ;
- `Visual` : redraw sans changement géométrique.

Une modification de texte peut nécessiter les trois. Une sélection/caret change seulement le visuel. Les flags géométriques remontent aux ancêtres ; un changement purement visuel reste local autant que possible.

Le mécanisme est incrémental à l’intérieur d’une version d’arbre, mais une reconstruction explicite reste totale.

## 5. Pipeline de layout

Le moteur de layout est une implémentation interne flex-like. Il ne s’agit pas de Yoga aujourd’hui.

```mermaid
flowchart LR
    Constraints[Contraintes du viewport]
    Measure[Measure bottom-up]
    Desired[Tailles désirées]
    Arrange[Arrange top-down]
    Frames[Frames finales]
    Paint[Rendu]

    Constraints --> Measure --> Desired --> Arrange --> Frames --> Paint
```

Concepts pris en charge :

- directions `Column`, `Row`, `ZStack`, scroll vertical/horizontal ;
- taille explicite ou issue du contenu ;
- padding, margin, gap ;
- `FlexGrow` pour distribuer l’espace restant ;
- axes principal/transverse et `AlignSelf` ;
- texte et images à taille naturelle ;
- viewport fini pour les conteneurs scrollables.

Pour un enfant flex sans taille explicite sur l’axe principal, la base est zéro. Cela empêche par exemple une `LazyColumn().FlexGrow(1)` de réclamer comme viewport toute son étendue de contenu.

### Pourquoi Yoga est encore envisagé

Un port Yoga natif pourrait réduire le risque algorithmique, aligner les mesures flex sur un moteur éprouvé et éviter une réécriture longue. Mais il ne remplace pas :

- l’intégration paragraphes/images ;
- les conversions densité et contraintes hôte ;
- le scroll/viewport ;
- la représentation ECS ;
- les snapshots atomiques et le rendu.

Toute adoption doit passer par un adaptateur et une suite de conformité comparant l’ancien/nouveau moteur, pas par un mélange silencieux des deux.

## 6. Rendu et ressources

`RenderSystem` parcourt l’arbre arrangé et dessine sur un canvas Skia : backgrounds, coins, ombres, texte, images, sélections et curseurs. Les conteneurs scrollables ajoutent clipping et translation. L’input applique la transformation réciproque pour que hit-testing et rendu restent alignés.

Les données transitoires sont nettoyées à chaque remplacement d’arbre. Les caches d’images et de polices survivent aux reconstructions pour la durée de l’engine. `Dispose` libère images, typefaces, paragraphes et mémoire native.

### Propriété des ressources

| Ressource | Propriétaire | Durée de vie |
|---|---|---|
| slabs ECS | `XenoUICacheMemory` | engine |
| entités/composants | arbre courant | jusqu’au prochain reset |
| images/polices décodées | tables de ressources | engine/app hôte |
| paragraphes text input | nœud/engine | version/layout concerné |
| surface/canvas | hôte plateforme | cycle de la vue/native surface |

Les ajouts doivent rester idempotents à la destruction : les callbacks de timer/frame ne doivent plus toucher un engine disposé.

## 7. Input et hit-testing

L’hôte transforme les événements natifs en coordonnées logiques puis délègue à `InputSystem`. Celui-ci :

- hit-test du haut visuel vers le bas ;
- respecte clipping, translation de scroll et bounds arrangées ;
- pilote press/release et `Clickable` ;
- reconnaît drag/fling pour `ScrollState` ;
- route tap/long press/drag vers l’éditeur texte actif.

Une interaction qui demande une nouvelle frame marque l’hôte pour invalidation. L’hôte ne doit pas supposer qu’une frame unique termine une animation.

## 8. Scrolling

`ScrollState` est un modèle persistant lié à une entité scrollable à chaque composition. Il contient offset, vitesse, étendue, viewport, direction, overscroll et plage d’items.

```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> Dragging: pointer down/move
    Dragging --> Idle: release, vitesse faible
    Dragging --> Fling: release, vitesse
    Fling --> Fling: friction + clamp
    Fling --> Spring: dépassement borne
    Spring --> Idle: retour à la borne
    Idle --> Idle: contenu <= viewport / offset=0
```

Invariants de correction :

- `maxOffset = max(0, contentExtent - viewportExtent)` ;
- sans overflow, offset et vitesse retombent à zéro ;
- après changement de contenu/viewport, offset est clampé ;
- `NeedsAnimationFrame` devient faux lorsque le mouvement est terminé ;
- rendu et input partagent exactement la même translation.

`LazyColumn<T>`/`LazyRow<T>` matérialisent seulement le viewport et un overscan d’environ un viewport. `LazyListState` maintient un index de préfixes (arbres de Fenwick) : les tailles inconnues utilisent la moyenne apprise, puis chaque layout remplace l’estimation par la mesure réelle. La correction d’offset conserve l’item visible comme ancre pendant cet apprentissage. Le premier enfant vivant est toujours placé à sa coordonnée globale estimée, même si son index n’est pas zéro.

Lorsqu’une fenêtre sort de l’overscan, l’engine construit la prochaine fenêtre détachée, puis l’échange sous le verrou de l’arbre. Les entités, chaînes, callbacks et abonnements de l’ancienne fenêtre sont libérés et leurs slots réutilisés. Le `ScrollState` du viewport reste intact pendant l’échange. Une clé stable mémorise la taille par identité logique lors d’un remplacement ou réordonnancement de la source. Les anciennes surcharges indexées avec estimation restent un chemin de compatibilité non virtualisé.

Sans état explicite, l’engine associe le `LazyListState` au point d’appel (`fichier`, membre et ligne, avec un ordinal local). Cette identité survit aux reconstructions du même écran sans confondre les listes de pages différentes. Un changement d’orientation sur un état explicite remet l’offset à zéro.

## 9. État et durée de vie

### Pages

`Page<T>()` instancie une page et l’enregistre. `Navigate<T>()` pousse la même instance dans la pile. L’état de ses champs persiste, y compris quand une autre page est au-dessus.

### `State<T>`

Le setter compare les valeurs puis déclenche `OnChanged`. L’engine enregistre un abonnement versionné pour chaque texte réactif. Reset libère les anciens abonnements.

### Modèles persistants

`ScrollState` et `TextEditController` conservent une identité stable entre les arbres. L’entité courante se rattache à eux lors de `Body()`. C’est la règle centrale pour ne pas perdre offset, saisie ou sélection.

## 10. Navigation

```mermaid
flowchart TD
    Start[OnStart]
    Register[Page<T>]
    Root[Navigate racine ou Scaffold]
    Push[Navigate<T>]
    Stack[Pile de pages]
    Back{TryGoBack}
    Pop[Dépiler + transition]
    OS[Déléguer à l'OS]

    Start --> Register --> Root --> Stack
    Push --> Stack
    Stack --> Back
    Back -->|CanGoBack| Pop --> Stack
    Back -->|racine| OS
```

Android raccorde ce contrat au mécanisme natif correspondant à la version OS. iOS n’a pas encore de navigation controller/interactive pop intégré : la pile logique fonctionne, mais le geste natif complet reste une dette.

`NavigationScaffold` conserve une pile par destination. Le changement BottomBar/Rail/Drawer ne recrée pas ces piles. Les détails techniques multi-scènes et la frontière cold/hot path sont dans [Navigation, scènes ECS et chemin de frame](navigation-and-scenes.md).

## 11. Threading, snapshots et concurrence

Le modèle attendu est : événements plateforme et dessin coordonnés par le thread UI, avec verrou engine comme garde de cohérence — pas comme autorisation d’appeler arbitrairement l’UI depuis des threads background.

Règles :

- marshaler vers le thread UI avant mutation ayant un effet visuel ;
- ne jamais tenir le verrou engine pendant un appel externe long ;
- capturer des valeurs immuables/snapshots avant rendu ;
- associer callback async/native à la génération de session et version d’arbre ;
- libérer timer caret et session IME à la perte de focus/détachement.

Le texte possède un invariant supplémentaire : snapshot du contrôleur et paragraphe mis en forme doivent être capturés ensemble. Voir [text-input-and-native.md](text-input-and-native.md).

## 12. Tests attendus

La suite Core couvre notamment : slabs, composition, layout, scroll borné, listes, état, reconstruction, navigation, texte/IME logique, Unicode, sélection, batch, undo/redo et snapshots.

Pour chaque bug runtime :

1. ajouter un test minimal déterministe ;
2. tester aux limites (zéro, vide, dernière position, contenu plus petit) ;
3. tester après `ReplaceTree` ;
4. tester `Dispose` ou callback tardive si pertinent ;
5. compléter par un test appareil quand Skia/IME/cycle OS est impliqué.
