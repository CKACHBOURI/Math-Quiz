# API REST v1

Base : `/api/v1`. Erreurs au format ProblemDetails (RFC 9457). OpenAPI : `/openapi/v1.json` (développement ou `OpenApi:Enabled=true`).

| Méthode | Route | Description |
|---|---|---|
| GET | `/school-levels` | Niveaux CP → 3ème avec cycle |
| GET | `/domains` | Domaines mathématiques |
| GET | `/chapters?schoolLevel=` | Chapitres (404 si niveau inconnu) |
| GET | `/skills?schoolLevel=&domain=&chapter=&search=&page=&pageSize=` | Compétences paginées (max 100/page) avec prérequis |
| GET | `/exercises?schoolLevel=&skill=&kind=&difficulty=&page=&pageSize=` | Catalogue (sans réponses) |
| GET | `/exercises/{code}` | Exercice fixe jouable (sans réponse) |
| POST | `/exercises/generate` | `{ templateCode, seed?, count (1–20) }` → instances jouables + seeds |
| POST | `/exercises/validate` | `{ exerciseCode, answer, seed?, attemptNumber, hintUsed }` → correction serveur |
| GET | `/health/live`, `/health/ready` | Vivacité ; disponibilité (base de données) |

Exemple de correction :
```json
{ "outcome": "Incorrect", "isCorrect": false, "feedback": "Ce n'est pas encore ça. Regarde l'indice et réessaie !",
  "errorCode": null, "correctAnswer": "20", "explanation": "BC² = 12² + 16² = 400, donc BC = 20 cm.", "experienceEarned": 0 }
```

Protections : limitation de débit par IP sur `generate`/`validate` (`RateLimiting:PermitPerMinute`, 429), CORS restreint
aux origines configurées, en-têtes de sécurité (CSP, X-Frame-Options, nosniff), HSTS hors développement,
validation des entrées (400), aucun détail interne dans les erreurs 500.

Non inclus dans ce lot : authentification, comptes, synchronisation, abonnements, administration (routes du cahier des charges §17).
