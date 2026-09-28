# Navigation, scènes ECS et chemin de frame

[Architecture](README.md) · [Runtime](runtime.md) · [API NavigationScaffold](../navigation-scaffold.md) · [Décisions V1](decisions-v1.md)

## Invariant central

Une transition ne recompose pas les pages à chaque frame. Le cold path construit et arrange la scène entrante, puis publie atomiquement deux roots. Le hot path ne fait qu’évaluer des valeurs et dessiner les deux scènes.

```text
NavTransitionBuilder → NavTransition immuable → AnimationTrack[]
                                              ↓ frame
                                 SceneVisualState (struct)
```

Les entités portent `SceneId` et `Generation`. Un `EntityHandle` associe l’index de slab et sa génération afin de rejeter un callback tardif après recyclage. Une table contiguë de `SceneRecord` décrit chaque root et un registre dense conserve les entités possédées par scène. La destruction d’une scène ne vide ni les autres scènes ni les caches de fonts/images de durée de vie engine.

## Transaction de navigation

1. Résoudre la pile et la transition sur le cold path.
2. Composer la scène entrante dans un scope `Compose` lié au thread.
3. Mesurer/arranger au premier rendu avec le viewport stable.
4. Publier le root entrant et rendre le sortant non interactif.
5. Évaluer translation, scale, rotation, clip et opacité dans les slabs/structs.
6. Au commit, détruire uniquement la scène sortante et publier les callbacks de lifecycle.

Une nouvelle navigation pendant une transition finalise d’abord la transaction précédente. Les callbacks de l’ancienne scène sont libérés avec leurs entités. Le renderer et l’InputSystem utilisent la même transformation ; les coordonnées sont inversées avant le hit-test de la scène entrante.

## Cold path et hot path

Cold path autorisé : `Body()`, slots Scaffold/FAB, validation, compilation des transitions, création de piles, entités, callbacks, paragraphes et chargement d’assets.

Hot path de transition : horloge monotone, progression, boucle linéaire sur les tracks, interpolation, mise à jour de `SceneVisualState`, rendu Skia, hit-test transformé et demande de frame suivante. Aucun `Body()`, LINQ, collection temporaire, delegate développeur, asset ou compilation de transition ne doit y entrer.

La virtualisation peut déclencher une mutation structurelle lorsque sa fenêtre change : elle est traitée comme un sous-passage cold path explicitement scopé, avec buffers réutilisés. Elle ne doit pas contaminer l’évaluation des transitions lorsque la fenêtre reste stable.

## Ownership et ressources

- entités, callbacks, chaînes et abonnements : propriété de la scène ;
- pages, états de scroll/lazy et contrôleurs texte : propriété de l’application/page ;
- images décodées et fonts : propriété de l’engine, partagées entre scènes ;
- session IME active : une seule, rendue inactive avant publication d’une nouvelle scène.

## Dette officielle : Element Animation & Choreography Engine

Ce moteur futur couvrira apparition/disparition, delay, stagger, ordre, rythme, changements de layout, ajout/suppression/réorganisation, items virtualisés, `AnimationKey` et reduced motion. Il réutilisera l’horloge, le scheduler, les easings et les tracks de navigation, mais restera un module séparé : une transition de scène ne doit jamais appeler arbitrairement le code des éléments.
