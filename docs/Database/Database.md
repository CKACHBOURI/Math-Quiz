# Base de données

- Moteur cible : SQL Server 2025 (Express au démarrage) ; projet `src/MathQuest.Database` (DACPAC, ADR-0003).
- Développement et tests : SQLite via EF Core (ADR-0004).
- Collation par défaut : `French_100_CI_AS_SC_UTF8`.

## Schéma `Education` (lot 1)

```mermaid
erDiagram
  EducationSystem ||--o{ CurriculumVersion : ""
  Subject ||--o{ CurriculumVersion : ""
  CurriculumVersion ||--o{ SchoolCycle : ""
  CurriculumVersion ||--o{ LearningDomain : ""
  SchoolCycle ||--o{ SchoolLevel : ""
  SchoolLevel ||--o{ Chapter : ""
  LearningDomain ||--o{ Chapter : ""
  Chapter ||--o{ Skill : ""
  Skill ||--o{ SkillPrerequisite : "requiert"
  Skill ||--o{ Exercise : ""
  DocumentSource ||--o{ Exercise : "provenance"
```

Conventions : clé `Id UNIQUEIDENTIFIER` (UUID v7 généré par l'application), codes métier uniques, `CreatedAtUtc`/`UpdatedAtUtc`
en `DATETIME2` UTC, `RowVersion BIGINT` incrémenté à chaque modification (concurrence optimiste, portable SQLite).
`Exercise.DefinitionJson` : `NVARCHAR(MAX)` + `CHECK (ISJSON(...) = 1)` (ADR-0005) ; contraintes `CHECK` sur statut, type, difficulté, XP.

Schémas prévus aux lots suivants : `Identity`, `Gaming`, `Progression`, `Billing`, `Administration` (cf. cahier des charges §16).

## Commandes
```powershell
dotnet build src/MathQuest.Database/MathQuest.Database.sqlproj -c Release   # produit MathQuest.Database.dacpac
sqlpackage /Action:DeployReport /SourceFile:<dacpac> /TargetConnectionString:"<cible>" /OutputPath:report.xml
sqlpackage /Action:Publish /SourceFile:<dacpac> /TargetConnectionString:"<cible>" /p:BlockOnPossibleDataLoss=True
```
