# ADR-0019 — Sauvegarde de la progression invité sur l'appareil

- Statut : accepté — 2026-12-14
- Complète [ADR-0018](0018-mode-invite-anonyme.md) (mode invité anonyme).

## Contexte
En mode invité, la progression n'existait qu'en mémoire du serveur, le temps de la session : en fermant l'onglet, après
2 h sans jouer ou au redémarrage du serveur, l'enfant repartait de la première étape. Il doit pouvoir retrouver son étape
en revenant sur le même appareil, sans compte et sans donnée personnelle. Le client n'est jamais une source de confiance :
une progression gardée par le navigateur ne doit pas permettre d'ouvrir des étapes sans les avoir gagnées.

## Décision
- **Sauvegarde chiffrée et signée par le serveur** (`GET /guest/save`) : classe, XP, et pour chaque étape jouée les
  meilleures étoiles, le meilleur score et le nombre de parties. Elle est protégée par la protection des données
  d'ASP.NET Core (`GuestSaveProtector`, usage `MathQuest.GuestSave.v1`, mêmes clés que les jetons) : le navigateur ne peut
  ni la lire ni la modifier.
- **Gardée par le navigateur** en `localStorage` (clé `mq-guest-save`), mise à jour après chaque étape terminée. Le jeton
  de session, lui, reste en `sessionStorage`.
- **Reprise** à l'ouverture d'une session (`POST /guest/sessions` avec `save`) si la sauvegarde est intacte, de la même
  classe, de version connue et de moins de 90 jours (`GuestSessions:SaveLifetime`). Seules les étapes qui existent encore
  dans la carte de la classe sont reprises ; les valeurs sont contrôlées (`ChildStageProgress.Restore`). Sinon, la
  sauvegarde est ignorée et la session part de zéro, sans erreur.
- Les **verrous restent calculés par le serveur** à partir de la progression reprise (étape précédente, aventure
  précédente, Premium toujours fermé pour un invité).
- La page d'accueil propose « Reprendre ma partie » pour la classe sauvegardée, et un lien pour effacer la sauvegarde.

## Conséquences
- Aucune donnée personnelle n'est gardée, ni sur le serveur ni sur l'appareil : la sauvegarde ne contient que des
  étoiles, des scores et des points. Elle reste sur l'appareil, au choix de l'utilisateur (lien d'effacement).
- Une sauvegarde peut être rejouée : un invité peut revenir à une sauvegarde plus ancienne, ou copier la sienne sur un
  autre appareil. Sans enjeu (étapes gratuites uniquement, aucun classement), donc accepté.
- Les instances d'exercice déjà récompensées ne sont pas sauvegardées : après reprise, une même question (même seed)
  pourrait rapporter de nouveau des points. Les seeds étant tirées au hasard, c'est rare et accepté.
- Si les clés de protection des données changent (perte du dossier `DataProtection:KeysPath`), les sauvegardes existantes
  sont ignorées : l'invité repart de zéro.
- Reprise dans un profil enfant à la création du compte : voir [ADR-0020](0020-reprise-partie-invite-compte.md).
- Non fait : sauvegarde dans le client Unity.
