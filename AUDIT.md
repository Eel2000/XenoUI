# XenoUI — Audit technique complet

> Périmètre : `XenoUI.Core` (ECS/DOD, Layout, Render, Input, Compositor, Text/IME, Hooks, Memory), `XenoUI.Android`, `XenoUI.Ios`, `XenoUI.StandardLibrary`, `XenoUI.Tooling`.
> Méthode : lecture du code source (aucune exécution, aucun profilage). Les points marqués **(à vérifier)** sont des déductions à confirmer par un test ou en lisant des fichiers que je n'ai pas audités ligne à ligne (`StringTable`, `CallbackTable`, `EditableTextNode`, `TextParagraph`, `NavTransition`, la fin de `ScrollState`/`LazyListState`).
> Aucune ligne de code n'a été modifiée.

---

## 0. Synthèse

| Domaine | Note | Commentaire court |
|---|---|---|
| Vision / ambition | ⭐⭐⭐⭐⭐ | Un moteur UI mobile en C# basé sur DOD + Skia, avec rendu « zéro GC » : c'est ambitieux et cohérent. |
| Modèle de données (slabs SoA) | ⭐⭐⭐⭐ | Bonne base (`XenoSlab<T>` en mémoire native, générations, free-list). La hiérarchie (`ChildrenMap`) et les tables à côté cassent la localité. |
| Layout | ⭐⭐⭐ | Flex simplifié et lisible. Mais l'invalidation incrémentale est **fausse au redimensionnement**, il n'y a pas de cache par contraintes et il manque shrink/wrap/min/max. |
| Rendu | ⭐⭐⭐ | Le chemin chaud est propre, mais il n'y a aucun cache de display list, les caches ne sont pas bornés et il y a une collision de clés sur les ombres. |
| Input / gestes | ⭐⭐ | **L'ordre Z du hit-test est faux** (index d'entité ≠ ordre de peinture), le hit-test est en O(N·profondeur) et la physique dépend du framerate. |
| Texte / IME | ⭐⭐⭐⭐ | `TextEditController` est la partie la plus mûre (snapshots immuables, composition, undo groupé, politique de mise à jour externe). Limites : graphèmes, mise en forme (shaping) et BiDi. |
| Concurrence | ⭐⭐⭐ | Un seul verrou global : simple et globalement correct. Mais des callbacks utilisateur s'exécutent sous ce verrou, et `[ThreadStatic]` piège l'API. |
| Organisation du code | ⭐⭐ | `XenoEngine` est une « god class » (2 093 lignes), du code est dupliqué entre plateformes et il n'y a **aucun projet de tests**. |
| Accessibilité / i18n | ⭐ | Pas d'arbre d'accessibilité, pas de BiDi, pas de fallback de police. |

### Top 10 des problèmes à corriger en premier

1. **Hit-test dans le mauvais ordre Z** : on parcourt les index d'entités à l'envers, alors que `Compose` crée les enfants **avant** les parents. Le parent cliquable gagne donc contre l'enfant cliquable. → §4.1
2. **Le redimensionnement ne relayout pas les descendants** : `MarkDirty` ne marque que la racine, et `ArrangeEntity`/`Measure` sautent les enfants « propres ». → §2.3
3. **Fuite dans `Compose.Text(State<T>)`** : chaque mise à jour fait `Strings.Add` sans `Remove` de l'ancienne chaîne, et les scènes retenues ne passent jamais par `Reset()`. → §1.6
4. **Caches de `RenderSystem` non bornés** (`_textBlobCache`, `_fontCache`, `_shadowPaintCache`). L'animation d'élévation crée un `SKPaint` et un `SKImageFilter` **par frame**. → §3.2
5. **Collision de clés sur le cache d'ombres** (`color & 0xFFFF`, chevauchement de bits). Résultat : la mauvaise couleur ou le mauvais flou d'ombre est réutilisé. → §3.3
6. **La fenêtre des listes lazy détruit et recrée tous les items** à chaque décalage, même ceux qui restent visibles. → §5.2
7. **`ClearDirtyFlags` parcourt tout l'arbre à chaque frame**, même quand l'arbre est propre. → §2.5
8. **`Scrollable()` décide de l'axe avec un paramètre** au lieu du `LayoutDirection` : `Row(...).Scrollable(s)` est rangé verticalement. → §2.6
9. **`AlignSelf = Start` sert de sentinelle « non défini »**, donc on ne peut pas forcer `Start` quand le parent est en `Center`. → §2.7
10. **Physique de scroll et vélocité de fling exprimées « par frame / par événement »**, donc différentes à 60 Hz et à 120 Hz. → §4.4

---

## 1. Architecture DOD / ECS

### 1.1 Ce qui est bien
- **`XenoSlab<T>`** : buffer `NativeMemory`, `ref T Get()`, croissance ×2, `Clear()` sans libérer la mémoire. C'est exactement l'outil qu'il faut pour du SoA en C#.
- **Slabs alignés par index** (`Styles`, `Transforms`, `Visuals`, `LayoutCache`, `EntityStates`, `Texts`, `Interactions`, `Images`) : on a une vraie séparation par composant, et chaque système ne touche que ce dont il a besoin.
- **Recyclage avec génération** (`ReleaseEntitySlot` incrémente `Generation`, `EntityHandle(Id, Generation)`, `IsAlive(handle)`) : c'est le bon mécanisme contre les handles périmés.
- **Dirty flags hiérarchiques** (`Measure`, `Arrange`, `Children`, `Visual`), avec `Visual` qui ne remonte pas : c'est la bonne intuition.
- **Scènes** (`SceneId` dans `EntityState`, `_sceneEntities`) : on peut détruire une scène entière et garder plusieurs destinations en mémoire. C'est rare et précieux.

### 1.2 Archétype unique « obèse »
Toute entité reçoit **tous** les composants (`CreateEntity` pousse `Texts`, `Interactions` et `Images` pour chaque entité, cf. `XenoUICacheMemory.cs` L159-L181). Un `Box` vide paie donc un `TextComponent`, un `InteractionComponent` et un `ImageComponent`.
- Mémoire : environ 100 à 150 octets inutiles par entité (taille exacte selon les structs).
- Cache CPU : `RenderEntity` lit `Images.Get` et `Texts.Get` pour **chaque** entité, juste pour constater `-1`.

**Suggestions**
- Introduire un **masque de composants** (`ComponentMask : ushort`) dans `EntityState`. `RenderEntity` testerait des bits (`HasText`, `HasImage`, `HasEditor`, `IsScroll`, `IsClickable`) au lieu de faire des lookups.
- À moyen terme, utiliser des **sparse sets** pour les composants rares (Text, Image, Interaction, Scroll, Editor) et garder des slabs denses pour les composants universels (State, Style, Transform, LayoutCache, Visual).

### 1.3 La hiérarchie casse le DOD
`ChildrenMap : Dictionary<int, List<int>>`, avec un objet `List` par parent :
- Chaque traversée (Measure, Arrange, Render, ClearDirty, Destroy) paie un hash lookup et suit un pointeur vers une `List` sur le tas managé.
- `RemoveChild` → `List.Remove` est O(n). Dans `RewindowLazyLists`, `DestroyEntity` est appelé pour chaque item, donc **O(n²)**.
- Le GC voit des milliers de petites listes.

**Suggestion** : des liens intrusifs dans un slab dédié `Hierarchy { Parent, FirstChild, LastChild, NextSibling, PrevSibling, ChildCount, Depth }`. Avantages : insertion et suppression en O(1), parcours sans allocation, aucun dictionnaire. `Depth` sert aussi au tri Z et au hit-test (§4.1).

### 1.4 Tables annexes indexées par dictionnaire dans les chemins chauds
`ScrollTable.Get(id)`, `TextEditors.TryGetValue(id)` et `LazyLists.Get(id)` sont appelés :
- dans `RenderEntity` pour **chaque entité** ;
- dans `GetPaintedBounds` / `HitTestEntity` pour **chaque ancêtre** (remontée jusqu'à la racine, puis une seconde fois pour les clips) ;
- dans `ArrangeEntity` pour chaque nœud.

**Suggestion** : un bit dans le masque (§1.2), plus un index dense (`ScrollIndex` dans un slab) vers un tableau compact de `ScrollState`.

### 1.5 `XenoSlab<T>` : détails
| Point | Détail | Suggestion |
|---|---|---|
| Capacité par défaut `1014` | Faute de frappe (sans doute `1024`). Elle est écrasée par `XenoUICacheMemory`, mais `_sceneRecords = new(16)` et les autres usages en dépendent. | Corriger. |
| Pas de finaliseur / `SafeHandle` | Si `Dispose()` n'est jamais appelé (crash d'Activity, oubli), la mémoire native fuit. | Envelopper le buffer dans un `SafeHandle`, ou ajouter un finaliseur de secours. |
| `Get()` fait 2 vérifications | `ThrowIf(_disposed)` + bornes, à chaque accès, y compris dans les boucles internes. | Garder `Get` sûr et ajouter `AsSpan()` / `UnsafeGet` pour les systèmes qui itèrent `0..Count`. |
| Les `ref` deviennent invalides après `Push` | C'est documenté. Mais `RewindowLazyLists` exécute du code utilisateur (`ItemBuilder`) **pendant `Refresh`** : si un appelant garde un `ref` d'un slab pendant cet appel, il pointe sur de la mémoire libérée. Aucun cas actif trouvé, mais c'est un piège latent. | En Debug, ajouter un compteur `_version` incrémenté par `Resize`, et un assert dans les systèmes. |
| `Resize` copie sans réserver | Pas de `EnsureCapacity(n)`. | Ajouter `EnsureCapacity` (utile pour les lazy lists et les reconstructions de pages). |

### 1.6 Durée de vie des chaînes et des callbacks
- **Fuite confirmée par lecture** : dans `Compose.Text(State<string>)` et `Text<T>(State<T>)` (`Compose.cs` L160-L169 et L184-L193), chaque mise à jour fait `Strings.Add(newValue)` puis remplace `StringId` **sans `Strings.Remove(ancien)`**. Un compteur à 60 Hz ajoute 3 600 chaînes par minute. Avec le `NavigationScaffold`, les scènes retenues ne sont jamais `Reset()`, donc la fuite dure toute la vie de l'app.
  - **Fix** : `Strings.Set(id, value)` (mise à jour en place), ou `Remove` de l'ancien identifiant avant `Add`.
- `Clickable()` appelé deux fois sur la même entité écrase `TapCallbackId` et l'ancien callback fuit. **Fix** : retirer l'ancien s'il est `>= 0`.
- `ResolveLazyListState` : `_implicitLazyStates` ne fait que grossir (une entrée par site d'appel et par occurrence, jamais purgée).
- **À vérifier** : `StringTable` et `CallbackTable` réutilisent-ils les slots libérés (free-list) ? Sinon les indices grandissent sans fin.

### 1.7 Handles et API publique
- `XenoComponent` ne stocke que `int Id` (sans génération) et expose `implicit operator int`. Un `XenoComponent` gardé par l'utilisateur après une reconstruction pointe vers **une autre entité** recyclée, sans erreur.
  - **Suggestion** : stocker `EntityHandle` dans `XenoComponent` et vérifier `IsAlive` en Debug dans chaque modificateur.
- `GetStyle(id)` / `GetVisual(id)` renvoient un `ref` public : c'est de la puissance sans garde-fou (le `ref` survit à un `Resize`).

### 1.8 Nommage
- `Doddb` / `XenoUICacheMemory` désignent en réalité le **World / Registry** de l'ECS. Un nom comme `XenoWorld` ou `EntityRegistry` clarifierait le rôle.
- `ScrollState.ContentHeight` et `ViewportHeight` servent aussi pour l'axe horizontal : renommer en `ContentExtent` / `ViewportExtent`.
- `EntityCount` renvoie `Styles.Count`, morts inclus. Renommer en `SlotCount` et ajouter un vrai `AliveCount`.

---

## 2. LayoutSystem (Measure / Arrange)

### 2.1 Algorithme actuel
- **Measure** (bas → haut) : récursif. Les feuilles texte passent par `TextMeasurer`. Les éditeurs ont un traitement dédié. Les conteneurs additionnent (axe principal) ou prennent le max (axe secondaire), plus `gap` et padding. En `Stretch`, le `Desired` de l'enfant est agrandi **pendant la passe Measure**.
- **Arrange** (haut → bas) : base flex = 0 si `FlexGrow > 0`. L'espace libre est distribué selon `MainAxisAlignment`, puis `CrossAxisAlignment` ou `AlignSelf` s'applique. ZStack et Scrollable ont leurs propres routines.

C'est lisible et proche d'un Flutter/Compose simplifié. En revanche, **plusieurs invariants incrémentaux sont faux**.

### 2.2 Measure sans cache par contraintes
`Measure(id, maxW, maxH)` saute un nœud si ses flags sont propres, **quelles que soient les contraintes reçues**. Or le résultat dépend de `maxW`/`maxH` (texte, stretch, `innerW` des enfants). Si le parent change de taille, l'enfant propre garde un `Desired` calculé pour d'anciennes contraintes.

**Fix** : stocker `LastMaxW` / `LastMaxH` dans `LayoutCache`, et sauter seulement si `!dirty && contraintes identiques`. C'est le modèle de Flutter (`RenderObject.layout(constraints)` court-circuite si les contraintes sont égales).

### 2.3 Arrange ne propage pas les changements de rectangle (bug majeur)
`ArrangeEntity` sort immédiatement si `(Dirty & (Arrange|Children)) == 0`. Au redimensionnement ou à la rotation, `RefreshCore` / `EnsureRootLayout` / `MarkMountedScenesForLayout` font `MarkDirty(root, Measure|Arrange)` : **seule la racine (et ses ancêtres) est marquée**. Quand la racine se range, elle appelle `ArrangeEntity(child, nouveaux x/y/w/h)`, et l'enfant, propre, sort sans écrire son `Transform`.

Conséquences prévisibles :
- rotation portrait ↔ paysage : les enfants gardent l'ancienne géométrie ;
- clavier IME (`_viewportBottomInset`) : même effet ;
- `ReplaceScaffoldChrome` avec un `contentInset` différent : le contenu n'est pas recalé.

(Si ça semble marcher aujourd'hui, c'est probablement qu'une reconstruction complète a lieu au même moment. **À vérifier** avec un test : construire, faire un layout à 400×800, puis à 800×400, et comparer `Transforms` des petits-enfants.)

**Fix** : dans `ArrangeEntity`, si le rectangle reçu diffère du `Transform` courant, forcer l'arrangement du sous-arbre (ou marquer les enfants `Arrange`). Le court-circuit ne s'applique que si `!dirty && rect identique`.

### 2.4 Stretch calculé dans Measure, et seulement à la hausse
Dans `Measure` (L116-L146), le stretch fait `if (avail > Desired) Desired = avail`. Le `Desired` de l'enfant contient donc une valeur **imposée par le parent**, qui ne peut que grandir. Combiné au §2.2, un parent auto-dimensionné hérite d'un enfant resté large après un rétrécissement.

**Fix** : ne jamais écrire le stretch dans `Desired`. Le stretch appartient à Arrange, qui le fait déjà correctement (`childCrossSize = innerCrossSize - marges`). Pour la taille du parent, utiliser la taille intrinsèque de l'enfant.

### 2.5 `ClearDirtyFlags` en O(N) à chaque frame
`EnsureRootLayout` appelle `ClearDirtyFlags(root)` **sans condition**, et c'est récursif sur tout l'arbre. Il est appelé à chaque frame pour la scène active, et aussi pour le chrome du scaffold, plus les scènes en transition. Sur un arbre de 5 000 nœuds, ça fait 5 000 lookups `ChildrenMap` par frame pour rien.

**Fix** :
- sauter si `root.Dirty == None` ;
- dans la récursion, ne descendre que dans les sous-arbres dont le flag est non nul (les flags remontent, donc un nœud propre a forcément des descendants propres, **une fois le §2.3 corrigé**) ;
- encore mieux : effacer le flag **dans** Measure/Arrange au fil de l'eau.

### 2.6 Scroll : axe incohérent
- `Measure` déduit l'horizontalité de `LayoutDirection` (`Horizontal` / `LazyHorizontal`).
- `ArrangeScrollable` utilise `scrollState.IsHorizontal`, qui vient de `Scrollable(state, isHorizontal = false)`.

Avec `Row(a, b, c).Scrollable(s)`, Measure additionne les largeurs et Arrange empile verticalement. **Fix** : déduire l'axe de `LayoutDirection` et supprimer le paramètre, ou lever une exception en cas d'incohérence.

D'autres problèmes du scroll :
- Les enfants d'un viewport sont mesurés avec `innerH` (fini) sur l'axe principal. Un conteneur scrollable devrait passer une contrainte **non bornée** sur l'axe de défilement.
- `ArrangeScrollable` ignore `FlexGrow` et `MainAxisAlignment` (par exemple, centrer un contenu plus petit que le viewport est impossible).

### 2.7 `AlignSelf` : sentinelle ambiguë
`childStyle.AlignSelf != CrossAxisAlignment.Start ? AlignSelf : parent.CrossAxisAlignment`. `Start` vaut 0, donc il veut à la fois dire « non défini » et « Start ». Un enfant **ne peut pas** demander `Start` dans un parent `Center`.

**Fix** : ajouter `Auto = 0` à l'enum (ou un `AlignSelf` nullable via un bit) et décaler les autres valeurs.

Même problème avec `Width/Height == 0` qui veut dire « auto » : une taille nulle explicite est impossible. Il faudrait une représentation `Dimension { Kind: Auto|Fixed|Percent|Fill, Value }`.

### 2.8 Fonctionnalités flex manquantes (par ordre d'utilité)
1. **FlexShrink** et gestion du débordement : aujourd'hui `freeSpace < 0` est remis à 0 et le contenu déborde sans être clippé.
2. **Min/Max width/height** : indispensable pour les boutons, cartes et champs.
3. **Retour à la ligne du texte** : `TextMeasurer(text, fontSize, typeface)` ne reçoit pas de largeur max, donc `Text()` reste sur une seule ligne, sans ellipsis.
4. **Pourcentages / `FillMaxWidth`**.
5. **Wrap** (`FlowRow`) et `Spacer` (faisable via `FlexGrow`).
6. **Baseline alignment** pour les rangées texte + icône.
7. ZStack : `MainAxis` pour X et `CrossAxis` pour Y, c'est contre-intuitif. Préférer `Alignment(horizontal, vertical)` ou un `Alignment.TopEnd` par enfant.

### 2.9 Micro-points
- `Measure` parcourt deux fois les enfants (le second passage ne sert qu'à compter les vivants). On peut fusionner.
- `MarkDirty` remonte toujours jusqu'à la racine. Ajouter un arrêt anticipé `if ((parent.Dirty & flags) == flags) break;`.
- `CenterContent()` marque `Arrange`, alors que `MainAxis()` / `CrossAxis()` marquent `Measure|Arrange` pour un effet équivalent. Harmoniser (l'alignement n'affecte que Arrange).

---

## 3. RenderSystem

### 3.1 Ce qui est bien
- Un `SKPaint` réutilisé pour les couleurs, un `SKRoundRect` réutilisé pour les clips.
- `RenderScene` applique le `SceneVisualState` (translation, échelle, rotation, opacité, clip) au niveau de la scène : propre pour les transitions.
- Culling des enfants hors viewport dans les conteneurs scrollables.
- Le texte est aligné sur l'avance typographique mesurée (`MeasuredAdvance`) et non sur les bounds d'encre : c'est correct.

### 3.2 Caches non bornés (fuites natives)
| Cache | Clé | Croissance |
|---|---|---|
| `_textBlobCache` | (texte, police, taille) | Une entrée par texte distinct affiché : compteur, horloge, saisie, listes de données. Infini. |
| `_fontCache` | (typeface, taille arrondie à 0,5) | Animation de taille de police → une entrée par pas. |
| `_shadowPaintCache` | (sigma, dx, dy, couleur) | **`WriteSelectionValue(Elevation)` anime l'élévation à chaque frame** → un `SKPaint` + un `SKImageFilter` natif **par frame d'animation**. |

**Fix** : un LRU borné (par exemple 256 blobs, 32 polices, 64 ombres) avec `Dispose` à l'éviction. Pour les ombres animées, quantifier fortement (pas de 0,5 dp) ou utiliser `SKMaskFilter.CreateBlur` sur un paint réutilisé, en mutant les paramètres sans créer de filtre.

`ClearCache()` existe mais n'est jamais appelé automatiquement : le brancher sur `OnLowMemory`.

### 3.3 Clé de cache d'ombre : collisions
```
key = (int)(sigma*10) << 48 | (int)(dx*10+5000) << 32 | (int)(dy*10+5000) << 16 | (color & 0xFFFF)
```
- `color & 0xFFFF` ne garde que **vert + bleu**. Deux ombres qui ne diffèrent que par l'alpha (ce que fait exactement l'animation d'élévation : `alpha = f(value)`, RGB = 0) obtiennent la **même clé** → la mauvaise opacité est réutilisée.
- `(dy*10+5000) << 16` déborde sur les bits de `dx` dès que la valeur dépasse 65 535 (dy > 6 053 dp, improbable). Pour `dx`, le décalage `<< 32` déborde sur `sigma` au-delà de 65 535 (idem).
- `(int)` d'une valeur négative (dx < -500 dp) produit un `long` étendu en signe qui écrase tous les bits hauts.

**Fix** : une clé `readonly record struct ShadowKey(int SigmaQ, int DxQ, int DyQ, uint Color)`.

### 3.4 Pas de rendu retenu
Tout l'arbre est re-traversé et re-émis à chaque frame, y compris pendant une simple animation de caret ou un fling. Pour une UI mobile, c'est le principal levier de performance restant.

**Suggestions (par ordre de complexité)** :
1. **Damage tracking** : n'invalider que l'union des rectangles sales (`Visual` / `Arrange`), puis `canvas.ClipRect(damage)`. Il faut une surface persistante (GL : FBO, ou une `SKSurface` hors écran).
2. **`SKPicture` par sous-arbre « propre »** (repaint boundary) : enregistrer une fois, rejouer tant que rien n'est sale. À placer automatiquement sur les items de liste, les cartes et le chrome.
3. Couches GPU pour les éléments en transition (opacité et translation sans re-raster).

### 3.5 Points divers
- **Ombres via `SKImageFilter.CreateDropShadowOnly`** : un flou gaussien est calculé à chaque draw. Pour des rectangles arrondis, `SKMaskFilter.CreateBlur` sur `DrawRoundRect` est nettement moins coûteux. On peut aussi pré-rasteriser des ombres en 9-patch.
- **`SaveLayer` pour l'opacité** de chaque entité où `Opacity < 1` : coûteux. Pour une feuille opaque (rect + texte), moduler l'alpha du paint plutôt que d'ouvrir un calque.
- **Le texte n'est pas clippé** à son content box, et il n'y a pas d'ellipsis.
- **Stretch d'overscroll** : divise par `ViewportHeight`, qui vaut 0 si le viewport est vide. C'est protégé indirectement par `IsScrollable`, mais rendre la garde explicite.
- **Le culling ignore `Visual.TranslationX/Y` et `Scale`** : un item translaté vers le viewport par une animation peut être masqué à tort. Il n'y a pas de culling hors conteneurs scrollables (hors écran au sens global).
- **Mode debug** : `entityId.ToString()` alloue à chaque frame. Acceptable en debug, mais à documenter.
- Les `canvas.Restore()` explicites du clip arrondi sont redondants avec `RestoreToCount(presentationSave)` : on peut simplifier.

---

## 4. InputSystem (pointeurs, gestes, scroll)

### 4.1 L'ordre Z du hit-test est faux (bug majeur)
`OnPointerDown` itère `for (i = EntityCount - 1; i >= 0; i--)` en supposant que l'index le plus élevé est dessiné au-dessus. Or :
1. `Compose.Column(children…)` évalue les enfants **avant** de créer le parent. **Un parent a donc un index plus grand que ses enfants.**
2. La free-list (`_freeEntityIds`) redistribue des index arbitraires après chaque destruction (lazy lists, navigation).

Conséquences :
- `Box(...).Clickable(a)` qui contient un `Button(...).Clickable(b)` : c'est la Box (index plus haut) qui reçoit le tap, **le bouton intérieur ne reçoit jamais le tap**.
- Après un recyclage, un élément situé en dessous peut intercepter le tap d'un élément au-dessus.
- Le même défaut touche la recherche de l'éditeur focalisé (L95-L104) et l'ordre de focus « Next » de l'IME (§6.4).

**Fix** : un hit-test **par parcours d'arbre en ordre de peinture inverse**. Partir de la racine de chaque scène (chrome d'abord, puis la scène active), visiter les enfants du dernier au premier, tester le sous-arbre avant le nœud, appliquer les clips et les offsets de scroll **au fil de la descente** (sans remontée d'ancêtres), et s'arrêter au premier nœud cliquable touché. Cela règle aussi le §4.2.

### 4.2 Complexité
Un `PointerDown` fait :
- une boucle « éditeurs » sur N entités ;
- `CollectScrollablesAt` sur N, avec `IsEntityInteractive` en O(S scènes) et `HitTestEntity` en O(D profondeur) × 2 (bounds + clips), chacun faisant des lookups `ScrollTable` ;
- une boucle cliquable × 2 priorités, encore sur N.

Au total environ **O(N·(S + 2D))** lookups de dictionnaire. Avec 5 000 entités, on dépasse facilement 50 000 lookups par touch-down. Le parcours d'arbre du §4.1 ramène le coût à O(nœuds sous le doigt).

`IsEntityInteractive` balaie `_sceneRecords` linéairement à chaque appel. Mettre en cache un tableau `bool[] sceneInteractive` indexé par un slot de scène, ou copier un bit `Interactive` dans `EntityState`.

### 4.3 Callbacks utilisateur exécutés sous le verrou moteur
`OnPointerUp` → `callback?.Invoke()` est appelé dans `lock (_syncRoot)`. Le code utilisateur peut naviguer (`ReplaceActiveTree`), reconstruire ou détruire des scènes, et le verrou est réentrant, donc ça « marche ». Mais :
- après le callback, le code continue avec `tappedId` / `tappedEditor` (`MapPointerForEntity`, `SelectTextWordAt`), alors que l'entité a pu être détruite ou recyclée ;
- un callback lent (I/O) bloque le thread GL, qui attend le même verrou, donc des frames sont perdues ;
- un callback qui attend le thread de rendu (`Wait`) provoque un **deadlock**.

**Fix** : mettre les actions dans une **file d'événements** (`_pendingCallbacks`) vidée **après** la sortie du verrou, comme c'est déjà fait pour `completed` dans `Refresh` et `TransitionTo`. Même chose pour `RedrawRequested?.Invoke()`, invoqué sous verrou dans plusieurs méthodes.

### 4.4 Physique dépendante du framerate et des événements
- `RecordDelta(delta)` stocke des deltas **par événement tactile**, sans horodatage. `ComputeFlingVelocity` fait une moyenne pondérée de ces deltas puis `× 1.8`. La vitesse de fling dépend donc de la fréquence d'échantillonnage du digitizer (60 / 120 / 240 Hz) et non de la vitesse réelle du doigt.
- `Velocity` est en « dp/frame » et `AdvancePhysics` avance d'un pas par `Refresh`. À 120 Hz, le défilement inertiel va **deux fois plus vite** qu'à 60 Hz, et une frame perdue ralentit le défilement.

**Fix** : échantillons `(t, pos)`, estimation de la vélocité en dp/s par régression linéaire (c'est ce que fait `VelocityTracker` sur Android), et intégration avec `dt` réel (`Stopwatch`) dans `AdvancePhysics`. Pour la décélération, utiliser une exponentielle `v *= exp(-k·dt)` ou le modèle spline d'Android `OverScroller`.

### 4.5 Gestes
- **L'appui long n'est détecté qu'au relâchement** (`OnPointerUp` compare la durée). Pas de retour pendant l'appui, pas de sélection de mot à 500 ms comme sur iOS et Android. Il faut un timer armé au `Down` et annulé au-delà du slop.
- **Pas de multi-touch** : Android fait `switch (e.Action)` au lieu de `e.ActionMasked`. Pour `ACTION_POINTER_DOWN/UP`, `e.Action` contient l'index du pointeur et ne correspond à aucun `case` (c'est ignoré, ce qui est sans danger, mais la cause est mauvaise). iOS prend `touches.AnyObject`, un doigt arbitraire en multi-touch. Il faut au minimum suivre le **pointer id** du premier doigt et ignorer les autres de façon déterministe.
- Le slop `8f` est fixe. Android fournit `ViewConfiguration.ScaledTouchSlop` : l'exposer via `NativeTunnel`.
- Pas de gestion de la souris, de la molette ni du clavier physique (Chromebook, iPad + clavier).
- `PrepareForLazyMutation(listScroll)` fait `_ = listScroll;` : un paramètre inutilisé. Soit le supprimer, soit l'utiliser pour préserver un geste lié à la liste.

### 4.6 Hit-test et transformations visuelles
`GetPaintedBounds` intègre les offsets de scroll mais **pas** `Visual.TranslationX/Y` ni `ScaleX/Y` (animations, indicateur partagé, FAB). Un élément visuellement déplacé se clique à son ancienne position. Le parcours d'arbre du §4.1 peut accumuler une matrice locale pendant la descente.

---

## 5. Compositor : Compose, listes lazy, navigation

### 5.1 API `Compose` / `XenoComponent`
**Bien** : une API fluide, des `params ReadOnlySpan<XenoComponent>` (pas d'allocation de tableau), un sentinel `None` pour le rendu conditionnel, des modificateurs qui écrivent directement dans les slabs.

**Problèmes**
- `[ThreadStatic] _engine`, alors que `Mount()` est documenté « à appeler une fois au démarrage ». `ThreadStatic` ne vaut que pour le thread appelant. Un modificateur appelé depuis un autre thread (callback réseau, `State.Value = …` déclenché en arrière-plan) lève donc une exception, ou pire, utilise un autre moteur. Il faut choisir et documenter : soit un moteur par thread (et rendre `Mount` interne), soit un moteur global plus une vérification du thread propriétaire.
- **Les modificateurs ne prennent pas le verrou**. Appelés en dehors d'une phase de build, depuis le thread UI pendant que le thread GL fait `Refresh`, ils créent une course sur les slabs, voire un `Resize` concurrent, donc un **use-after-free natif**. Il faut un garde-fou (`Debug.Assert(Monitor.IsEntered(_syncRoot))`), ou n'autoriser les mutations que via `SynchronizeTree`.
- Chaque modificateur relit `Compose.Engine` (accès `ThreadStatic` plus test de null) deux ou trois fois. On peut mettre l'engine en cache dans le struct pendant le build.
- Il n'y a ni système de thème ni styles réutilisables (couleur noire et taille 14 en dur dans `Text`).

### 5.2 Listes lazy (`LazyListState`, `RewindowLazyLists`)
**Bien** :
- **Arbres de Fenwick** (`_extentTree`, `_measuredCountTree`) pour les sommes préfixes des hauteurs mesurées et l'estimation des hauteurs inconnues par la moyenne : O(log n). C'est le bon choix.
- **Ancrage** pendant les corrections de mesure (`RecordMeasurement` ajuste `Scroll.Offset` pour que le premier item visible ne saute pas).
- Mémoire des hauteurs **par clé**, réutilisée quand une clé réapparaît.
- Construction détachée de la nouvelle fenêtre, puis publication. En cas d'exception, l'ancienne fenêtre reste valide.

**Problèmes**
- **Aucun recyclage** : à chaque changement de fenêtre, *tous* les items courants sont détruits (`DestroyEntity`) et *tous* les items de la nouvelle fenêtre reconstruits, même si 15 items sur 16 restent visibles. En scroll continu, la fenêtre change très souvent, donc création et destruction massives, appels à `ItemBuilder` (code utilisateur), sans compter le coût en O(n²) de `List.Remove` (§1.3).
  - **Fix** : faire un diff entre `[oldFirst, oldLast)` et `[first, last)`. Garder les items de l'intersection (par index ou par clé), ne construire que les nouveaux, ne détruire que ceux qui sortent. En plus, prévoir un **pool** de sous-arbres par type d'item pour réutiliser les slots.
- **Code utilisateur exécuté dans la frame et sous verrou** (`ItemBuilder` pendant `Refresh`) : un item lent fait sauter des frames. Il faudrait au minimum un budget temps par frame et une pré-construction hors écran.
- Jusqu'à **4 passes** Measure + Arrange de la racine par frame (`while (RewindowLazyLists() && lazyPasses++ < 4)`). C'est acceptable si la §2.3 et la §2.5 sont corrigées (seuls les chemins sales sont recalculés), coûteux sinon.
- `ResolveLazyListState` alloue deux chaînes interpolées par appel et par reconstruction. Utiliser une clé `record struct (string File, int Line, string Member, int Occurrence)`, et **purger** les états non revus après N reconstructions.
- `RecordMeasurement` est indexé par `childPosition` dans `children` alors que `lazyNode.Items` exclut les `None`. L'alignement est correct seulement si le conteneur lazy n'a **aucun autre enfant** que les items. Il faut l'imposer (assert).

### 5.3 Navigation et scènes
**Bien** : des scènes retenues (`MountRetainedScene` / `ActivateRetainedScene`), des transitions évaluées en données (`SceneVisualState`, piste numérique), une sélection animée sans reconstruction du chrome (`BeginNavigationSelection`), l'annulation propre des transitions concurrentes, et `completed` invoqué hors verrou.

**Problèmes**
- Les `_sceneRecords` sont parcourus linéairement (`IsEntityInteractive`, `SetSceneInteractive`, `FindSceneRecordIndexByRoot`). Avec peu de scènes ça va, mais ces fonctions sont appelées **par entité** dans les boucles d'input et de scroll. Indexer par `sceneId → slot` (dictionnaire ou tableau).
- `SceneRecord.Generation = (uint)sceneId` n'apporte aucune information. Soit supprimer le champ, soit l'utiliser vraiment.
- `ReplaceActiveTree` reconstruit **toute la page** à chaque `Rebuild()`. Il n'y a ni réconciliation ni diff : l'état éphémère des widgets (focus, scroll non persistant, animations en cours) est perdu, et toutes les entités sont détruites puis recréées. Pour l'instant, c'est le modèle assumé (« l'état vit dans les champs de la page »). À terme : un **diff par clé** ou des **sous-scènes invalidables** (recomposition locale à la Compose).
- `XenoEngine.Refresh` calcule `logicalWidth/Height` à trois endroits (transition, `RefreshCore`, chrome). Factoriser dans une struct `FrameContext` calculée une seule fois par frame.

### 5.4 Réactivité (`State<T>`, `Subscribe`)
- `State<T>` n'est pas thread-safe et `OnChanged` est synchrone. `Subscribe → OnUpdate` prend le verrou moteur : correct, mais la mise à jour s'applique **immédiatement** pour chaque `set`. Dix `set` dans un callback donnent dix mises à jour. **Suggestion** : marquer sale et **coalescer** jusqu'à la prochaine frame (batch), puis demander un redraw.
- Rien ne déclenche `RedrawRequested` après la mise à jour réactive dans `Compose.Text(State)` (seul `MarkDirty`). **À vérifier** : si l'état change hors d'un geste, l'écran ne se redessine qu'au prochain `Invalidate` fortuit.
- Le double suivi `_unsubscribe` (HashSet) + `_entityUnsubscribe` (liste par entité) fonctionne, mais alloue une closure, un `Action` et une `List` par abonnement. Acceptable à froid.

---

## 6. Texte et IME

### 6.1 Ce qui est très bien (`TextEditController`)
- **Snapshots immuables** `TextEditingValue(Text, Selection, Composing)` publiés sous verrou, **événement `Changed` levé hors verrou** : c'est le bon modèle pour un IME natif sur un autre thread.
- **Composition IME** : `_compositionBase` regroupe toute la composition en une seule transaction d'undo. `SetComposingText` / `CommitText` / `FinishComposition` / `SetComposingRange` couvrent les API Android `InputConnection` et iOS `UITextInput`.
- **`ExternalTextUpdatePolicy`** (accepter, différer jusqu'à la fin de la composition, rejeter) : une subtilité que peu de frameworks gèrent (Flutter a longtemps eu ce bug).
- `BeginBatchEdit` : coalescence des notifications.
- `DeleteBackward` supprime un caractère perçu par l'utilisateur, pas une unité UTF-16. `deleteSurroundingText` respecte la sémantique Android.
- Côté moteur : focus, sélection avec poignées, auto-scroll pendant la sélection, barre d'outils (Cut/Copy/Paste/All), double-tap pour sélectionner un mot, caret clignotant à 500 ms, `EnsureFocusedEditorVisible` au-dessus du clavier, géométrie du caret envoyée à l'IME (positionnement des candidats).

### 6.2 Problèmes de l'algorithme d'édition
| Problème | Détail | Suggestion |
|---|---|---|
| Graphèmes | `StringInfo.ParseCombiningCharacters` est une API **héritée**, qui ne segmente pas correctement les séquences emoji ZWJ (👨‍👩‍👧), les drapeaux ni certains clusters indiens. De plus, elle parcourt **tout le texte** à chaque Backspace (O(n)). | `StringInfo.GetNextTextElementLength` (conforme UAX #29 depuis .NET 5), en scannant seulement autour du caret. |
| Coût par frappe | `ReplaceRange` reconstruit toute la `string`, soit O(n) par caractère. | Pour les documents longs (> 10 k caractères), une rope ou un piece table. Ce n'est pas prioritaire pour des champs courts. |
| Mémoire d'undo | Chaque entrée stocke un snapshot complet : 100 × la taille du texte. | Stocker des deltas `(range, oldText, newText)`. |
| Validation | `CommitText(text, caret)` / `SetComposingText(text, caret)` ne bornent pas `caret` (**à vérifier** dans `TextSelection` / `TextEditingValue`). Les IME envoient parfois des positions hors limites. | Borner avec `Math.Clamp(caret, 0, next.Length)`. |
| `BeginBatchEdit` | `Monitor.Enter` est gardé pendant tout le scope utilisateur. Un `await` dans le scope ou un `Dispose` sur un autre thread donne une `SynchronizationLockException`. Un callback qui touche le moteur depuis le scope peut provoquer une inversion d'ordre de verrous (contrôleur → moteur, alors que le rendu prend moteur → contrôleur). | Utiliser un compteur de batch sans tenir le moniteur, ou interdire explicitement les appels moteur dans le scope. |

### 6.3 Rendu et mesure du texte
- **Deux pipelines** : `Text()` passe par `SKFont.MeasureText` + `SKTextBlob.Create` (pas de shaping HarfBuzz, pas de BiDi, pas de fallback de police), tandis que les éditeurs passent par `RichTextKitParagraphEngine`. Résultats : l'arabe et l'hébreu s'affichent dans le mauvais sens, les ligatures et le dévanagari sont cassés, et les emoji ou CJK absents de la police par défaut deviennent des carrés (tofu) dans `Text()`, mais pas dans `TextField`. **Suggestion** : passer `Text()` sur le même `ITextParagraphEngine` (avec cache de paragraphes par `(stringId, width, style)`).
- **`XenoEngine.MeasureText` crée et libère un `SKFont` natif à chaque appel**, pour chaque feuille texte sale, à chaque layout. Réutiliser le cache de polices du renderer (en le déplaçant dans un `FontCache` partagé).
- La hauteur `Descent - Ascent + Leading` n'est pas la même métrique que le centrage au rendu (`Ascent + Descent`). C'est cohérent visuellement mais mérite d'être documenté. Il n'y a pas de `lineHeight` configurable.
- **`TextAlignment.Start/End` ne tient pas compte du RTL.**
- **À vérifier** : `TextInputConfiguration.Secure` masque-t-il bien les caractères au rendu (`•`) et désactive-t-il Copy/Cut dans la barre d'outils ? Je n'ai vu aucune branche `Secure` dans `RenderSystem`.

### 6.4 Focus et actions IME
- `HandleTextInputAction(Next)` choisit l'éditeur suivant par **ordre d'index d'entité** (`OrderBy(entry => entry.Key)`). Avec la free-list et la création des enfants avant les parents, cet ordre **n'est pas** l'ordre visuel ou de composition. Il faut l'ordre de parcours de l'arbre, ou un ordre explicite `FocusOrder`.
- Plusieurs requêtes LINQ (`OrderBy`, `FirstOrDefault`, `Any`, `Reverse`) sur `TextEditors`. Elles sont à froid, donc acceptables, mais `TryBeginSelectionHandleDrag` est appelé à **chaque `PointerDown`**.
- `FocusTextEditor` dépend de `InputSystem.LastTapX/Y`, une donnée implicite écrite juste avant le callback. C'est fragile : passer les coordonnées en paramètre.
- Plateformes : `GetActiveTextInputGeometry()` est appelé **à chaque frame** après `Refresh`, et poste une closure (`Post(() => …)` / `BeginInvokeOnMainThread`) **à chaque frame**, ce qui alloue en continu. N'envoyer qu'en cas de changement (comparer avec la dernière géométrie).

---

## 7. Concurrence et cycle de vie

### 7.1 Modèle actuel
- Un seul verrou `_syncRoot` protège l'arbre. Le thread GL (`Refresh`) et le thread UI (touch, IME, navigation) se sérialisent. C'est simple et globalement correct.
- Le timer du caret tourne sur le ThreadPool, prend le verrou, puis déclenche `RedrawRequested` hors verrou (c'est bien).

### 7.2 Risques
1. Callbacks utilisateur et `RedrawRequested` exécutés **sous verrou** (§4.3).
2. Modificateurs `XenoComponent` et `GetStyle` / `GetVisual` publics **sans verrou** (§5.1).
3. `NeedsAnimationFrame` est lu sans synchronisation depuis le thread UI. C'est bénin (un booléen), mais à déclarer `volatile`.
4. **Contention** : chaque `PointerMove` attend la fin d'une frame complète (layout + rendu sous verrou). Avec un rendu lourd, la latence tactile augmente. À long terme, prévoir une file d'entrées sans verrou (ring buffer) consommée en début de frame.
5. Pas de finaliseur sur les slabs (§1.5). Sur Android, si `XenoView.Dispose(bool)` n'est pas appelé (Activity tuée), la mémoire native n'est pas libérée.

### 7.3 Suggestion d'architecture de frame
```
Thread UI  : événements → file lock-free (touch, IME, actions)
Thread GL  : [vider la file] → [appliquer les mutations + callbacks hors verrou]
             → [layout incrémental] → [rendu] → [présenter]
```
Un seul thread possède alors le monde ECS : plus de verrou dans le chemin chaud, et les invariants de `ref` des slabs sont garantis par construction.

---

## 8. Couches plateforme

### 8.1 Android (`XenoView : SKGLSurfaceView`)
| Point | Détail |
|---|---|
| `e.Action` au lieu de `e.ActionMasked` | Voir §4.5. |
| Insets IME seulement pour l'API 30+ | En dessous, le clavier recouvre les champs. Utiliser `WindowInsetsCompat` (AndroidX), qui gère les anciennes versions. |
| Densité incohérente | Le toucher divise par `ScreenDensity`, `OnSizeChanged` par `Math.Max(density, 1f)`. Sur un écran ldpi (0,75), les métriques ne correspondent plus. |
| Construction complète dans le constructeur | `InitialBuild()`, le chargement de toutes les polices, etc., sur le thread UI au démarrage, ce qui retarde le premier affichage. Prévoir un chargement paresseux ou asynchrone des assets. |
| `Invalidate()` à chaque `Move` | C'est normal. Mais `NeedsAnimationFrame` → `Invalidate()` dans `OnPaintSurface` est appelé depuis le **thread GL** : vérifier qu'il s'agit bien de `RequestRender` ou de `PostInvalidate`. |
| Pas d'`IWindowMetricsCapability` pour les découpes (notch, cutout) ni les insets latéraux | Seul le bas est pris en compte. |

### 8.2 iOS (`XenoView : UIViewController`)
- Du code mort : `OnPaintSurface` (SKCanvasView) et des commentaires `_canvasView`.
- `touches.AnyObject` en multi-touch (§4.5).
- `TouchesBegan/Moved/Ended` sur le contrôleur et non sur la vue : en cas de composition dans une hiérarchie UIKit, des gestes peuvent être perdus. Un `UIGestureRecognizer` dédié ou une sous-classe de vue serait plus robuste.
- Pas de gestion de `safeAreaInsets` (notch, home indicator) : le contenu passe sous l'encoche.
- Le clavier flottant (iPad) est ignoré, ce qui est documenté. L'évitement par caret reste à faire.

### 8.3 Duplication entre plateformes
`OnTextEditingCommandRequested` (Copy, Cut, Paste), le câblage des événements moteur, l'enregistrement des capacités et la logique géométrie + IME sont **copiés à l'identique** dans les deux `XenoView`. Il faudrait un `XenoHost` commun dans `Core`, qui reçoit des abstractions (`IPlatformSurface`, `IClipboardCapability`…), avec des adaptateurs plateforme fins.

### 8.4 `NativeTunnel`
Un registre typé de capacités, propre et extensible. Remarques :
- `Register` lève une exception si le type est déjà enregistré (`Dictionary.Add`) : pas de remplacement possible (tests, mocks). Ajouter `Replace` ou `TryRegister`.
- Le dictionnaire n'est pas thread-safe (enregistrement au démarrage seulement : à documenter).
- `IMotionPreferencesCapability.ReducedMotion` est figé au démarrage. Il n'y a pas d'événement de changement, alors que l'utilisateur peut changer le réglage pendant que l'app tourne.

---

## 9. Organisation du code et qualité

### 9.1 `XenoEngine` est une god class
2 093 lignes et 88 Ko qui mélangent : gestion des scènes, transitions de navigation et de chrome, animation de sélection, focus et sélection de texte, caret, scroll physics, lazy lists, mesure de texte, orchestration de frame, souscriptions.

**Découpage proposé** :
| Nouveau type | Responsabilités |
|---|---|
| `SceneManager` | `BuildSceneCore`, `DestroySceneCore`, `_sceneRecords`, interactivité. |
| `NavigationTransitionController` | Runtimes navigation et chrome, évaluation, completion. |
| `SelectionAnimator` | Pistes `NavigationSelection*`, interpolation. |
| `TextFocusManager` | Focus, caret, sélection, poignées, toolbar, géométrie IME. |
| `ScrollPhysicsSystem` | `UpdateScrollPhysics`, plus la §4.4. |
| `LazyListSystem` | `RewindowLazyLists`, plus le diff de fenêtre (§5.2). |
| `FrameScheduler` | `Refresh`, `FrameContext`, `NeedsAnimationFrame`, file d'événements. |
| `XenoEngine` | Façade et propriétaire du `World`. |

### 9.2 Tests
**Aucun projet de tests n'est présent.** Pour un moteur de layout et d'édition de texte, c'est le risque principal : chaque optimisation peut casser silencieusement un invariant. Priorités :
1. **Layout** : des tests de golden geometry (arbre → `Transforms` attendus), y compris après redimensionnement (§2.3) et après mutation incrémentale, en comparant le résultat incrémental à un relayout complet.
2. **`TextEditController`** : séquences IME réelles (enregistrées sur Gboard, SwiftKey et le clavier iOS pinyin ou japonais), undo/redo, graphèmes complexes.
3. **`LazyListState`** : propriétés des arbres de Fenwick (préfixes = somme naïve), ancrage, changement de clés.
4. **Hit-test** : un parent et un enfant cliquables, des ZStack, du recyclage d'index.
5. **Fuites** : un benchmark qui met à jour un `State` 10 000 fois et vérifie que `Strings.Count` et la taille des caches restent stables.
6. **BenchmarkDotNet** pour Measure, Arrange, Render (sur une `SKSurface` raster) et le hit-test avec 1 000, 10 000 et 50 000 entités.

### 9.3 Hygiène
- **Fins de ligne mélangées** (`\r\n` et `\n` dans un même fichier, visible dans `XenoEngine.cs`, `Compose.cs`, etc.). Ajouter `.gitattributes` (`* text=auto`) et `.editorconfig`.
- `XenoUI.StandardLibrary/Class1.cs` est vide.
- Une partie des docs XML est vide (`XenoUICacheMemory.Visuals` : `<summary>` vide) ou erronée (`CreateEntity` : « Creates a button… »).
- Activer `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>` et les analyzers (`CA*`, `IDE*`) dans tous les projets, ainsi que `<IsAotCompatible>` / `<IsTrimmable>` (cible iOS en NativeAOT).
- `XenoAppDiscovery.Find()` (découverte par réflexion de la sous-classe de `XenoApp`) n'est pas compatible trimming/AOT sans annotations (`DynamicallyAccessedMembers`). Un générateur de code (source generator) serait préférable. **À vérifier**.
- `XenoUI.Tooling` et `AndroidDeviceProvider` sont hors du périmètre runtime, mais les commandes `adb` lancées en sous-processus doivent échapper leurs arguments (**à vérifier**).

---

## 10. Fonctionnalités manquantes importantes
| Priorité | Fonctionnalité | Pourquoi |
|---|---|---|
| 🔴 | **Accessibilité** (TalkBack / VoiceOver) | Une UI dessinée sur canvas est **invisible** pour les lecteurs d'écran. Il faut un arbre sémantique (rôle, label, état, actions) exporté via `AccessibilityNodeProvider` (Android) et `UIAccessibilityElement` (iOS). Bloquant pour les stores dans certains contextes (secteur public, entreprise). |
| 🔴 | Shaping, BiDi et fallback de police pour `Text()` | i18n (§6.3). |
| 🟠 | Retour à la ligne, ellipsis, `maxLines` | Presque toutes les UI réelles en ont besoin. |
| 🟠 | Thème et tokens (couleurs, typographie, formes) | Il n'existe aujourd'hui que des valeurs en dur. |
| 🟠 | Safe areas (notch, home indicator, cutouts) | §8. |
| 🟡 | Animations génériques de propriétés (au-delà de la navigation) | `animate*AsState`. |
| 🟡 | Images asynchrones (réseau), décodage hors du thread UI, cache mémoire et disque | |
| 🟡 | Hot reload / inspecteur d'arbre | Productivité. |

---

## 11. Feuille de route recommandée

### Phase 1 : correction (1 à 2 semaines)
1. Hit-test par parcours d'arbre en ordre de peinture inverse, avec matrice visuelle (§4.1, §4.6).
2. Arrange et Measure : court-circuit seulement si `!dirty && rect/contraintes identiques` (§2.2, §2.3). Retirer le stretch de Measure (§2.4).
3. `Compose.Text(State)` : mise à jour de la chaîne en place (§1.6). `Clickable` doublé.
4. Clé d'ombre en struct et caches LRU bornés, branchés sur `OnLowMemory` (§3.2, §3.3).
5. Axe de `Scrollable` déduit de `LayoutDirection` (§2.6). `AlignSelf.Auto` (§2.7).
6. Android : `ActionMasked` et suivi du pointer id. iOS : un seul doigt suivi (§4.5).
7. Ordre de focus `Next` par parcours d'arbre (§6.4). Borner le caret de l'IME.
8. **Créer le projet de tests** et y verrouiller chacun de ces correctifs.

### Phase 2 : performance (2 à 4 semaines)
1. `ClearDirtyFlags` incrémental (§2.5). Arrêt anticipé de `MarkDirty`.
2. Hiérarchie intrusive à la place de `ChildrenMap` (§1.3).
3. Masque de composants + bits Scroll/Editor/Clickable : supprimer les lookups de dictionnaire du chemin chaud (§1.2, §1.4).
4. Diff de fenêtre et pool dans les lazy lists (§5.2).
5. `MeasureText` sans allocation (cache de polices partagé). Géométrie IME postée seulement sur changement.
6. Physique et vélocité basées sur le temps (§4.4).
7. Callbacks et redraw hors verrou via une file d'événements (§4.3).
8. Benchmarks de référence avant et après.

### Phase 3 : architecture (1 à 3 mois)
1. Découpage de `XenoEngine` (§9.1). `XenoHost` commun aux plateformes (§8.3).
2. Rendu retenu : repaint boundaries en `SKPicture` et damage rects (§3.4).
3. Pipeline texte unifié (RichTextKit/HarfBuzz) pour `Text()` et `TextField`, avec BiDi et fallback (§6.3).
4. Arbre d'accessibilité (§10).
5. Modèle « un thread propriétaire du World » avec file d'entrées lock-free (§7.3).
6. Layout : min/max, shrink, wrap, pourcentages, baseline (§2.8).
7. Reconstruction incrémentale (diff par clé ou recomposition locale) à la place du `ReplaceActiveTree` complet (§5.3).

---

## 12. Conclusion
XenoUI a des fondations **remarquablement sérieuses** pour un projet personnel : un ECS en mémoire native, des générations d'entités, des scènes retenues, des transitions pilotées par les données, des listes virtualisées à arbres de Fenwick, et un contrôleur de texte qui gère correctement la composition IME (ce que beaucoup de frameworks établis ont mis des années à faire).

Les problèmes relevés sont surtout de deux natures :
1. **Des invariants incrémentaux incomplets** (dirty flags sans contraintes, ordre Z implicite par index, caches sans politique d'éviction). Ils se corrigent localement et se verrouillent par des tests.
2. **Une dette de structure** (god class, hiérarchie en dictionnaire, lookups dans le chemin chaud, pas de tests). Elle limite la montée en charge et la vitesse d'évolution.

Une fois la phase 1 faite et couverte par des tests, le projet a une base saine pour viser des listes de 10 000 items à 120 Hz.

