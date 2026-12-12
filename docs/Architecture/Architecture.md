# Architecture MathQuest

## Principes

- **Monolithe modulaire** inspiré de la Clean Architecture et du DDD (ADR-0001) : un seul déploiement backend,
  des frontières de modules nettes, aucune infrastructure distribuée au démarrage.
- **Moteur pédagogique partagé** entre serveur et client Unity (ADR-0002) : le jeu fonctionne hors ligne,
  le serveur re-vérifie tout ce qui a un impact (ADR-0007).
- **Base documentaire indépendante du jeu** : les exercices sont des documents JSON versionnés, validés
  automatiquement puis par un humain avant publication (ADR-0009).
- **Privacy by design** : aucune donnée d'enfant dans ce lot ; l'IA n'interviendra que dans la production documentaire.

## Vue d'ensemble (cible)

```mermaid
flowchart LR
  subgraph Clients
    U[Jeu Unity<br/>Android / iOS / Web]
    P[Portail parent<br/>Blazor]
    A[Portail admin<br/>Blazor]
    T[Page de test<br/>lot 1]
  end
  subgraph VPS["VPS OVHcloud (Docker Compose)"]
    N[Nginx<br/>TLS, rate limit]
    API[MathQuest.WebApi<br/>/api/v1]
    W[MathQuest.Worker<br/>lots futurs]
    DB[(SQL Server<br/>Express 2025)]
  end
  AI[Fournisseurs IA<br/>Azure OpenAI / Ollama]
  U -- sync par lots --> N
  P --> N
  A --> N
  T --> API
  N --> API
  API --> DB
  W --> DB
  W -. production documentaire uniquement .-> AI
  U -. moteur local + SQLite .- U
```

Lot 1 : seuls `WebApi`, la base, la page de test et le moteur existent. Portails, Worker, Unity et IA sont planifiés (voir [Roadmap](../Roadmap.md)).

## Composants et dépendances (lot 1)

```mermaid
flowchart TB
  WebApi[MathQuest.WebApi] --> Application
  WebApi --> Infrastructure
  Infrastructure[MathQuest.Infrastructure<br/>EF Core SqlServer/Sqlite] --> Application
  Application[MathQuest.Application] --> Domain[MathQuest.Domain]
  Application --> Contracts[MathQuest.Contracts]
  Application --> Engine[MathQuest.ExerciseEngine<br/>netstandard2.1]
  Unity[Unity MathQuest.Game] -.-> Engine
  Database[MathQuest.Database<br/>DACPAC] -. schéma de référence .- Infrastructure
```

Règles vérifiées automatiquement par `tests/MathQuest.ArchitectureTests` (références d'assemblies, DTO sans entités,
alignement EF Core ↔ DACPAC).

## Moteur d'exercices

```mermaid
classDiagram
  class Rational { +Numerator BigInteger; +Denominator BigInteger; +Round(n); +TrySqrt() }
  class MathExpression { +Parse(string); +Evaluate(vars) Rational }
  class DeterministicRandom { SplitMix64 }
  class ExerciseTemplateDefinition { Variables; Constraints; Solution; Distractors }
  class ExerciseGenerator { +Generate(template, seed) GeneratedExercise }
  class AnswerParser { +TryParse(input) ParsedAnswer }
  class AnswerValidator { +Validate(exercise, answer) AnswerValidationResult }
  class ContentValidator { +ValidateTemplate(); +ValidateFixedExercise() }
  class ExperienceCalculator { +Calculate(base, correct, attempt, hint) }
  ExerciseGenerator --> DeterministicRandom
  ExerciseGenerator --> MathExpression
  MathExpression --> Rational
  AnswerValidator --> AnswerParser
  ContentValidator --> ExerciseGenerator
  ContentValidator --> AnswerValidator
```

## Séquence : jouer un exercice dynamique

```mermaid
sequenceDiagram
  participant C as Client (page de test / Unity)
  participant API as WebApi
  participant S as ExerciseService
  participant E as ExerciseEngine
  participant DB as Base
  C->>API: POST /exercises/generate {templateCode, seed?}
  API->>S: GenerateAsync
  S->>DB: modèle publié (cache mémoire)
  S->>E: Generate(template, seed)
  E-->>S: énoncé, choix, réponse (interne)
  S-->>C: énoncé + choix + seed (jamais la réponse)
  C->>API: POST /exercises/validate {code, seed, answer, attempt, hintUsed}
  API->>S: ValidateAsync
  S->>E: Generate(template, seed) puis Validate(answer)
  S-->>C: résultat, retour pédagogique, XP, correction si réussite ou 2e essai
```

## Pipeline de publication documentaire (cible)

```mermaid
flowchart LR
  Src[Document source] --> Ext[Extraction] --> Comp[Compétences] --> Gen[Génération IA]
  Gen --> Schema[Validation schéma JSON] --> Math[Validation mathématique C#<br/>ContentValidator] --> Dup[Doublons]
  Dup --> Human[Validation pédagogique humaine] --> Ver[Versionnement] --> Pub[Publication]
```

Lot 1 : `ContentValidator` (validation mathématique) et le workflow de statuts (`ExerciseContent.ChangeStatus`) sont implémentés ;
l'import refuse les statuts `Validated`/`Published`.

## Déploiement (cible initiale)

```mermaid
flowchart LR
  Internet --> N[nginx :443]
  subgraph frontend
    N
  end
  subgraph backend["backend (réseau interne)"]
    API[api :8080]
    SQL[(sqlserver :1433)]
    DD[db-deploy<br/>sqlpackage]
  end
  N --> API --> SQL
  DD --> SQL
```

SQL Server n'est attaché qu'au réseau interne `backend` ; il n'est publié sur aucun port en production.
