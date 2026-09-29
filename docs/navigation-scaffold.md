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

Il n’est pas nécessaire d’appeler `Navigate<HomePage>()` : la première destination devient la racine initiale. `Automatic` choisit BottomBar sous 600 dp, Rail de 600 à 839 dp et Drawer permanent à partir de 840 dp. Changer de classe de fenêtre recompose uniquement le chrome et relayout les roots si leur viewport utile change ; aucune destination n’est recomposée.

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
FloatingActionButton = context => context.ActivePage is HomePage
    ? NavigationFab.Standard(new IconDef("\uf067", Font), () => context.Select(1))
    : XenoComponent.None
```

`NavigationFab.Standard` et `NavigationFab.Extended` fournissent les deux présentations V1. `FabPlacement` choisit `BottomEnd` ou `BottomCenter`; un slot peut toujours remplacer entièrement le rendu.

`ChromeTransition` anime le remplacement d’un chrome personnalisé avec le même pipeline compilé et zéro-allocation que les scènes de navigation :

```csharp
ChromeTransition = NavTransition.Create()
    .Enter(x => x.Opacity(0, 1).Scale(0.965f, 1))
    .Exit(x => x.Opacity(1, 0).Scale(1, 1.025f))
    .Duration(210)
    .Build()
```

Les slots sont appelés uniquement sur le cold path. Les composants standard mettent leur sélection à jour directement dans les slabs, sans recomposer le chrome. Un slot personnalisé ou un FAB dépendant de `ActivePage` peut être recomposé lors d’un changement structurel de sélection ; cette opération ne touche jamais les scènes de destination. L’ancien et le nouveau chrome restent montés pendant `ChromeTransition`, mais le hot path ne fait qu’évaluer leurs tracks numériques et seul le nouveau chrome participe au hit-testing.

## Quelle opération reconstruit quoi ?

1. **Recomposition du chrome** : concerne BottomBar/Rail/Drawer/FAB lors d’un changement adaptatif ou d’un slot personnalisé dépendant de la page. Les roots de contenu restent intacts.
2. **Activation d’une destination existante** : sélectionne son root retained, met à jour l’interactivité et lance les tracks. Aucun `Body()` ni layout si son viewport est inchangé.
3. **Première composition lazy** : le premier accès à une destination appelle une seule fois le `Body()` de sa page racine et monte sa scène.
4. **Push/pop de la pile active** : un push monte une nouvelle scène de détail au-dessus de la précédente ; un pop réactive la scène précédente puis libère uniquement le détail retiré.
5. **Reconstruction explicite de page** : seule une demande structurelle de cette page remplace sa scène active. Les autres destinations et le chrome standard ne changent pas.

## Cycle de vie

`XenoApp` expose `OnStart`, `OnForeground`, `OnBackground`, `OnLowMemory` et `OnDispose`. `XenoPage` expose `OnCreate`, `OnActivated`, `OnDeactivated` et `OnDestroy`. Les callbacks de page ne changent qu’au commit de la navigation ; une scène simplement en cours d’entrée/sortie n’est pas présentée publiquement comme un nouvel état de lifecycle. Quitter un onglet produit `OnDeactivated`, pas `OnDestroy` : sa scène reste montée.

## Limites V1

Le Drawer est permanent. Ne sont pas encore fournis : drawer modal gestuel, predictive back complet, deep links, restauration après terminaison du processus, shared elements, résultats typés, multi-pane, Snackbar, dialogs et bottom sheets. L’animation chorégraphiée des éléments d’une page est une dette séparée ; elle réutilisera l’horloge et les tracks sans entrer dans le moteur de navigation V1.
