# ADR-0021 — Offre gratuite / Premium décidée par aventure

- Statut : accepté — 2026-12-15
- Modifie [ADR-0011](0011-freemium-abonnement-in-app.md) pour les étapes du jeu (l'offre par exercice reste pour le
  catalogue d'exercices seuls).
- Découpage remplacé par [ADR-0025](0025-gratuit-avec-publicite-solo-famille.md) : toutes les aventures sont gratuites, avec publicité. Le mécanisme `access` reste.

## Contexte
Une étape devenait Premium dès qu'un de ses exercices l'était (`accessTier` par exercice, Premium par défaut). Le passage au
payant tombait donc au hasard du catalogue, souvent au milieu d'une aventure (198 étapes Premium sur 288) : l'enfant était
arrêté en plein parcours, ce qui frustre sans donner envie de s'abonner, et régler l'offre obligeait à modifier des exercices.

## Décision
- **L'offre se déclare sur l'aventure** dans `content/Worlds/*.json` : `"access": "Free"` ou `"Premium"` (défaut si absent).
  Une étape peut déclarer sa propre `"access"` pour faire exception. Une valeur inconnue est une erreur d'import.
- **Règle de démonstration** :
  - la **première aventure de chaque classe est entièrement gratuite**, défi final compris (9 × 8 = 72 étapes) ;
  - les aventures suivantes sont Premium, sauf leur **première étape**, gratuite (avant-goût, 45 étapes depuis la 6e aventure, ADR-0016) ;
  - soit 99 étapes gratuites et 189 Premium. Le passage au payant arrive à une fin naturelle (« Débloque la suite »).
- **Une étape ouverte donne accès à ses exercices** : une partie lancée sur une étape ouverte peut servir et corriger ses
  exercices même s'ils sont Premium dans le catalogue (`AccessContext.UnlockedByStage`, posé par le serveur seulement après
  la vérification des verrous de l'étape). Hors d'une étape (catalogue, réponses directes), l'offre de l'exercice s'applique
  toujours.
- Le serveur reste seul juge : verrous `premium`, `previous-world` et `previous-stage` calculés comme avant.

## Conséquences
- Le périmètre gratuit se règle en modifiant des fichiers de contenu, sans code.
- Le `accessTier` des exercices ne sert plus qu'aux exercices joués seuls (banc d'essai, réponses directes d'un profil).
- Une partie commencée reste jouable jusqu'au bout même si l'abonnement expire pendant la partie.
- Schéma SQL inchangé (`Gaming.Stage.AccessTier` existait déjà) ; la base se met à jour par l'import des contenus.
- Toujours à faire avant publication (ADR-0011) : vérification réelle des achats et notifications des boutiques ; périmètre
  gratuit à valider par le porteur de projet.
