# ADR-0004 — SQLite pour le développement local et les tests d'intégration

- Statut : accepté — 2026-12-12

## Contexte
SQL Server est la cible, mais exiger Docker ou une instance SQL Server pour lancer l'API ou les tests freine le développement
et la CI. Le poste de développement du lot 1 ne dispose pas de Docker.

## Décision
- Fournisseur configurable (`Database:Provider` = `SqlServer` | `Sqlite`) dans Infrastructure uniquement.
- Développement local et tests d'intégration sur SQLite (fichier ou mémoire partagée), schémas SQL ignorés sous SQLite.
- Production et recette : SQL Server exclusivement.

## Mise à jour — 2026-12-15
- Le poste de développement dispose d'un SQL Server 2022 Developer local : le développement courant (profils `http` /
  `https`, `scripts/run.ps1`) utilise désormais SQL Server, base `MathQuestDev` sur `localhost` (authentification Windows),
  schéma publié depuis le DACPAC par `scripts/publish-localdb.ps1`. Les écarts avec SQLite apparaissent donc dès le développement.
- SQLite reste disponible (profil `http - SQLite (fichier local)`) et reste le moteur des tests d'intégration.

## Conséquences
- Écarts possibles de comportement (collation, traduction LINQ) : des tests d'intégration SQL Server via Testcontainers
  sont prévus dès qu'un environnement Docker est disponible (CI Azure DevOps).
