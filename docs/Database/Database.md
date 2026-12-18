# Base de données

- Moteur cible : SQL Server 2025 (Express au démarrage) ; projet `src/MathQuest.Database` (DACPAC, ADR-0003).
- Développement : SQL Server local, base `MathQuestDev` sur `localhost`, schéma publié par `./scripts/publish-localdb.ps1`
  (SQLite possible avec le profil `http - SQLite (fichier local)`). Tests d'intégration : SQLite en mémoire (ADR-0004).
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

`Exercise.AccessTier` (`Free` | `Premium`, défaut `Premium`) : offre requise pour jouer le contenu (ADR-0011).

## Schémas `Accounts`, `Progress`, `Billing` (lot 2)

```mermaid
erDiagram
  ParentAccount ||--o{ ParentAccountClaim : ""
  ParentAccount ||--o{ ParentAccountLogin : ""
  ParentAccount ||--o{ ParentAccountToken : ""
  ParentAccount ||--o{ Consent : "trace"
  ParentAccount ||--o{ ChildProfile : "possède"
  ParentAccount ||--o{ Subscription : "achète"
  ChildProfile ||--o{ ExerciseAttempt : ""
  ChildProfile ||--o{ SkillProgress : ""
```

- `Accounts.ParentAccount*` : tables d'ASP.NET Core Identity (renommées). Seul le parent a des identifiants (ADR-0010).
- `Accounts.ChildProfile` : pseudonyme (20 car. max), niveau, avatar, XP total. Ni nom réel, ni date de naissance, ni e-mail.
- `Accounts.Consent` : objet, version des documents, date de recueil, date de retrait. Pas d'adresse IP.
- `Progress.ExerciseAttempt` : résultat de chaque réponse (la réponse saisie n'est pas stockée) ; `Progress.SkillProgress` : agrégat par compétence.
- `Billing.Subscription` : achat in-app vérifié ; `(Store, OriginalTransactionId)` unique. Aucune donnée bancaire.
- Toutes les données d'une famille sont supprimées en cascade avec le compte parent (droit à l'effacement).

## Schéma `Gaming` et progression par stage (lot 3)

- `Gaming.World` : monde (code, titre, niveau scolaire, ordre, thème). `Gaming.Stage` : stage d'un monde (ordre, manches
  `RoundsJson` contrôlées par `ISJSON`, nombre de questions 1–15, `AccessTier` déduit de l'offre de l'aventure, ADR-0021). Importés depuis `content/Worlds`.
- `Progress.StageProgress` : meilleur résultat d'un enfant par stage (étoiles 0–5, score, parties, première réussite), unique par (enfant, stage).
- `Progress.StageRun` : parties ; `QuestionsJson` conserve exercice, seed, essais et correction de chaque question (pour le bilan final, ADR-0017). Aucune réponse saisie n'est stockée.
- Les deux tables `Progress` sont supprimées en cascade avec le profil enfant.

Schéma prévu aux lots suivants : `Administration` (cf. cahier des charges §16).

## Projet MathQuest.Database dans Visual Studio
Visual Studio ouvre ce projet avec le système SSDT classique (type de projet `{00D1A9C2-…}` dans la solution), qui
n'affiche et ne compile que les scripts **listés dans le .sqlproj**. L'inclusion automatique du SDK Microsoft.Build.Sql est
donc désactivée (`EnableDefaultSqlItems=false`) et chaque script est déclaré par un élément `<Build Include="…" />`.
Un nouveau script ajouté depuis Visual Studio est déclaré automatiquement ; ajouté à la main, il doit l'être aussi.
Le test `SqlProjectTests` échoue si un script du dossier n'est pas déclaré (ou l'inverse).

## Commandes
```powershell
dotnet build src/MathQuest.Database/MathQuest.Database.sqlproj -c Release   # produit MathQuest.Database.dacpac
sqlpackage /Action:DeployReport /SourceFile:<dacpac> /TargetConnectionString:"<cible>" /OutputPath:report.xml
sqlpackage /Action:Publish /SourceFile:<dacpac> /TargetConnectionString:"<cible>" /p:BlockOnPossibleDataLoss=True
```
