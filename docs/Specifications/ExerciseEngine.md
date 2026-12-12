# MathQuest.ExerciseEngine

Bibliothèque `netstandard2.1` (C# 9), sans dépendance, utilisée par le backend et destinée au client Unity (ADR-0002).

| Espace de noms | Rôle |
|---|---|
| `Numerics.Rational` | Rationnel exact (BigInteger), normalisé ; arrondi scolaire ; racine exacte ; écritures décimale/fractionnaire |
| `Randomness.DeterministicRandom` | SplitMix64, tirage uniforme sans biais (rejet) |
| `Expressions.MathExpression` | Analyse et évaluation sûres (ADR-0008) |
| `Model` | POCO des modèles dynamiques et exercices fixes |
| `Generation` | `ExerciseGenerator` (déterministe), `TemplateRenderer`, `NumberFormatter` (virgule française) |
| `Answers` | `AnswerParser` (saisies d'enfants : `3,5`, `1 000`, `−4`, `3/4`, `12 cm`), `AnswerValidator` |
| `Scoring.ExperienceCalculator` | XP non punitifs : 100 % / 60 % / 30 % selon l'essai, −25 % avec indice, minimum 1, jamais négatif |
| `Validation.ContentValidator` | Validation mathématique automatique des contenus |

## Résultats de correction
`Correct`, `Incorrect` (avec `errorCode` si erreur fréquente reconnue), `NotSimplified`, `WrongUnit`, `InvalidFormat`.
Les messages sont bienveillants et orientés vers l'indice.

## Garanties
- Déterminisme : `(modèle, seed)` → même exercice sur toutes plateformes (test de la valeur de référence SplitMix64).
- Exactitude : aucune valeur flottante dans les calculs ni les comparaisons de réponses.
- Sécurité : grammaire fermée et bornes de calcul ; entrées utilisateur ≤ 64 caractères.

## Limites connues (lot 1)
- Pas encore d'expressions littérales en réponse (`2x + 3`), d'équations à plusieurs solutions, de géométrie interactive,
  ni de conversions d'unités automatiques (`1 m` vs `100 cm`).
- Les nombres négatifs s'affichent avec le trait d'union `-` (mise en forme typographique `−` à faire côté client).
