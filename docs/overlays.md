# Overlays : Snackbar, Alert, Dialog, Popup, BottomSheet, TopBar

Les overlays sont des scènes indépendantes dessinées **au-dessus de la page et de la barre de
navigation**. Ils sont animés, empilables, et — quand ils sont modaux — ils prennent le contrôle de
l'entrée (la page dessous ne reçoit plus aucun toucher) et du bouton Retour.

## Widgets prêts à l'emploi

| Widget | Rôle | Modal | Animation par défaut |
|---|---|---|---|
| `Snackbar.Show(app, "Message", options)` | Message court, action optionnelle, disparaît seul | non | glisse depuis le bord + fondu |
| `Alert.Show(app, titre, message, "OK", onConfirm, "Annuler")` | Message avec 1 à 3 boutons | oui | zoom |
| `Dialog.Show(app, h => contenu)` | Carte centrée avec n'importe quel contenu | oui | zoom |
| `Popup.ShowMenu(app, items)` / `Popup.Show(app, h => contenu)` | Panneau ancré à l'élément tapé (menus) | oui, sans voile | zoom |
| `BottomSheet.Show(app, h => contenu)` | Panneau qui monte du bas | oui | glisse vers le haut |
| `TopBar("Titre", options)` | Barre d'application du scaffold (pas un overlay) : voir [Barre du haut](navigation-scaffold.md#barre-du-haut-topbar) | — | — |

Dans une page, `app` est `Application`. `h` est le `OverlayHandle` : `h.Dismiss()` ferme l'overlay.

```csharp
Snackbar.Show(Application, "Photo supprimée", new SnackbarOptions
{
    ActionLabel = "Annuler", OnAction = Restore,
    Duration = TimeSpan.FromSeconds(5),               // null = jusqu'à fermeture
    Background = 0xFF1B5E20,                          // couleurs, rayon, élévation, marges…
    Animation = OverlayAnimation.Scale(200),          // n'importe quelle OverlayAnimation
});

Alert.Show(Application, "Supprimer ?", "Action irréversible.", "Supprimer",
    onConfirm: Delete, dismissLabel: "Annuler",
    options: new AlertOptions { Destructive = true });

Button("Plus", () => Popup.ShowMenu(Application,
    new PopupItem("Renommer", Rename),
    new PopupItem("Supprimer", Delete, Destructive: true)));

BottomSheet.Show(Application, h => Column(Text("Partager", 20),
    Button("Copier le lien", () => { Copy(); h.Dismiss(); })).Gap(12));

// TopBar : slot du scaffold, la page implémente ITopBarPage (voir navigation-scaffold.md)
new NavigationScaffoldState(...) { TopBar = TopBars.ForActivePage }
```

Un nouveau snackbar remplace celui à l'écran (`Group`). Un popup s'ouvre sous l'élément tapé en
dernier, au-dessus s'il n'y a pas de place, toujours dans l'écran.

Sur tablette, `Dialog` (560 dp), `Alert` (400 dp), `Snackbar` (560 dp) et `BottomSheet` (640 dp) ont une
largeur maximale et restent centrés ; sur téléphone ils occupent la largeur disponible.

## Animations

`OverlayAnimation` décrit l'entrée et la sortie du panneau (le voile s'estompe avec le même progrès) :

- `Fade`, `Scale`, `SlideUp`, `SlideDown`, `SlideStart`, `SlideEnd`, `None`
- `.WithFade()`, `.WithDuration(entrée, sortie)`, `.WithEasing(NavEasing.Emphasized)`
- `Custom(NavTransition)` : réutilise le builder des transitions de navigation
  (`Enter(...)` joue à l'ouverture, `Exit(...)` à la fermeture, translations en dp).

Le mouvement réduit du système remplace toute animation par `None`.

## Overlay sur mesure

```csharp
Application.Overlays.Show(h => MyCard(h.Dismiss), new OverlayOptions
{
    Placement = OverlayPlacement.Top,   // Center, Top, Bottom, Start, End, Fill, Anchored
    Modal = false,
    AutoDismiss = TimeSpan.FromSeconds(3),
    FillWidth = true, MaxWidth = 480, Margin = 16,
    AvoidNavigationBar = true,
    Animation = OverlayAnimation.SlideDown(),
    Closed = () => { },
});
```

## Comportement

- **Retour** : ferme l'overlay du dessus s'il est modal ou `DismissOnBack`; un modal non
  fermable avale le Retour. `CanGoBack` tient compte des overlays.
- **Entrée** : un overlay modal rend inertes la page, la barre de navigation, le tiroir et les overlays
  du dessous. Un toucher sur le voile ferme l'overlay (`DismissOnScrimTap`) ; un toucher sur le panneau
  n'atteint jamais le voile.
- **Reconstruction** : `Rebuild()` de la page ne touche pas aux overlays ouverts.
- **Android** : `Dialog` est aliasé par le SDK (`Android.App.Dialog` existe déjà).

## iOS

- Il n'y a pas de bouton Retour système : un overlay se ferme par son voile, son geste de glissement ou un
  bouton ; `DismissOnBack` n'a pas d'effet.
- La zone sûre est prise en compte : `BottomSheet` ajoute la zone du home indicator à son padding bas, et la
  `TopBar` du scaffold grandit de la zone sous la barre d'état ou l'encoche
  (`NativeWindowMetrics.SafeAreaTop`, `NavigationPresentationContext.SafeAreaTop`). Sur Android la fenêtre
  démarre sous la barre d'état : la valeur est 0 et rien ne change.
- Les notifications des overlays (fermeture, `Closed`, rafraîchissement de l'écran) sont toujours livrées
  sur le thread UI, y compris pour la fermeture automatique d'un snackbar (minuteur).
- Le projet `XenoUI.Platforms` compile pour `net10.0-ios` ; l'application d'exemple ne se construit pas
  depuis Windows (il faut un Mac), donc la page n'a pas été lancée sur un iPhone ou un simulateur.

## Glisser pour fermer

`OverlayOptions.SwipeToDismiss` (`Down`, `Up`, `Start`, `End`, `Horizontal`) ferme l'overlay quand on
tire son panneau : le panneau suit le doigt, le voile s'estompe, puis l'overlay part (au-delà d'un tiers
de sa taille ou après un jet) ou revient en place. Un toucher sans mouvement atteint toujours le contenu ;
le geste est ignoré s'il commence sur un contenu défilant. `BottomSheet` (vers le bas, `SwipeToDismiss`)
et `Snackbar` (de côté, `SwipeToDismiss`) l'activent par défaut.

## Placement ancré

Un popup suit son ancre : l'élément tapé en dernier tant qu'il existe (ou le rectangle explicite
d'`OverlayOptions.Anchor`). Il est replacé quand l'ancre bouge, que le panneau change de taille ou que la
fenêtre change (rotation, clavier). Si l'élément a été détruit par une reconstruction de la page, le popup
garde la dernière position connue.
