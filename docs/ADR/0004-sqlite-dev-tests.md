# ADR-0004 — SQLite pour le développement local et les tests d'intégration

- Statut : accepté — 2026-12-12

## Contexte
SQL Server est la cible, mais exiger Docker ou une instance SQL Server pour lancer l'API ou les tests freine le développement
et la CI. Le poste de développement du lot 1 ne dispose pas de Docker.

## Décision
- Fournisseur configurable (`Database:Provider` = `SqlServer` | `Sqlite`) dans Infrastructure uniquement.
- Développement local et tests d'intégration sur SQLite (fichier ou mémoire partagée), schémas SQL ignorés sous SQLite.
- Production et recette : SQL Server exclusivement.

## Conséquences
- Écarts possibles de comportement (collation, traduction LINQ) : des tests d'intégration SQL Server via Testcontainers
  sont prévus dès qu'un environnement Docker est disponible (CI Azure DevOps).
