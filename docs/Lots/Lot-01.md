# Bilan du lot 1 — Socle technique (2026-12-12)

## Fonctionnalités terminées
- Solution `MathQuest.sln` (.NET 10, SDK 10.0.303) : 8 projets `src` + 4 projets de tests, versions NuGet centralisées, analyse statique bloquante.
- **Moteur mathématique** `MathQuest.ExerciseEngine` (netstandard2.1, sans dépendance) : rationnels exacts, évaluateur d'expressions sûr,
  génération déterministe par seed (SplitMix64), contraintes/exclusions/variables dérivées, QCM avec distracteurs,
  détection d'erreurs fréquentes, fractions équivalentes/non simplifiées, arrondis, unités, XP non punitifs, validation de contenu.
- **Référentiel pédagogique** : système éducatif → programme → cycles → niveaux → domaines → chapitres → compétences → prérequis.
- **Base documentaire initiale** : 9 niveaux, 36 compétences, 27 modèles dynamiques, 27 exercices fixes, provenance tracée ;
  tous en `PendingValidation`, `referenceVerified=false`.
- **API REST v1** : référentiel, catalogue, génération, correction serveur ; ProblemDetails, validation, pagination,
  rate limiting, CORS restreint, en-têtes de sécurité, health checks, OpenAPI.
- **Workflow éditorial** : transitions contrôlées, publication uniquement après validation humaine, import non destructif.
- **Persistance** : EF Core 10 (SQL Server ; SQLite pour dev/tests), concurrence optimiste, horodatage UTC.
- **DACPAC** `MathQuest.Database` (SQL Server 2025) aligné sur EF Core (test automatique).
- **Page web de test** (http://localhost:5080) : choix du niveau/exercice, seed, QCM ou saisie, indice, correction.
- **Docker Compose**, Nginx, conteneur de déploiement DACPAC, pipeline Azure DevOps (CI), scripts Windows/Linux.
- **Documentation** : AGENTS.md, README, architecture (Mermaid), 9 ADR, schéma des documents, moteur, base, API, tests,
  déploiement, dépannage, backlog, roadmap.

## Résultats de compilation et de tests (exécutés)
- `dotnet build MathQuest.sln -c Release` : **0 avertissement, 0 erreur** (DACPAC inclus).
- `dotnet test` : **247 tests réussis, 0 échec** — moteur 150, unitaires 72, intégration 18, architecture 7.
- Test de mutation manuel : une divergence volontaire EF Core/DACPAC est bien détectée par `SchemaAlignmentTests`.
- `dotnet list package --vulnerable --include-transitive` : aucune vulnérabilité connue.
- Test de fumée réel : API lancée, génération/correction via HTTP et page de test vérifiées dans un navigateur.

## Décisions techniques
ADR-0001 à ADR-0009 (`docs/ADR`) : monolithe modulaire ; moteur partagé Unity ; DACPAC source de vérité sans migrations EF ;
SQLite pour dev/tests ; JSON en NVARCHAR(MAX)+ISJSON ; table unique d'exercices ; correction serveur par seed ;
évaluateur d'expressions maison ; workflow éditorial.

## Commandes
```powershell
./scripts/test.ps1        # build + tous les tests
./scripts/run.ps1         # http://localhost:5080
dotnet build src/MathQuest.Database/MathQuest.Database.sqlproj -c Release   # DACPAC
deployment/scripts/compose-up.ps1                                          # pile Docker (nécessite Docker)
```

## Limitations connues
- **Docker Compose, images Docker, Nginx et pipeline Azure DevOps n'ont pas été exécutés** (Docker et Azure DevOps indisponibles ici).
- Tests d'intégration sur SQLite uniquement ; aucun test contre un vrai SQL Server (Testcontainers prévu).
- Les compétences et leur niveau n'ont **pas** été vérifiés contre les programmes officiels ; références BO à compléter.
  Les contenus doivent être relus par un enseignant avant toute publication ou argument commercial.
- Pas encore : authentification/comptes, profils enfants, progression persistée, synchronisation, packs hors ligne,
  portails Blazor, Worker, module IA, projet Unity, facturation, observabilité OpenTelemetry/Serilog.
- `MathQuest.Domain` ne couvre que le schéma `Education` ; la page de test remplace provisoirement le portail Blazor.
- Le compte SQL applicatif à privilèges réduits n'est pas créé automatiquement (documenté).
- Compatibilité Unity du moteur non vérifiée dans Unity (IL2CPP) — seulement par cible de compilation.
- Types d'exercices non encore gérés : réponses multiples, texte à trous, association, classement, glisser-déposer,
  expressions littérales, géométrie interactive, graphiques, audio.

## Risques identifiés
| Risque | Impact | Mitigation |
|---|---|---|
| Écarts SQLite / SQL Server | Bugs en production | Testcontainers en CI (lot 2) |
| Contenus non conformes au programme | Pédagogique, commercial | Relecture enseignant, `referenceVerified` |
| Client hors ligne connaissant les réponses | Triche sur récompenses | Revalidation serveur par seed à la synchronisation (ADR-0007) |
| Évolution du PRNG ou du moteur | Exercices non reproductibles | Test de valeur de référence ; versionner le moteur |
| Image SQL Server 2025 (outils, licence Express, RAM) | Déploiement | Vérifier au premier lancement ; seuil 12 Go RAM VPS |
| Chemins Windows longs | Build en échec | `MATHQUEST_ARTIFACTS_PATH`, `core.longpaths` |

## Prochain lot proposé (lot 2)
1. Observabilité (OpenTelemetry, Serilog, journalisation sans données personnelles).
2. Tests d'intégration SQL Server via Testcontainers + déploiement DACPAC en CI.
3. Packs de contenu hors ligne : manifeste versionné, checksums SHA-256, endpoint `/content/manifest` et `/content/packages`.
4. Nouveaux types d'exercices (réponses multiples, texte à trous, droite graduée, expressions littérales simples).
5. Démarrer Identity (comptes parents, profils enfants pseudonymes, association d'appareils) ou le prototype Unity, selon la priorité choisie.
