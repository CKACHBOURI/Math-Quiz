# ADR-0015 — Numéro d'essai compté par le serveur

- Statut : accepté — 2026-12-13
- Complète : [ADR-0007](0007-correction-cote-serveur.md), [ADR-0012](0012-mondes-et-stages.md)

## Contexte
Jusqu'ici, `POST /exercises/validate` et `POST /children/{id}/answers` lisaient `attemptNumber` dans la requête.
Un client pouvait donc :
- envoyer `attemptNumber: 2` dès le premier envoi pour obtenir la réponse attendue et l'explication ;
- se déclarer au 1er essai après une erreur pour toucher 100 % des XP au lieu de 60 %.

Combiné à la seed envoyée avec chaque question de partie, cela permettait de faire corriger une question de stage par
`/exercises/validate` (réponse révélée) avant d'y répondre dans la partie, et d'obtenir 3 étoiles sans rien calculer.

## Décision
- `attemptNumber` est **retiré** de `ValidateAnswerRequest`. Un champ envoyé quand même est ignoré.
- `POST /children/{id}/answers` : le numéro d'essai est le nombre d'essais déjà enregistrés pour cet enfant et cette
  instance (code + seed ; seed ignorée pour un exercice fixe), plus un.
- `POST /exercises/validate` (sans compte, sans historique) : chaque envoi est traité comme un premier essai.
  La réponse attendue et l'explication n'y sont renvoyées **qu'après une réussite**.
- Parties de stage : le numéro d'essai reste tenu par la partie ; **la seed des questions n'est plus envoyée au client**
  (`seed: null`), la partie se jouant par numéro de question.

## Conséquences
- La page de test (`index.html`) ne montre plus la réponse attendue après deux erreurs : c'est voulu.
- Pour un exercice fixe déjà joué par l'enfant, la réponse est révélée dès le premier envoi suivant (l'enfant l'a déjà
  vue) ; il ne rapporte de toute façon plus d'XP.
- Limite connue : le moteur est intégré au client Unity et une instance tirée par `/exercises/generate` reste calculable
  localement. Les XP restent limités à une fois par instance et par la limitation de débit ; un plafond quotidien
  d'XP serait une décision produit à prendre.
- Limite connue : un exercice fixe utilisé dans un stage peut être « essayé » deux fois par `/children/{id}/answers`
  pour voir sa réponse avant de jouer la partie. Ces essais restent visibles dans la progression.
