# Navigation, scènes ECS et chemin de frame

[Architecture](README.md) · [Runtime](runtime.md) · [API NavigationScaffold](../navigation-scaffold.md) · [Décisions V1](decisions-v1.md)

## Invariant central

Une transition ne recompose pas les pages à chaque frame. Pour la navigation principale, le cold path construit une destination uniquement lors de sa première ouverture, puis les sélections suivantes publient deux roots déjà montés. Le hot path ne fait qu’évaluer des valeurs et dessiner les deux scènes.

```text
ScaffoldSceneHost
├── ScaffoldChromeScene        identité stable pour les composants standard
└── DestinationSceneRecord[]
    ├── pile Home retained
    ├── pile Search retained
    └── pile Profile retained
```

Le chrome et les contenus ont des owners ECS distincts. Le renderer dessine le contenu actif puis le chrome. L’InputSystem donne la priorité au chrome et n’accepte que la destination entrante ; les coordonnées de hit-test sont inversées avec la même `SceneVisualState` que le renderer.

```text
NavTransitionBuilder → NavTransition immuable → AnimationTrack[]
                                              ↓ frame
                                 SceneVisualState (struct)
```

Les entités portent `SceneId` et `Generation`. Un `EntityHandle` associe l’index de slab et sa génération afin de rejeter un callback tardif après recyclage. Une table contiguë de `SceneRecord` décrit chaque root et un registre dense conserve les entités possédées par scène. La destruction d’une scène ne vide ni les autres scènes ni les caches de fonts/images de durée de vie engine.

## Transaction de navigation

1. Résoudre la pile et la transition sur le cold path.
2. Retrouver le root retained ou composer la scène une seule fois dans un scope `Compose` lié au thread.
3. Mesurer/arranger uniquement si ce root n’a jamais vu ce viewport.
4. Publier le root entrant et rendre le sortant non interactif.
5. Évaluer translation, scale, rotation, clip et opacité dans les slabs/structs.
6. Au commit, conserver la destination sortante inactive. Lors d’un pop, détruire uniquement l’entrée de détail retirée.

Une nouvelle sélection pendant une transition annule la présentation intermédiaire sans faux callback lifecycle. Les scènes de destination restent montées ; une entrée explicitement retirée de pile libère ses callbacks avec ses entités.

## Cold path et hot path

Cold path autorisé : `Body()`, slots Scaffold/FAB, validation, compilation des transitions, création de piles, entités, callbacks, paragraphes et chargement d’assets.

Hot path de transition : horloge monotone, progression, boucle linéaire sur les tracks, interpolation, mise à jour de `SceneVisualState`, rendu Skia, hit-test transformé et demande de frame suivante. Aucun `Body()`, LINQ, collection temporaire, delegate développeur, asset ou compilation de transition ne doit y entrer.

La virtualisation peut déclencher une mutation structurelle lorsque sa fenêtre change : elle est traitée comme un sous-passage cold path explicitement scopé, avec buffers réutilisés. Elle ne doit pas contaminer l’évaluation des transitions lorsque la fenêtre reste stable.

## Ownership et ressources

- entités, callbacks, chaînes et abonnements : propriété de la scène ;
- pages, états de scroll/lazy et contrôleurs texte : propriété de l’application/page ;
- images décodées et fonts : propriété de l’engine, partagées entre scènes ;
- session IME active : une seule session native ; le contrôleur et la sélection logique restent propriété de la page retained.

## Dette officielle : Element Animation & Choreography Engine

Ce moteur futur couvrira apparition/disparition, delay, stagger, ordre, rythme, changements de layout, ajout/suppression/réorganisation, items virtualisés, `AnimationKey` et reduced motion. Il réutilisera l’horloge, le scheduler, les easings et les tracks de navigation, mais restera un module séparé : une transition de scène ne doit jamais appeler arbitrairement le code des éléments.
