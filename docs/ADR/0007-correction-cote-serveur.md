# ADR-0007 — Correction côté serveur par régénération à partir de la seed

- Statut : accepté — 2026-12-12

## Décision
- L'API de génération renvoie l'énoncé, les choix et la seed, **jamais la réponse ni l'explication**.
- `POST /exercises/validate` reçoit uniquement code, seed, réponse et usage d'indice (numéro d'essai compté par le serveur, [ADR-0015](0015-numero-essai-cote-serveur.md)) ; le serveur régénère
  l'exercice et corrige lui-même.
- La réponse attendue et l'explication ne sont renvoyées qu'en cas de réussite ou à partir du 2e essai.
- Les XP calculés sont indicatifs dans ce lot (aucune persistance) ; au lot Progression, les récompenses seront attribuées
  par le serveur lors de la synchronisation, avec idempotence.

## Conséquences
Le client hors ligne connaît la réponse (moteur local) : la synchronisation devra re-vérifier chaque résultat à partir
des seeds avant d'attribuer XP ou récompenses ayant un impact.
