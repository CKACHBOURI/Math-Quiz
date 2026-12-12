# Stratégie de tests

| Projet | Contenu |
|---|---|
| `MathQuest.ExerciseEngine.Tests` | Rationnels, évaluateur (dont entrées malveillantes et bornes), générateur (déterminisme, contraintes, QCM), parseur de réponses, validation, XP |
| `MathQuest.UnitTests` | Workflow éditorial, pagination, **tests pédagogiques automatisés sur `content/`** (500 seeds par modèle, QCM, identifiants, statuts) |
| `MathQuest.IntegrationTests` | API complète (WebApplicationFactory + SQLite mémoire) : référentiel, génération, correction, 400/404, contenus non publiés masqués, rate limiting, en-têtes de sécurité |
| `MathQuest.ArchitectureTests` | Règles de dépendance, DTO sans entités, alignement EF Core ↔ DACPAC |

Exécution : `./scripts/test.ps1` (ou `.sh`). La CI publie les résultats TRX et la couverture Cobertura.

À venir : tests SQL Server via Testcontainers (nécessite Docker), tests de sécurité d'authentification, tests de charge, tests Unity.
