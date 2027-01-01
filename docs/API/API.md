# API REST v1

Base : `/api/v1`. Erreurs au format ProblemDetails (RFC 9457). OpenAPI : `/openapi/v1.json` (développement ou `OpenApi:Enabled=true`).

| Méthode | Route | Description |
|---|---|---|
| GET | `/school-levels` | Niveaux CP → 3ème avec cycle |
| GET | `/domains` | Domaines mathématiques |
| GET | `/chapters?schoolLevel=` | Chapitres (404 si niveau inconnu) |
| GET | `/skills?schoolLevel=&domain=&chapter=&search=&page=&pageSize=` | Compétences paginées (max 100/page) avec prérequis |
| GET | `/exercises?schoolLevel=&skill=&kind=&difficulty=&page=&pageSize=` | Catalogue (sans réponses), avec `accessTier` et `locked` |
| GET | `/exercises/{code}` | Exercice fixe jouable (sans réponse) |
| POST | `/exercises/generate` | `{ templateCode, seed?, count (1–20) }` → instances jouables + seeds |
| POST | `/exercises/validate` | `{ exerciseCode, answer, seed?, hintUsed }` → correction serveur ; sans compte, chaque envoi est un 1er essai : réponse attendue révélée seulement après réussite (ADR-0015) |
| GET | `/health/live`, `/health/ready` | Vivacité ; disponibilité (base de données) |

Exemple de correction :
```json
{ "outcome": "Incorrect", "isCorrect": false, "feedback": "Ce n'est pas encore ça. Regarde l'indice et réessaie !",
  "errorCode": null, "correctAnswer": "20", "explanation": "BC² = 12² + 16² = 400, donc BC = 20 cm.", "experienceEarned": 0 }
```

Protections : limitation de débit par IP sur `generate`/`validate` (`RateLimiting:PermitPerMinute`, 429), CORS restreint
aux origines configurées, en-têtes de sécurité (CSP, X-Frame-Options, nosniff), HSTS hors développement,
validation des entrées (400), aucun détail interne dans les erreurs 500.

Les routes d'exercices sont accessibles sans compte : seul le contenu gratuit est alors servi. Avec un jeton (`Authorization: Bearer …`),
les droits du compte s'appliquent. Un contenu Premium sans abonnement répond **403** avec `"code": "premium-required"` ;
il reste listé dans le catalogue avec `locked: true` pour que l'application puisse proposer l'abonnement (au parent, voir ADR-0011).

## Compte parent (lot 2)

| Méthode | Route | Description |
|---|---|---|
| POST | `/account/register` | `{ email, password, acceptTermsOfService, acceptPrivacyPolicy, consentChildDataProcessing, confirmParentalAuthority, documentsVersion }` → 202 et e-mail de confirmation |
| GET | `/account/confirm-email?userId=&code=` | Lien reçu par e-mail |
| POST | `/account/resend-confirmation` | `{ email }` → 202 |
| POST | `/account/login` | `{ email, password }` → `{ tokenType, accessToken, expiresIn, refreshToken }` ; 403 `email-not-confirmed` |
| POST | `/account/refresh` | `{ refreshToken }` → nouveaux jetons |
| POST | `/account/forgot-password` | `{ email }` → 202, code envoyé par e-mail |
| POST | `/account/reset-password` | `{ email, resetCode, newPassword }` → 204 |
| GET 🔒 | `/account` | E-mail, offre (`Free`, `Solo` ou `Family`), nombre max. de profils, abonnement |
| POST 🔒 | `/account/change-password` | `{ currentPassword, newPassword }` → 204 |
| GET 🔒 | `/account/consents` | Historique des consentements |
| POST 🔒 | `/account/consents/child-data` | `{ documentsVersion }` : redonner le consentement |
| DELETE 🔒 | `/account/consents/child-data` | Retrait : supprime tous les profils enfants et leur progression |
| GET 🔒 | `/account/export` | Export JSON de toutes les données (RGPD art. 15 et 20) |
| POST 🔒 | `/account/delete` | `{ password }` → suppression définitive du compte et des données |

Les réponses à l'inscription et au mot de passe oublié sont identiques que l'adresse existe ou non (pas d'énumération) ;
la connexion répond 401 de la même façon pour un compte inconnu, un mauvais mot de passe ou un compte verrouillé
(5 échecs → 15 minutes). Jeton d'accès : 15 minutes ; jeton de renouvellement : 30 jours, invalidé par un changement
de mot de passe. Limite de débit dédiée (`RateLimiting:AuthenticationPermitPerMinute`, 10/min/IP en production).

## Profils enfants et progression 🔒

| Méthode | Route | Description |
|---|---|---|
| GET / POST | `/children` | Liste ; création `{ displayName, schoolLevel, avatarCode }` (409 `child-profile-limit-free` au-delà de l'offre) |
| GET / PUT / DELETE | `/children/{id}` | Consultation, modification, suppression définitive |
| GET | `/children/{id}/progress` | XP total, nombre de réponses, progression par compétence |
| POST | `/children/{id}/guest-progress` | `{ save }` (sauvegarde de `GET /guest/save`) → `{ stagesImported, starsImported, totalExperience }` : reprend une partie invité dans un profil **qui n'a pas encore joué** (ADR-0020). 400 sauvegarde illisible ou modifiée, 409 `guest-save-level-mismatch` (autre classe), `guest-save-expired` (plus de 90 jours), `child-has-progress` |
| POST | `/children/{id}/answers` | Même corps que `/exercises/validate` ; corrige et enregistre. Le numéro d'essai est compté par le serveur à partir de l'historique de l'enfant pour cette instance ; réponse attendue révélée après réussite ou au 2e essai. Une instance (code + seed) ne rapporte des XP qu'une fois (`alreadyRewarded`) |

Un profil d'une autre famille répond 404.

## Mondes et stages 🔒 (lot 3)

| Méthode | Route | Description |
|---|---|---|
| GET | `/children/{id}/worlds` | Carte : aventures de la classe dans l'ordre (`isRecommended`, étoiles gagnées / max, `locked` tant que la dernière étape de l'aventure précédente n'a pas d'étoile, score `earnedPoints` / `maxPoints` : 1 point par bonne réponse, meilleur résultat de chaque étape) et stages (`locked`, `lockReason` : `premium`, `previous-world` ou `previous-stage`, `bestStars`, `bestPoints` sur `questionCount`, `completedCount`) |
| POST | `/children/{id}/stages/{code}/runs` | Lance une partie (201) : `{ runId, questions[] }` tirées par le serveur, sans les réponses ni les seeds (`seed: null`). 403 `premium-required`, 409 `stage-locked` |
| POST | `/children/{id}/stage-runs/{runId}/answers` | `{ questionIndex, answer, hintUsed }`. Mode évaluation (ADR-0017) : une seule réponse par question, aucune correction avant la fin. Réponse : `result`, `attemptsUsed`, `questionFinished` et, à la dernière question, `completion` (`stars` sur `maxStars` = 5, `correctCount`, `scorePercent`, `newStars`, `bonusExperience`, `nextStageCode`, `nextStageUnlocked`, `review` : `{ questionIndex, isCorrect, feedback, correctAnswer, explanation }` par question). 409 si la question ou la partie est terminée |

Barème : 1 point au 1er essai, ½ au 2e ; 50 % → ★, 70 % → ★★, 90 % → ★★★ ; +10 XP par nouvelle étoile.

Dans `review`, une réponse fausse sans message ciblé (erreur fréquente, unité, fraction à simplifier) porte le message
« Ce n'est pas la bonne réponse. Regarde la correction juste en dessous. » : la question est terminée, on ne peut plus réessayer.

`completion.ad` (profil enfant et invité) : publicité à montrer avant la suite, ou `null` :
`{ advertiser, title, text, imageUrl, closeAfterSeconds }`. Toutes les `Ads:EveryStages` étapes réussies (2 par défaut),
jamais après une étape ratée ni pour un abonné (ADR-0025).

## Mode invité (ADR-0018)

Jouer sans compte tous les stages d'une classe, avec publicité (ADR-0025). Aucune donnée personnelle ; la progression n'existe qu'en mémoire
du serveur, le temps de la session (2 h sans activité, 24 h au plus ; effacée au redémarrage). Toutes les routes sauf la
création demandent l'en-tête `X-Guest-Session: <token>` ; session absente, inconnue ou expirée → 401 `guest-session-expired`.

| Méthode | Route | Description |
|---|---|---|
| POST | `/guest/sessions` | `{ schoolLevel, save? }` → 201 `{ token, schoolLevel, totalExperience, idleTimeoutMinutes, restored }`. Le jeton (256 bits) est secret. `save` : sauvegarde renvoyée par `GET /guest/save` ; reprise si elle est intacte, de la même classe et de moins de 90 jours (`restored: true`), ignorée sinon. 400 si la classe est inconnue, 503 si le mode invité est fermé ou saturé. Limité comme l'authentification |
| GET | `/guest/session` | Classe et XP de la session |
| POST | `/guest/save/preview` | `{ save }` → `{ schoolLevel, stages, stars, totalExperience, savedAtUtc }` : ce qu'un profil reprendrait (ADR-0020). 400 si la sauvegarde est illisible, modifiée ou trop ancienne |
| GET | `/guest/save` | `{ save, schoolLevel, savedAtUtc }` : progression de la session (étoiles, parties, XP), chiffrée et signée par le serveur, que le navigateur garde pour la reprendre plus tard (ADR-0019) |
| DELETE | `/guest/session` | Termine la session et efface sa progression (204) |
| GET | `/guest/worlds` | Même carte que `/children/{id}/worlds` ; les stages Premium sont verrouillés `premium` |
| POST | `/guest/stages/{code}/runs` | Comme pour un enfant : 201, 403 `premium-required`, 409 `stage-locked`, 404 pour un stage d'une autre classe |
| POST | `/guest/stage-runs/{runId}/answers` | Comme pour un enfant (mode évaluation, bilan à la fin). Une partie d'une autre session répond 404 |

Réglages : section `GuestSessions` (`Enabled`, `MaxSessions` = 5000, `IdleTimeout`, `MaxLifetime`, `MaxOpenRuns` = 3, `SaveLifetime` = 90 jours).

## Abonnement 🔒

| Méthode | Route | Description |
|---|---|---|
| GET | `/subscription` | Offre en cours |
| POST | `/subscription/purchases` | `{ store: AppStore\|GooglePlay, productId, purchaseToken }` : achat in-app vérifié par le serveur. 409 `purchase-already-linked` si l'achat appartient à un autre compte ; 503 si la vérification n'est pas configurée |

Non inclus : vérification réelle auprès de l'App Store et de Google Play (seul le vérificateur simulé de développement existe),
synchronisation hors ligne, administration (routes du cahier des charges §17).

## Paiement sur le site web (ADR-0023)

| Méthode | Route | Description |
|---|---|---|
| GET | `/billing/web/plans` | Formules `[{ code, label, price, maxChildProfiles }]` (`solo`, `family`) ; vide si le paiement web est désactivé |
| POST | `/billing/web/checkout` 🔒 | `{ plan, acceptImmediateAccess }` → `{ url }` de la page de paiement du prestataire. `acceptImmediateAccess` obligatoire (renonciation au délai de rétractation, enregistrée comme consentement `ImmediateAccessWaiver`). 400 formule inconnue ou renonciation absente, 409 `already-subscribed` (même formule ou formule moins complète) ou `change-plan-in-store` (abonnement pris dans une boutique), 503 paiement web indisponible |
| POST | `/billing/web/notifications` | Notification signée du prestataire (en-tête de signature propre au prestataire) : crée ou met à jour l'abonnement `Web`. 400 si la signature est invalide |

Réglages : `Billing:Web:Provider` (`None` par défaut, `Simulated` en développement — interdit en production),
`Billing:Web:PublicBaseUrl` (adresses de retour), `Billing:Web:Plans`. Avec le prestataire simulé, la page de paiement
est servie par l'API (`/billing/web/simulated/{session}`, hors OpenAPI). `/subscription/purchases` refuse le canal `Web`.
