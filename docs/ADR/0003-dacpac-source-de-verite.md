# ADR-0003 — DACPAC source de vérité du schéma, EF Core sans migrations

- Statut : accepté — 2026-12-12

## Contexte
Deux outils peuvent gérer le schéma (projet SQL DACPAC, migrations EF Core) ; les utiliser ensemble provoque des divergences.

## Décision
- Le projet `src/MathQuest.Database` (SDK `Microsoft.Build.Sql` 2.4.0, cible SQL Server 2025 / `Sql170`) est l'unique source de vérité.
- EF Core ne fait que mapper le schéma ; **aucune migration EF Core**.
- `EnsureCreated` n'est autorisé que par configuration explicite (`Database:EnsureCreated`) pour SQLite en développement et tests.
- Déploiement par `sqlpackage /Action:Publish` avec `BlockOnPossibleDataLoss=True` et `DropObjectsNotInSource=False`.
- Le test `SchemaAlignmentTests` compare tables, colonnes, types et nullabilité entre le modèle EF Core (fournisseur SQL Server) et les scripts SQL.

## Conséquences
- Toute évolution d'entité impose de modifier le script SQL correspondant (le test échoue sinon).
- Les modifications destructives en production passent par un rapport de déploiement (`/Action:DeployReport`) relu.
