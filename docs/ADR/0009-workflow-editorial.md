# ADR-0009 — Workflow éditorial et publication

- Statut : accepté — 2026-12-12

## Décision
Statuts : Draft, Generated, PendingValidation, Validated, Published, Rejected, Archived. Transitions contrôlées par le domaine :
`Generated → PendingValidation → Validated → Published`. Aucune transition directe vers `Published` hors de `Validated`.
L'import de fichiers ne peut pas positionner `Validated` ni `Published`, et n'écrase jamais un contenu déjà validé ou publié.
En production (`Content:IncludeUnpublished=false`) seuls les contenus `Published` sont servis.

## Conséquences
Le jeu de données du lot 1 est en `PendingValidation` : il n'est visible qu'en développement/recette.
La validation humaine (portail admin, historique, audit) est l'objet d'un lot ultérieur.
