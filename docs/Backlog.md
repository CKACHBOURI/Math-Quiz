# Backlog produit

Priorités : **P1** MVP jouable, **P2** commercialisation, **P3** évolutions. Statut : ✅ fait (lot 1), 🔜 lot suivant, ⏳ planifié.

## E1 — Socle technique
| ID | Élément | Prio | Statut |
|---|---|---|---|
| E1.1 | Solution .NET 10 modulaire, CPM, analyse statique bloquante | P1 | ✅ |
| E1.2 | Projet DACPAC + alignement EF Core testé | P1 | ✅ |
| E1.3 | Docker Compose (SQL Server, déploiement DACPAC, API, Nginx) | P1 | ✅ (non exécuté) |
| E1.4 | Pipeline CI Azure DevOps | P1 | ✅ (non exécuté) |
| E1.5 | Tests d'intégration SQL Server (Testcontainers) | P1 | 🔜 |
| E1.6 | OpenTelemetry, Serilog, logs structurés sans données personnelles | P1 | 🔜 |
| E1.7 | Pipelines de déploiement DEV/INT/REC/PRD avec approbations et rollback | P2 | ⏳ |

## E2 — Référentiel pédagogique
| ID | Élément | Prio | Statut |
|---|---|---|---|
| E2.1 | Modèle système éducatif → programme → cycle → niveau → domaine → chapitre → compétence → prérequis | P1 | ✅ |
| E2.2 | Import JSON idempotent avec détection de cycles de prérequis | P1 | ✅ |
| E2.3 | Vérification des compétences par un enseignant contre les programmes officiels (`referenceVerified`) | P1 | 🔜 (humain) |
| E2.4 | Sous-compétences, objectifs, ressources, traductions | P2 | ⏳ |

## E3 — Moteur mathématique et contenus
| ID | Élément | Prio | Statut |
|---|---|---|---|
| E3.1 | Rationnels exacts, expressions sûres, génération déterministe, QCM, distracteurs, erreurs fréquentes | P1 | ✅ |
| E3.2 | Validation mathématique automatique des contenus | P1 | ✅ |
| E3.3 | 9 niveaux, tout en QCM (ADR-0027) : 108 compétences, 280 modèles (dont 72 problèmes sur les monuments), 239 exercices fixes ; relecture pédagogique à faire | P1 | ✅ |
| E3.4 | Types : réponses multiples, texte à trous, association, classement, droite graduée, expressions littérales | P1 | 🔜 |
| E3.5 | Packs de contenu hors ligne (manifeste, checksum, signature, téléchargement incrémental) | P1 | 🔜 |
| E3.6 | Montée en volume vers 2 700 modèles / 13 500 exercices | P2 | ⏳ |

## E4 — Génération IA (MathQuiz.ExerciseGenerator.AI)
| ID | Élément | Prio | Statut |
|---|---|---|---|
| E4.1 | Abstraction Microsoft.Extensions.AI (Azure OpenAI, OpenAI, Ollama), prompts versionnés, sorties JSON structurées | P2 | ⏳ |
| E4.2 | Pipeline : extraction → génération → validation schéma/maths → doublons → validation humaine | P2 | ⏳ |
| E4.3 | Suivi tokens/coûts, retry/backoff, dry-run, batch, reprise | P2 | ⏳ |

## E5 — Comptes, mineurs, RGPD
| ID | Élément | Prio | Statut |
|---|---|---|---|
| E5.1 | ASP.NET Core Identity : compte parent, confirmation email, MFA facultative | P1 | ✅ lot 2 (MFA non faite) |
| E5.2 | Profils enfants pseudonymes, mode invité local, rattachement ultérieur | P1 | 🟡 lot 2 : profils faits ; invité local / rattachement à faire (Unity) |
| E5.3 | Association d'appareil (code/QR à usage unique, expiration, tentatives limitées), rotation des refresh tokens | P1 | 🔜 |
| E5.4 | Registre des consentements, politiques versionnées, export/suppression, rétention | P1 | 🟡 lot 2 : registre, versions, export, suppression ; durées de rétention à fixer |
| E5.5 | Modèle de menaces comptes enfants / appareils / paiements ; analyse AIPD | P1 | ⏳ |

## E6 — Jeu Unity (un monde jouable)
| ID | Élément | Prio | Statut |
|---|---|---|---|
| E6.1 | Projet Unity 2D, intégration du moteur (vérif IL2CPP), SQLite local | P1 | ⏳ |
| E6.2 | Premier monde, personnage, combats mathématiques, XP, récompenses | P1 | 🟡 lot 3 : mondes, stages, étoiles, déverrouillage et progression côté serveur + prototype web ; Unity à faire |
| E6.3 | File de synchronisation par lots, idempotence, revalidation serveur par seed | P1 | ⏳ |

## E7 — Progression adaptative
Maîtrise par compétence (NotStarted → Mastered / NeedsReview), répétition espacée, révision des prérequis, recommandations. P1 ⏳

## E8 — Portails Blazor
Admin pédagogique (validation, publication, audit) P1 ⏳ ; espace parental (progression, temps de jeu, appareils, consentements) P1 ⏳.

## E9 — Monétisation
Freemium, Google Play Billing, validation serveur des achats, droits Premium hors ligne, webhooks idempotents. P2 🟡 lot 2 : offre gratuite/Premium, droits côté serveur, rattachement d'achat (vérificateur simulé) ; vérificateurs App Store / Google Play, notifications serveur des boutiques et droits hors ligne à faire. Jeu ouvert avec publicité sans traceur, formules Solo et Famille : fait (ADR-0025) ; annonceurs réels, validation juridique et régie Android à faire

## E10 — Mise en production
Audit sécurité et RGPD, tests de charge, sauvegardes chiffrées et restauration, supervision, publication Android. P2 🟡 application Android de développement faite (Capacitor, ADR-0026) ; achats Google Play, connexion gardée, signature et publication à faire
