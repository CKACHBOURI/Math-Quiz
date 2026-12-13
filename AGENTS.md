# AGENTS.md — règles du projet MathQuest

Ce fichier s'adresse à tout agent (humain ou IA) qui modifie ce dépôt. Il est normatif.

## Contexte

MathQuest est une plateforme éducative de mathématiques (CP → 3ème) dont le premier produit est un RPG mobile.
Le dépôt contient le backend .NET 10, le moteur mathématique partagé avec Unity, la base documentaire d'exercices
et la documentation. Public : enfants mineurs → sécurité et RGPD sont des exigences de premier rang.

## Commandes

| Action | Windows | Linux / macOS |
|---|---|---|
| Compiler | `./scripts/build.ps1` | `./scripts/build.sh` |
| Tester (tout) | `./scripts/test.ps1` | `./scripts/test.sh` |
| Lancer l'API + page de test | `./scripts/run.ps1` → http://localhost:5080 | `./scripts/run.sh` |
| Pile Docker | `deployment/scripts/compose-up.ps1` | `deployment/scripts/compose-up.sh` |

Chemins Windows longs (erreur MSB3030) : définir `MATHQUEST_ARTIFACTS_PATH=C:\mq-artifacts` (voir Troubleshooting).

## Règles de développement

1. Lire le code existant avant toute modification ; réutiliser ; ne jamais écraser les modifications de l'utilisateur.
2. SOLID, séparation des responsabilités, pas de sur-architecture (monolithe modulaire, pas de microservices).
3. C# moderne, `Nullable` activé, avertissements traités comme erreurs (`Directory.Build.props`).
4. `async`/`await` pour toute E/S, propagation des `CancellationToken`. Pas de `DbContext` partagé entre traitements parallèles.
5. Versions NuGet **uniquement** dans `Directory.Packages.props`. Source unique : nuget.org (`nuget.config`).
6. Ne jamais inventer de package, d'API ou de fonctionnalité. Vérifier les versions (`dotnet package search`).
7. Aucun secret dans Git (`.env`, certificats, chaînes de connexion de production). Utiliser `.env.example`.
8. Chaque fonctionnalité importante a des tests. Compiler et exécuter les tests après chaque lot ; corriger avant de continuer.
9. Ne jamais annoncer un test comme réussi s'il n'a pas été exécuté. Signaler limitations et fonctions incomplètes.
10. Pas de méthode vide ni de `TODO` dans une fonctionnalité annoncée comme terminée.
11. Mettre à jour la documentation (`docs/`) et créer un ADR (`docs/ADR/`) pour toute décision technique notable.
12. Données fictives uniquement pour les démonstrations ; jamais de données réelles d'enfants hors production.
13. Commits Git cohérents, par fonctionnalité.
14. Aucun déploiement en production, achat ou engagement de dépense sans autorisation explicite du porteur de projet.

## Règles d'architecture (vérifiées par `tests/MathQuest.ArchitectureTests`)

- `MathQuest.Domain` : aucune dépendance technique.
- `MathQuest.ExerciseEngine` : `netstandard2.1`, C# 9, **aucune dépendance** (compatibilité Unity). Calculs exacts (`Rational`), jamais de `double` pour une réponse.
- `MathQuest.Contracts` : DTO seulement ; aucune entité EF Core exposée par l'API.
- `MathQuest.Application` : pas de fournisseur de base de données, pas d'ASP.NET Core.
- Schéma SQL : **le DACPAC (`src/MathQuest.Database`) est la source de vérité** ; toute modification d'entité EF Core
  doit être reportée dans les scripts SQL (test `SchemaAlignmentTests`). Pas de migrations EF Core.

## Règles pédagogiques et de contenu

- Ne jamais attribuer une compétence à un niveau sans vérification dans le programme officiel : `referenceVerified` reste `false` tant qu'un relecteur ne l'a pas confirmé.
- Un contenu ne devient `Validated` / `Published` qu'après validation humaine tracée ; l'import et l'IA ne peuvent pas publier.
- Ne jamais exécuter de code provenant d'un document JSON ou d'une IA : les formules passent par `MathExpression` (grammaire fermée).
- Ne pas reproduire de manuels ou d'exercices protégés ; tracer source, licence et date de consultation (`DocumentSource`).
- Ne jamais transmettre de données d'enfant à un fournisseur d'IA.
- Retours aux enfants bienveillants ; pas de pénalité (XP jamais négatifs) ; pas de mécanique addictive ni de loot box.

## Sécurité

- La correction est faite côté serveur ; la réponse attendue n'est jamais renvoyée avant réussite, 2e essai ou fin de la partie (bilan, ADR-0017), et le numéro d'essai est compté par le serveur (jamais lu dans la requête).
- Le client n'est jamais une source de confiance (seed + réponse uniquement).
- Pas de données personnelles, mots de passe ou jetons dans les logs.
- SQL Server n'est jamais exposé sur Internet.
