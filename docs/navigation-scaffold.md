# Navigation et NavigationScaffold

[Accueil](../README.md) · [Index docs](README.md) · [Guide développeur](developer-guide.md) · [Architecture des scènes](architecture/navigation-and-scenes.md)

`NavigationScaffold` ajoute une navigation principale adaptative sans remplacer la pile historique. Une destination possède sa propre pile ; `Navigate<TPage>()` pousse toujours dans la pile sélectionnée. Les instances de `XenoPage`, `ScrollState`, `LazyListState` et `TextEditController` restent persistantes.

## Configuration minimale

```csharp
public sealed class App : XenoApp
{
    private const string Font = "Font Awesome 5 Free-Solid-900";

    private readonly NavigationScaffoldState _navigation = new(
        NavigationDestination.For<HomePage>("Home", new IconDef("\uf015", Font)),
        NavigationDestination.For<SearchPage>("Search", new IconDef("\uf002", Font)),
        NavigationDestination.For<ProfilePage>("Profile", new IconDef("\uf007", Font)))
    {
        Mode = NavigationMode.Automatic,
        DestinationTransition = NavTransitions.FadeThrough(),
        ReselectionBehavior = NavigationReselectionBehavior.PreserveStack
    };

    public override void OnStart()
    {
        Page<HomePage>();
        Page<SearchPage>();
        Page<ProfilePage>();
        Page<DetailsPage>();
        UseNavigationScaffold(_navigation);
    }
}
```

Il n’est pas nécessaire d’appeler `Navigate<HomePage>()` : `InitialDestinationIndex` (0 par défaut) désigne la destination initiale. `Automatic` choisit BottomBar sous 600 dp, Rail de 600 à 839 dp et Drawer modal à partir de 840 dp. Changer de classe de fenêtre recompose uniquement le chrome et relayout les roots si leur viewport utile change ; aucune destination n’est recomposée.

Une destination est composée paresseusement lors de sa première sélection. Une fois montée, elle conserve exactement le même root ECS, ses handles, son scroll, sa fenêtre lazy et ses contrôleurs texte. Revenir sur une destination déjà visitée ne rappelle pas `Body()`.

## Transitions entre destinations

Les transitions principales sont indépendantes des transitions push/pop :

```csharp
private readonly NavigationScaffoldState _navigation = new(...)
{
    DestinationTransition = NavTransitions.FadeThrough()
};

// Cold path : les deux transitions sont déjà compilées avant la première frame.
_navigation.TransitionFromTo<HomePage, SearchPage>(
    forward: NavTransitions.SlideHorizontal(),
    backward: NavTransitions.SlideHorizontalBack());
```

Sans paire explicite, l’ordre des destinations détermine le sens : la transition configurée est utilisée vers l’avant et son inverse compilé vers l’arrière. Une sélection n’exécute aucun slot dans la boucle de frame.

## Navigation secondaire et Back

Les API existantes restent valides :

```csharp
Navigate<DetailsPage>();
GoBack();
bool consumed = TryGoBack();
```

Depuis une page, `Navigate<DetailsPage>()` pousse le détail dans la pile de la destination active. Android délègue au système uniquement lorsque `TryGoBack()` retourne `false`.

### Retour à la racine : conventions de plateforme

`RootBackBehavior` vaut `PlatformDefault`. Le host fournit la convention via `INavigationPlatformCapability` dans NativeTunnel, sans types Android/UIKit dans Core :

- Android : fermer le drawer modal, dépiler les détails, puis revenir à la destination initiale avant de déléguer la sortie au système.
- iOS : fermer le drawer ou dépiler les détails ; une racine ne déclenche pas de changement d'onglet ni de sortie simulée.
- Host sans capacité : comportement `Exit` (le framework retourne `false`, il ne ferme pas lui-même l'application).

Le clavier reste géré par l'IME natif avant le callback de navigation Android. Le retour vers la destination initiale restaure sa pile existante, y compris un détail encore ouvert, sans la vider ni recomposer sa page.

```csharp
private readonly NavigationScaffoldState _navigation = new(...)
{
    InitialDestinationIndex = 0,
    RootBackBehavior = NavigationRootBackBehavior.PlatformDefault
};
```

Les alternatives explicites sont `Exit`, `ReturnToInitialDestination` et `PreviousDestination`. Cette dernière conserve un historique MRU sans doublons, borné au nombre de destinations : Retour consomme cet historique sans y enregistrer son propre changement. Un changement d'onglet n'ajoute jamais une page dans une pile de détails. `CanGoBack` inclut la politique de racine, afin que le host Android enregistre son callback au bon moment.

Une sélection via le chrome **ou** `SelectDestination()` ferme le drawer modal, y compris lors de la resélection. Les animations interactives de bord, le predictive Back complet, le drawer permanent et le pont d'accessibilité de navigation ne sont pas encore implémentés ; les transitions actuelles sont temporelles, non pilotées par un geste. Le bouton hamburger ☰ est le déclencheur du drawer, pas une destination de navigation.

### Hamburger avec navigation par onglets

`EnableModalDrawer = true` permet d'ouvrir le drawer explicitement en mode BottomBar ou Rail. Depuis une `XenoPage`, relier le bouton ☰ à `OpenNavigationDrawer()` ; depuis l'application, la même méthode publique est disponible. Le panneau modal remplace temporairement le chrome interactif, recouvre le contenu et masque le FAB. La fermeture restaure la présentation adaptative ; la page et sa pile ne sont pas reconstruites. Les slots du chrome peuvent être recomposés à l'ouverture/fermeture, sur le cold path uniquement.

```csharp
private readonly NavigationScaffoldState _navigation = new(...)
{
    EnableModalDrawer = true,
    DrawerOpenTransition = DrawerTransitions.Open(DrawerSlideDirection.FromLeft),
    DrawerCloseTransition = DrawerTransitions.Close(DrawerSlideDirection.FromLeft)
};

// Dans Body() d'une page :
Compose.Box(44, 44, Compose.Icon(new IconDef("\uf0c9", iconFont), 19))
    .CenterContent().Clickable(OpenNavigationDrawer);
```

Le SampleApp montre ce parcours dans les en-têtes Home, Gallery, People et Lab : ☰ → panneau « Xeno Studio » → sélection d'une destination ou fermeture par croix, tap extérieur ou Retour Android. Le drawer conserve les mêmes destinations que la BottomBar.

Validation du 5 octobre 2026 : 108/108 tests Core passent, dont un test pixel → hit-testing sur une destination du drawer. Le SampleApp Release compile sans avertissement ni erreur et a été déployé sur le Galaxy A15 : ouverture depuis Home, sélection de Gallery, réouverture depuis Gallery et fermeture par Retour confirmées. Le paquet final corrige le dégagement de l'en-tête sous la barre système ; ouverture et fermeture par tap extérieur ont également été vérifiées visuellement. Ce parcours n'est pas une validation physique iOS/tablette ni des gestes de bord.

Une opération peut remplacer la transition :

```csharp
Navigate<DetailsPage>(NavTransitions.SlideHorizontal());

Navigate<DetailsPage>(new NavigationOptions
{
    Transition = NavTransitions.SlideVertical(320),
    PopTransition = NavTransitions.Fade(220)
});
```

La priorité est : option de l’opération, paire source/cible, page cible, `PlatformDefault`. `DestinationTransition` ne s’applique qu’aux changements BottomBar/Rail/Drawer. Une application peut définir les deux niveaux intermédiaires dans `OnStart()` :

```csharp
TransitionFor<DetailsPage>(NavTransitions.ScaleFade());
TransitionFromTo<HomePage, DetailsPage>(NavTransitions.SlideHorizontal());
```

## Transition personnalisée

Le builder s’exécute une fois sur le cold path et produit des tracks contigus. Aucune lambda n’est rappelée pendant les frames :

```csharp
var transition = NavTransition.Create()
    .Enter(scene => scene
        .TranslateX(1, 0, NavEasing.Emphasized)
        .Opacity(0.4f, 1))
    .Exit(scene => scene
        .TranslateX(0, -0.18f)
        .Opacity(1, 0.8f))
    .Duration(300)
    .Build();
```

Les propriétés animables V1 incluent translation, échelle, opacité, rotation, pivot, clip normalisé, rayon et élévation. Les presets utilisent le même pipeline public.

Une easing développeur est échantillonnée en LUT pendant `Build()` et n’est jamais rappelée par le hot path :

```csharp
.Enter(scene => scene.Animate(
    NavAnimatedProperty.TranslationX, 1, 0,
    easing: t => 1 - MathF.Pow(1 - t, 4),
    samples: 129))
```

## Slots de présentation et FAB

`BottomBar`, `NavigationRail` et `PermanentDrawer` remplacent entièrement la présentation correspondante. Le contexte fournit les destinations, la sélection, le mode, la classe de fenêtre, la page active et `Select(index)`. Le framework garde la propriété du comportement et des piles.

```csharp
BottomBar = context =>
{
    var icon = Icon(context.Destinations[0].Icon, 18);
    var label = Text(context.Destinations[0].Label, 11);
    var surface = Column(icon, label).Clickable(() => context.Select(0));

    // Enregistre une seule fois les entités que le runtime animera ensuite.
    return context.RegisterItem(0, surface, icon, label);
},
FloatingActionButton = context =>
{
    var fab = NavigationFab.Standard(new IconDef("\uf067", Font),
        () => context.Select(1));
    return context.RegisterFab(fab, 0); // visible uniquement sur Home
}
```

`NavigationFab.Standard` et `NavigationFab.Extended` fournissent les deux présentations V1. `FabPlacement` choisit `BottomEnd` ou `BottomCenter`; un slot peut toujours remplacer entièrement le rendu.

La transition de destination et celle de sélection sont indépendantes :

```csharp
DestinationTransition = NavTransitions.SlideHorizontal(),
BottomBarSelectionTransition = NavigationSelectionTransition.Create()
    .Surface(x => x
        .BackgroundColor(0x00000000, 0xFF29274D)
        .Scale(0.94f, 1)
        .CornerRadius(14, 22))
    .Icon(x => x
        .Scale(0.88f, 1)
        .ForegroundColor(0xFF98A2BD, 0xFFFFFFFF))
    .Label(x => x.Opacity(0.65f, 1))
    .Fab(x => x.Opacity(0, 1).Scale(0.8f, 1))
    .Duration(260)
    .Easing(NavEasing.Emphasized)
    .Build(),
RailSelectionTransition = NavigationSelectionTransitions.FadeScale(),
DrawerSelectionTransition = NavigationSelectionTransitions.SlideHighlight()
```

Les rôles enregistrables sont `surface`, `indicator`, `icon`, `label` et `badge`. Un indicateur mobile unique peut être enregistré avec `context.RegisterSharedIndicator(indicator)`, puis configuré avec `.SharedIndicator(x => x.MatchSelectedBounds())` : sa position et sa taille suivent les bounds arrangés des items, y compris en RTL et avec des items de tailles différentes. Les propriétés disponibles sont translation, échelle, opacité, rayon, élévation, couleur de fond et couleur de premier plan. Un easing développeur est compilé en LUT pendant `Build()`.

La résolution suit l’ordre paire source/destination, destination cible, mode BottomBar/Rail/Drawer, puis `SelectionTransition`. `ReducedMotion = true` applique immédiatement l’état final sans supprimer les changements de couleur ou d’accessibilité. Android (`animator_duration_scale`) et iOS (`UIAccessibility.IsReduceMotionEnabled`) alimentent automatiquement cette préférence via `NativeTunnel`.

Les slots sont appelés uniquement sur le cold path initial ou lors d’un changement structurel. Une modification de `SelectedIndex` conserve le même root, les mêmes générations ECS et les mêmes callbacks. Le hot path parcourt seulement des tracks contigus et écrit les valeurs dans les slabs. Une interruption repart des valeurs visuelles courantes. Les transforms de présentation ne modifient jamais les bounds de hit-testing ; un FAB masqué est aussi désactivé logiquement afin de ne créer aucune zone tactile invisible.

`ChromeTransition` reste disponible pour un véritable remplacement structurel, par exemple BottomBar → Rail → Drawer. Il n’est jamais utilisé lors d’une simple sélection.

## Quelle opération reconstruit quoi ?

1. **Recomposition du chrome** : concerne uniquement un changement adaptatif BottomBar/Rail/Drawer ou une modification structurelle explicite. Les roots de contenu restent intacts.
2. **Activation d’une destination existante** : sélectionne son root retained, met à jour l’interactivité et lance les tracks. Aucun `Body()` ni layout si son viewport est inchangé.
3. **Première composition lazy** : le premier accès à une destination appelle une seule fois le `Body()` de sa page racine et monte sa scène.
4. **Push/pop de la pile active** : un push monte une nouvelle scène de détail au-dessus de la précédente ; un pop réactive la scène précédente puis libère uniquement le détail retiré.
5. **Reconstruction explicite de page** : seule une demande structurelle de cette page remplace sa scène active. Les autres destinations et le chrome standard ne changent pas.

## Cycle de vie

`XenoApp` expose `OnStart`, `OnForeground`, `OnBackground`, `OnLowMemory` et `OnDispose`. `XenoPage` expose `OnCreate`, `OnActivated`, `OnDeactivated` et `OnDestroy`. Les callbacks de page ne changent qu’au commit de la navigation ; une scène simplement en cours d’entrée/sortie n’est pas présentée publiquement comme un nouvel état de lifecycle. Quitter un onglet produit `OnDeactivated`, pas `OnDestroy` : sa scène reste montée.

## Limites V1

Le Drawer est permanent. Ne sont pas encore fournis : drawer modal gestuel, predictive back complet, deep links, restauration après terminaison du processus, shared elements, résultats typés, multi-pane, Snackbar, dialogs et bottom sheets. L’animation chorégraphiée des éléments d’une page est une dette séparée ; elle réutilisera l’horloge et les tracks sans entrer dans le moteur de navigation V1.
