# ADR-0005 — Contenu pédagogique en JSON dans NVARCHAR(MAX) + ISJSON

- Statut : accepté — 2026-12-12 (à réévaluer)

## Contexte
SQL Server 2025 propose un type `json` natif. Le contenu des exercices est variable (types d'exercices hétérogènes).

## Décision
Approche hybride : colonnes relationnelles pour ce qui est filtré/indexé (code, compétence, statut, difficulté, XP),
JSON pour la définition (`DefinitionJson`). Stockage en `NVARCHAR(MAX)` avec contrainte `CHECK (ISJSON(...) = 1)`.

## Justification
Compatibilité SQLite (dev/tests), mapping EF Core trivial, et aucune requête n'interroge encore l'intérieur du JSON.

## Conséquences
Migration vers le type `json` natif envisageable par DACPAC quand des requêtes JSON côté SQL seront nécessaires et
que l'édition cible (Express) le supporte — à vérifier au moment de la mise en production.
