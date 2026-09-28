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
        Transition = NavTransitions.FadeThrough(),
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

Il n’est pas nécessaire d’appeler `Navigate<HomePage>()` : la première destination devient la racine initiale. `Automatic` choisit BottomBar sous 600 dp, Rail de 600 à 839 dp et Drawer permanent à partir de 840 dp. Changer de classe de fenêtre ne recrée aucune pile.

## Navigation secondaire et Back

Les API existantes restent valides :

```csharp
Navigate<DetailsPage>();
GoBack();
bool consumed = TryGoBack();
```

Depuis une page, `Navigate<DetailsPage>()` pousse le détail dans la pile de la destination active. Android délègue au système uniquement lorsque `TryGoBack()` retourne `false`.

Une opération peut remplacer la transition :

```csharp
Navigate<DetailsPage>(NavTransitions.SlideHorizontal());

Navigate<DetailsPage>(new NavigationOptions
{
    Transition = NavTransitions.SlideVertical(320),
    PopTransition = NavTransitions.Fade(220)
});
```

La priorité est : option de l’opération, paire source/cible, page cible, Scaffold, `PlatformDefault`. Une application peut définir les deux niveaux intermédiaires dans `OnStart()` :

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
FloatingActionButton = context => context.ActivePage is HomePage
    ? NavigationFab.Standard(new IconDef("\uf067", Font), () => context.Select(1))
    : XenoComponent.None
```

`NavigationFab.Standard` et `NavigationFab.Extended` fournissent les deux présentations V1. `FabPlacement` choisit `BottomEnd` ou `BottomCenter`; un slot peut toujours remplacer entièrement le rendu.

Les slots sont appelés uniquement pendant la composition. Ils ne sont jamais exécutés par la boucle d’animation.

## Cycle de vie

`XenoApp` expose `OnStart`, `OnForeground`, `OnBackground`, `OnLowMemory` et `OnDispose`. `XenoPage` expose `OnCreate`, `OnActivated`, `OnDeactivated` et `OnDestroy`. Les callbacks de page ne changent qu’au commit de la navigation ; une scène simplement en cours d’entrée/sortie n’est pas présentée publiquement comme un nouvel état de lifecycle.

## Limites V1

Le Drawer est permanent. Ne sont pas encore fournis : drawer modal gestuel, predictive back complet, deep links, restauration après terminaison du processus, shared elements, résultats typés, multi-pane, Snackbar, dialogs et bottom sheets. L’animation chorégraphiée des éléments d’une page est une dette séparée ; elle réutilisera l’horloge et les tracks sans entrer dans le moteur de navigation V1.
