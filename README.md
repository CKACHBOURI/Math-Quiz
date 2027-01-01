# MathQuiz — L'aventure des nombres

Plateforme éducative de mathématiques du CP à la 3ème. Premier produit : un RPG 2D mobile (Unity) où les
mathématiques sont le mécanisme central de progression. Ce dépôt contient le socle technique (lot 1) et les comptes parents, profils enfants, progression et offre gratuite / Premium (lot 2), et le parcours en mondes et stages (lot 3).

> Statut : **lot 1 — socle technique**. Les contenus pédagogiques fournis sont des démonstrations
> en attente de validation pédagogique (`PendingValidation`). Aucune conformité au programme officiel n'est revendiquée.

## Démarrage rapide (sans SQL Server ni Docker)

Prérequis : SDK .NET 10 (`global.json`).

```powershell
./scripts/test.ps1     # compile et exécute les ~250 tests
./scripts/publish-localdb.ps1  # crée / met à jour la base MathQuizDev sur le SQL Server local (DACPAC)
./scripts/run.ps1      # API + page de test sur http://localhost:5080 (SQL Server local)
```

Sous Linux/macOS : `./scripts/test.sh` puis `./scripts/run.sh`.

La page http://localhost:5080 permet de choisir un niveau, de générer un exercice (seed reproductible),
d'y répondre et de voir la correction serveur, les indices et la détection d'erreurs fréquentes.
La page http://localhost:5080/jeu.html est un prototype jouable du parcours en stages (compte parent, profil enfant,
carte des mondes, parties, étoiles).
Spécification OpenAPI : http://localhost:5080/openapi/v1.json.

## Contenu du dépôt

| Dossier | Rôle |
|---|---|
| `mobile/` | Application Android (Capacitor) qui embarque la page du jeu ; voir [Android](docs/Deployment/Android.md) |
| `src/MathQuiz.ExerciseEngine` | Moteur mathématique partagé backend/Unity (netstandard2.1, sans dépendance) |
| `src/MathQuiz.Domain` | Entités métier (référentiel pédagogique, exercices, workflow éditorial) |
| `src/MathQuiz.Contracts` | DTO de l'API |
| `src/MathQuiz.Application` | Cas d'utilisation (consultation, génération, correction, import de contenu) |
| `src/MathQuiz.Infrastructure` | EF Core 10 (SQL Server, SQLite pour dev/tests), health checks |
| `src/MathQuiz.WebApi` | API REST `/api/v1` + page de test |
| `src/MathQuiz.Database` | Projet SQL (DACPAC) — source de vérité du schéma |
| `content/` | Base documentaire JSON : référentiel, compétences, modèles dynamiques, exercices fixes |
| `tests/` | Tests moteur, unitaires, intégration (API complète), architecture/schéma |
| `deployment/` | Docker Compose, Nginx, déploiement DACPAC, pipeline Azure DevOps |
| `docs/` | Architecture, ADR, spécifications, backlog, bilans de lot |

## Documentation

- [AGENTS.md](AGENTS.md) — règles du projet
- [Architecture](docs/Architecture/Architecture.md) et [ADR](docs/ADR/)
- [Moteur d'exercices](docs/Specifications/ExerciseEngine.md) et [schéma des documents](docs/Specifications/ExerciseDocumentSchema.md)
- [Base de données](docs/Database/Database.md) · [API](docs/API/API.md) · [Tests](docs/Testing.md)
- [Installation et déploiement](docs/Deployment/Deployment.md) · [Dépannage](docs/Troubleshooting.md)
- [Backlog produit](docs/Backlog.md) · [Roadmap](docs/Roadmap.md) · [Bilan du lot 1](docs/Lots/Lot-01.md) · [Bilan du lot 2](docs/Lots/Lot-02.md) · [Bilan du lot 3](docs/Lots/Lot-03.md)
