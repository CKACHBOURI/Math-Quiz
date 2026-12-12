# ADR-0006 — Une table unique pour exercices fixes et modèles dynamiques

- Statut : accepté — 2026-12-12

## Décision
`Education.Exercise` contient les deux sortes de contenus avec une colonne `Kind` (`Fixed` | `Template`).
Le catalogue, le workflow éditorial, le versionnement et la publication sont identiques ; seule la définition JSON diffère.

## Conséquences
Les tables `ExerciseVersion`, `ExerciseTranslation`, `ExerciseResource` prévues au cahier des charges seront ajoutées
avec le portail d'administration (historique des versions, traductions, médias).
