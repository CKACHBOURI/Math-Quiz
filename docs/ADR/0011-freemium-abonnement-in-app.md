# ADR-0011 — Offre gratuite / Premium et abonnement vendu dans l'application mobile

- Statut : accepté — 2026-12-12 (règles chiffrées provisoires, à confirmer par le porteur de projet)
- Modifié par [ADR-0021](0021-offre-par-aventure.md) : l'offre des étapes du jeu se décide par aventure.
- Complété par [ADR-0023](0023-paiement-web.md) : l'abonnement se vend aussi sur le site web (prestataire de paiement).
- Formules et contenu gratuit remplacés par [ADR-0025](0025-gratuit-avec-publicite-solo-famille.md) : jeu ouvert avec publicité, abonnements Solo et Famille.

## Contexte
Décision du porteur de projet : l'application mobile vend l'abonnement ; une partie des exercices est gratuite et
l'application incite à s'abonner. MathQuiz ne doit jamais stocker de données bancaires.

## Décision
- **Offre par contenu** : chaque exercice porte `accessTier` (`Free` ou `Premium`, défaut `Premium` : un contenu n'est
  gratuit que s'il est déclaré comme tel dans son fichier JSON). Jeu de démonstration : le premier modèle et le premier
  exercice fixe de chaque niveau sont gratuits (18 contenus sur 54).
- **Profils enfants** : 1 sans abonnement, 4 avec (`Plans:FreeMaxChildProfiles`, `Plans:PremiumMaxChildProfiles`).
- **Contrôle côté serveur** : un contenu Premium n'est ni servi ni corrigé sans abonnement actif (403 `premium-required`).
  Le catalogue liste quand même les contenus Premium avec `locked: true`, pour que l'application montre ce que débloque l'abonnement.
- **Paiement par la boutique** (App Store / Google Play) : l'application transmet le jeton d'achat, le serveur le vérifie
  auprès de la boutique (`IStorePurchaseVerifier`) puis rattache l'abonnement au compte parent. Un achat
  (`Store` + `OriginalTransactionId`) ne peut débloquer qu'un seul compte. Aucune donnée bancaire ne transite par MathQuiz.
- **Vérificateur simulé** (`Billing:Verifier=Simulated`) pour le développement et les tests uniquement : jetons
  `sim:{transaction}:{jours}` / `sim:{transaction}:expired`, achats marqués sandbox. Refusé au démarrage en production.

## Incitation à s'abonner : règles pour l'application Unity
- L'offre d'abonnement s'adresse **au parent**, jamais à l'enfant : écrans d'achat derrière un **contrôle parental**
  (portail que l'enfant ne peut pas franchir seul), comme l'exigent les règles des boutiques pour les applications destinées aux enfants.
- Côté enfant : un contenu verrouillé est simplement signalé (cadenas, « demande à un adulte ») ; pas de compte à rebours,
  pas de fausse urgence, pas de répétition insistante, pas de récompense conditionnée à l'achat, pas de loot box.

## Conséquences
- **Pas encore fait** : vérification réelle auprès de l'App Store Server API et de la Google Play Developer API,
  notifications serveur des boutiques (renouvellement, remboursement, résiliation), restauration d'achats multi-appareils,
  droits Premium hors ligne. Sans vérificateur réel, la production reste en `Billing:Verifier=None` (achat refusé, 503).
- La suppression du compte ne résilie pas l'abonnement : la boutique reste le seul endroit où le résilier
  (l'application doit le rappeler avant la suppression).
- Les identifiants produits (`Billing:PremiumProductIds`) et le périmètre gratuit sont à valider avant publication.
