# ADR-0008 — Évaluateur d'expressions mathématiques maison et sûr

- Statut : accepté — 2026-12-12

## Contexte
Les modèles dynamiques contiennent des formules (`a * b`, `floor(a / b)`), potentiellement produites par une IA.
Il ne faut jamais exécuter de code arbitraire. Les bibliothèques existantes calculent en `double` ou reposent sur
de la compilation dynamique incompatible avec Unity/IL2CPP.

## Décision
`MathExpression` : analyseur à descente récursive sur une grammaire fermée (nombres, variables, `+ - * / % ^`,
comparaisons, `and/or/not`, liste blanche de fonctions), évaluation en `Rational` exact.
Limites : 2 000 caractères, profondeur 64, exposant ≤ 1 000, 4 096 bits par résultat intermédiaire.

## Conséquences
Pas de réflexion, pas de `eval`, pas de Roslyn. Ajouter une fonction = modifier le moteur + tests.
