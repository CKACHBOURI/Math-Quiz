# ADR-0018 — Mode invité anonyme

- Statut : accepté — 2026-12-13
- Complète [ADR-0010](0010-comptes-parents-profils-enfants.md), qui listait le mode invité parmi les fonctions non faites.
- Modifié par [ADR-0025](0025-gratuit-avec-publicite-solo-famille.md) : l'invité accède à toutes les aventures de sa classe, avec publicité.

## Contexte
Pour essayer le jeu, un enfant (ou un parent) doit pouvoir jouer sans créer de compte. Le public est mineur : sans compte
parent, il n'y a pas de consentement parental, donc aucune donnée sur l'enfant ne doit être conservée. La correction doit
rester côté serveur (ADR-0007, ADR-0015) : le client n'est jamais une source de confiance.

## Décision
- **Session invité anonyme** ouverte avec la seule classe (`POST /guest/sessions`). Ni pseudonyme, ni e-mail, ni identifiant
  d'appareil, ni adresse IP conservée.
- **Jeton secret** de 256 bits aléatoires, envoyé dans l'en-tête `X-Guest-Session` (jamais dans l'URL, qui finit dans les
  journaux). Le client web le garde en `sessionStorage` : il disparaît à la fermeture de l'onglet.
- **Progression en mémoire seulement** (`GuestSessionStore`, cache dédié de taille bornée) : rien n'est écrit en base.
  Une session est effacée après 2 h sans activité, 24 h au plus, au redémarrage du serveur, ou à la demande (`DELETE`).
- **Mêmes règles de jeu** que pour un profil enfant, par le même code (`StageService.PrepareRunAsync` / `Complete`) :
  questions et seeds tirées par le serveur, une réponse par question, bilan à la fin, étoiles, verrous d'étape et d'aventure,
  XP jamais négatifs et une seule fois par instance d'exercice dans la session.
- **Offre gratuite uniquement** : l'invité a les droits d'un appelant anonyme ; les stages Premium restent verrouillés.
- **Abus** : création de session limitée comme l'authentification (par IP), parties limitées comme les exercices,
  3 parties ouvertes au plus par session, 5 000 sessions au plus en mémoire (au-delà, les moins récentes sont oubliées
  ou la création répond 503). `GuestSessions:Enabled=false` coupe le mode invité.

## Conséquences
- Aucune donnée d'enfant conservée : pas de consentement à recueillir, pas d'export ni de suppression RGPD à prévoir.
- La progression invité est perdue en quittant, sauf la sauvegarde gardée par le navigateur (voir [ADR-0019](0019-sauvegarde-progression-invite.md)) ; elle ne peut pas encore être rattachée à un compte créé ensuite.
- Sessions propres à une instance du serveur : avec plusieurs instances derrière un répartiteur, il faudra un cache
  partagé (ex. Redis) ou une affinité de session. Le déploiement actuel (une instance) n'est pas concerné.
- Non fait : reprise de la progression invité à la création du compte, mode invité dans le client Unity.
