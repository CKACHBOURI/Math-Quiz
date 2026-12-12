# ADR-0012 — Parcours en mondes et stages, parties tenues par le serveur

Date : 2026-12-12 · Statut : accepté

## Contexte
Le porteur de projet souhaite un jeu « plus ludique, sous forme de stages, en enregistrant la progression des élèves ».
Jusqu'ici, l'enfant répondait à des exercices isolés. Il faut une progression lisible (étapes, étoiles, déverrouillage)
qui reste conforme aux règles du projet : correction côté serveur, pas de pénalité, pas de mécanique addictive,
offre gratuite / Premium (ADR-0011).

## Décision
- **Monde** = un niveau scolaire (9 mondes, CP → 3E), avec un thème graphique. **Stage** = suite courte (5 à 7 questions)
  de manches `{ exercice, nombre }` tirées du catalogue existant. Mondes et stages sont du **contenu** (`content/Worlds/*.json`),
  importé et validé (exercice existant, 1 occurrence max pour un exercice fixe, 10 pour un modèle, 15 questions max par stage).
- **Partie (`StageRun`)** : au lancement, le serveur tire les questions (exercice + seed) et les conserve avec le nombre
  d'essais de chaque question. Le client n'envoie que l'index de la question et sa réponse ; il ne choisit ni les questions,
  ni le numéro d'essai, ni le score.
- **Barème bienveillant** : 2 essais par question (au 2e, la bonne réponse et l'explication sont données).
  Juste au 1er essai = 1 point, au 2e = ½ point. 50 % → ★, 70 % → ★★, 90 % → ★★★. Pas de vies, pas de chronomètre,
  aucune perte d'XP ; on peut rejouer sans limite et seul le meilleur résultat est conservé.
- **XP** : ceux des réponses (une fois par instance, règle existante) + 10 XP par **nouvelle** étoile (rejouer ne permet
  pas d'accumuler).
- **Déverrouillage** : le premier stage d'un monde est ouvert ; le suivant s'ouvre dès 1 étoile. Tous les mondes sont
  visibles (le monde de la classe de l'enfant est mis en avant), pour permettre révision et approfondissement.
- **Premium** : un stage est Premium dès qu'un de ses exercices l'est. Le verrou « premium » prime sur le verrou
  « stage précédent », pour que le parent voie ce que l'abonnement ouvre. Contenu actuel : stages 1 et 2 de chaque monde gratuits.
- **Stockage** : schéma `Gaming` (World, Stage) et, dans `Progress`, `StageProgress` (meilleur résultat par enfant et stage)
  et `StageRun` (parties). Supprimés en cascade avec le profil enfant, inclus dans l'export RGPD.

## Conséquences
- La progression par stage est la donnée de référence de l'application Unity, qui affichera la carte et jouera les
  parties via les mêmes routes (ou en différé lors de la synchronisation hors ligne, à concevoir au lot Unity).
- Un stage n'apparaît que si tous ses exercices sont visibles : en production, uniquement des contenus publiés après
  validation humaine.
- Les titres des stages et le découpage actuel sont des **propositions de démonstration** à faire valider par l'équipe pédagogique.
- Les parties abandonnées restent en base sans effet ; une purge (rétention) reste à définir avec les autres durées de rétention.
