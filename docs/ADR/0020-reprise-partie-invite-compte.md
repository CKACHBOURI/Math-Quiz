# ADR-0020 — Reprise de la partie invité dans un profil enfant

- Statut : accepté — 2026-12-15
- Complète [ADR-0018](0018-mode-invite-anonyme.md) (mode invité) et [ADR-0019](0019-sauvegarde-progression-invite.md)
  (sauvegarde de la progression invité sur l'appareil).

## Contexte
Le mode invité permet d'essayer le jeu sans compte. Pour que l'essai mène à un compte parent (puis éventuellement à
l'abonnement), l'enfant ne doit pas perdre ce qu'il a gagné : ses étoiles et ses points doivent le suivre dans le profil
créé par son parent. La progression invité n'existe que dans la sauvegarde chiffrée et signée gardée par le navigateur.

## Décision
- **Route** `POST /children/{childId}/guest-progress` `{ save }` (parent connecté, profil de sa famille) : le serveur
  vérifie la sauvegarde (`GuestSaveProtector`), puis `GuestTransferService` la reprend dans le profil.
- **Profil neuf uniquement** : aucun point, aucune étape, aucune réponse. La reprise est le point de départ du profil, pas
  une fusion : la même partie ne peut pas être importée deux fois, ni plusieurs sauvegardes additionnées (409
  `child-has-progress`).
- **Même classe** que le profil (409 `guest-save-level-mismatch`), sauvegarde de moins de 90 jours (409
  `guest-save-expired`), sauvegarde altérée ou illisible refusée (400). Seules les étapes qui existent encore dans la carte
  de la classe sont reprises, avec des valeurs contrôlées (`ChildStageProgress.Restore`) ; les verrous (étape précédente,
  Premium) restent calculés par le serveur.
- **Page web** : à la fin des étapes gratuites, l'invité est invité à demander à un parent de créer un compte. Après la
  connexion, si une sauvegarde invité est sur l'appareil, le formulaire de création de profil propose sa classe et une case
  « Reprendre la partie invité », **décochée par défaut** : sans elle, le profil commence à l'étape 1 de la première
  aventure. La case affiche ce qui serait repris (classe, étapes, étoiles, points), lu par le serveur
  (`POST /guest/save/preview`, la sauvegarde étant chiffrée). La sauvegarde est effacée de l'appareil une fois reprise.

## Conséquences
- Les données reprises restent celles du jeu (étoiles, scores, nombre de parties, points) : aucune donnée personnelle.
  Elles entrent dans le profil après le consentement parental donné à l'inscription, comme toute progression d'enfant.
- Les réponses détaillées de l'invité ne sont pas gardées (le mode invité n'enregistre rien en base) : la progression par
  compétence du profil démarre vide.
- Un profil qui a déjà joué ne peut pas reprendre une partie invité.
- Non fait : reprise dans le client Unity ; reprise depuis un autre appareil que celui de la partie invité.
