# Schéma des documents d'exercices (`content/`)

Tous les fichiers sont en JSON UTF-8, propriétés en camelCase, énumérations en texte. Les commentaires `//` sont tolérés.

## Organisation

| Dossier | Fichier | Contenu |
|---|---|---|
| `Curriculum/` | `curriculum.json` | Système éducatif, matière, version de programme, cycles, niveaux, domaines, sources |
| `Skills/` | `NN-NIVEAU.json` | Chapitres et compétences d'un niveau, avec prérequis |
| `Templates/` | `NN-NIVEAU.json`, `NN-NIVEAU-monuments.json` | `{ "templates": [ ... ] }` modèles dynamiques |
| `Exercises/` | `NN-NIVEAU.json` | `{ "exercises": [ ... ] }` exercices fixes |

L'import (`ContentImporter`) est idempotent (clé : `code`/`id`) et valide chaque exercice avec `ContentValidator`.

## Métadonnées éditoriales communes

| Propriété | Type | Description |
|---|---|---|
| `status` | texte | `Draft`, `Generated`, `PendingValidation`, `Rejected`, `Archived` (`Validated`/`Published` interdits à l'import) |
| `version` | entier | Version du contenu |
| `languageCode` | texte | BCP 47, ex. `fr-FR` |
| `source` | texte | Code d'une `source` déclarée dans `curriculum.json` (provenance et licence) |
| `accessTier` | texte | `Free` ou `Premium` (défaut `Premium` si absent) : offre requise pour jouer le contenu (ADR-0011) |

## Modèle dynamique

```json
{
  "id": "CE2-MUL-001", "skillCode": "CE2-NC-TABLES", "schoolLevel": "CE2", "title": "Tables de multiplication",
  "difficulty": 1, "experiencePoints": 10, "estimatedDurationSeconds": 15,
  "question": "{a} × {b} = ?",
  "variables": [ { "name": "a", "min": 2, "max": 10 }, { "name": "b", "min": 2, "max": 10 } ],
  "constraints": [ "a != b" ],
  "solution": "a * b",
  "answerFormat": "Integer",
  "presentation": "MultipleChoice", "choiceCount": 4,
  "distractors": [
    { "expression": "a + b", "errorCode": "AddedInsteadOfMultiplied", "feedback": "Il faut multiplier." },
    { "expression": "a * b + a", "feedback": "Tu as compté une fois de trop." },
    { "expression": "a * b - a", "feedback": "Tu as oublié une fois." }
  ],
  "hint": "Récite la table de {a}.",
  "explanation": "{a} × {b} = {answer}.",
  "status": "PendingValidation", "version": 1, "languageCode": "fr-FR", "source": "MATHQUIZ-ORIGINAL"
}
```

| Propriété | Description |
|---|---|
| `variables` | **Liste ordonnée** (déterminisme). Chaque variable : plage `min`/`max`/`step` (décimaux exacts acceptés), ou `values`, ou `expression` (dérivée des variables précédentes). `exclude` : valeurs interdites. |
| `constraints` | Expressions booléennes qui doivent toutes être vraies ; sinon nouveau tirage (2 000 au plus). |
| `solution` | Expression de la réponse exacte. |
| `answerFormat` | `Auto` (entier → décimal fini → fraction), `Integer`, `Decimal`, `Fraction`. |
| `decimalPlaces` | Arrondi attendu (au plus proche, demi éloigné de zéro). La valeur exacte est aussi acceptée. |
| `requireSimplifiedFraction` | Une fraction équivalente non simplifiée renvoie `NotSimplified` (pas une erreur). |
| `unit` | Unité facultative ; une unité différente renvoie `WrongUnit`. |
| `presentation` | `Input` (saisie) ou `MultipleChoice` (`choiceCount` choix : solution + distracteurs + compléments). Tout le contenu actuel est en `MultipleChoice` avec 4 choix (ADR-0027) : prévoir au moins 3 distracteurs, plutôt 4 ou 5 car certains peuvent coïncider. |
| `distractors` | Mauvaises réponses typiques : alimentent les QCM et la détection d'erreurs fréquentes (`errorCode`, `feedback`). |
| `hint`, `explanation`, `question` | Marqueurs : `{a}` variable, `{=expr}` valeur calculée, `{answer}` réponse, `{{`/`}}` accolades. |

### Expressions autorisées
Nombres décimaux, variables, `+ - * / % ^`, parenthèses, `== != < <= > >=`, `and or not` (ou `&& || !`), `×`, `÷`.
Fonctions : `abs`, `min`, `max`, `floor`, `ceil`, `trunc`, `round(x[, n])`, `gcd`, `lcm`, `sqrt` (exacte uniquement), `num`, `den`, `if(c, a, b)`.
Tout autre symbole est refusé. Aucune exécution de code.

## Exercice fixe

```json
{
  "id": "CM2-FRA-001", "skillCode": "CM2-NC-FRAADD", "schoolLevel": "CM2", "type": "MultipleChoice",
  "difficulty": 2, "experiencePoints": 20, "estimatedDurationSeconds": 30,
  "question": "Combien font 2/7 + 3/7 ?", "choices": [ "5/7", "5/14", "6/7", "1/7" ], "correctAnswer": "5/7",
  "acceptedAnswers": [], "requireSimplifiedFraction": false, "unit": null,
  "commonErrors": [ { "answer": "5/14", "errorCode": "AddedDenominators", "feedback": "On garde le dénominateur." } ],
  "hint": "Les dénominateurs sont identiques.", "explanation": "On additionne les numérateurs.",
  "status": "PendingValidation", "version": 1, "languageCode": "fr-FR", "source": "MATHQUIZ-ORIGINAL"
}
```

`type` : `MultipleChoice`, `Numeric`, `TrueFalse` (`Vrai`/`Faux`), `Text` (comparaison sans casse, accents ni espaces multiples).
Si `correctAnswer` est numérique, la comparaison est exacte (`10/14` = `5/7`, `3,5` = `3.5` = `7/2`).

## Règles de validation automatique
- Identifiant, compétence, énoncé, solution présents ; difficulté 1–5 ; XP 0–1000.
- Variables déclarées une seule fois, référencées seulement après leur déclaration.
- 50 seeds générées à l'import (500 dans les tests) : chaque instance est calculable, sa réponse affichée est acceptée,
  les QCM ont des choix distincts contenant la bonne réponse.
- QCM fixes : exactement un choix correct ; aucune « erreur fréquente » n'est acceptée comme juste.

## Mondes et stages (`content/Worlds/*.json`, lot 3)

```json
{
  "world": { "code": "W-CE2", "title": "Le Village des Tables", "description": "…", "schoolLevel": "CE2", "order": 3, "theme": "village",
             "access": "Free" },
  "stages": [
    { "code": "CE2-S1", "order": 1, "title": "Tables de multiplication", "challenge": false, "access": "Free",
      "rounds": [ { "exercise": "CE2-MUL-001", "count": 4 }, { "exercise": "CE2-FIX-001", "count": 1 } ] }
  ]
}
```

Règles contrôlées à l'import : niveau connu ; thème en minuscules (`a-z`, `-`) ; ordres uniques à partir de 1 ;
chaque exercice existe ; un exercice fixe au plus 1 fois par stage, un modèle de 1 à 10 fois ; 15 questions maximum.
Offre (ADR-0021) : `access` de l'aventure (`Free` ou `Premium`, défaut `Premium`), sauf si l'étape déclare son propre
`access` ; une valeur inconnue est une erreur d'import. Les exercices d'une étape ouverte sont jouables quelle que soit
leur offre dans le catalogue. Depuis l'ADR-0025, toutes les aventures sont déclarées `Free`.