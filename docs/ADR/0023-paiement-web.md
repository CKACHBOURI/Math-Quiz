# ADR-0023 — Abonnement payé sur le site web (prestataire de paiement)

- Statut : accepté — 2026-12-15 (prestataire réel à brancher : Stripe pressenti, clés de test à fournir par le porteur de projet)
- Complète [ADR-0011](0011-freemium-abonnement-in-app.md) (abonnement vendu dans les boutiques) et
  [ADR-0022](0022-offre-premium-fin-avant-gout.md) (offre à la fin de l'avant-goût).
- Formules remplacées par [ADR-0025](0025-gratuit-avec-publicite-solo-famille.md) : Solo et Famille, au mois.

## Contexte
Décision du porteur de projet : l'abonnement Premium se vend dans les boutiques (application mobile) **et** sur le site web.
Sur le web, aucune boutique n'encaisse : il faut un prestataire de paiement. MathQuiz ne doit jamais voir de données
bancaires, et le client n'est jamais une source de confiance (l'adresse de retour après paiement ne prouve rien).

## Décision
- **Nouveau canal `Web`** pour les abonnements (`StoreKind.Web`, contrainte SQL `CK_Subscription_Store`). L'identifiant
  de transaction est l'identifiant d'abonnement du prestataire. La route d'achat in-app refuse ce canal.
- **Page de paiement hébergée** : `POST /billing/web/checkout { plan, acceptImmediateAccess }` renvoie l'adresse de la page
  du prestataire ; la carte bancaire ne passe jamais par MathQuiz. Retour vers `jeu.html?abonnement=ok` ou `=annule`.
- **Seule source de vérité : les notifications signées du prestataire** (`POST /billing/web/notifications`) : paiement,
  renouvellement, impayé, résiliation. Signature vérifiée (400 sinon), traitement idempotent, un abonnement n'est jamais
  déplacé vers un autre compte, produit inconnu ou compte supprimé ignorés (journalisés sans donnée personnelle). La page,
  au retour, interroge le serveur jusqu'à ce qu'il confirme l'abonnement.
- **Renonciation au délai de rétractation** : pour un contenu numérique fourni immédiatement, le parent doit demander
  l'accès immédiat et renoncer au délai de 14 jours (case à cocher obligatoire). Elle est enregistrée à chaque paiement
  comme consentement `ImmediateAccessWaiver` (version des documents, date), visible dans l'export RGPD.
- **Formules en configuration** (`Billing:Web:Plans` : code, libellé, produit MathQuiz, identifiant de prix chez le
  prestataire). Les prix ne sont jamais dans le code : ils sont fixés et affichés par le prestataire.
- **Prestataire simulé** (`Billing:Web:Provider=Simulated`) pour le développement et les tests : page de paiement servie par
  l'API, notification signée HMAC-SHA256 traitée comme une vraie, abonnements marqués sandbox. Refusé au démarrage en
  production. `None` désactive le paiement web (503).
- **Page web** : bloc « Choisir une offre » dans l'espace parent tant que le compte est gratuit (juste après l'inscription),
  et formules dans l'offre de fin d'avant-goût (derrière le contrôle parental).

## Conséquences
- **Non fait** : adaptateur Stripe (Checkout en mode abonnement, webhooks signés, portail client pour gérer et résilier),
  à écrire et tester avec les clés de test du porteur de projet ; gestion et résiliation de l'abonnement web depuis
  l'espace parent ; essai gratuit éventuel.
- **À valider par le porteur de projet avant toute mise en vente** : texte de la renonciation et conditions générales de
  vente (droit de la consommation), TVA, choix et contrat du prestataire (engagement de dépense).
- Un parent peut avoir un abonnement boutique et un abonnement web : les droits Premium restent ceux d'un compte
  (aucun cumul), mais il faut éviter le double paiement (paiement web refusé si un abonnement est déjà actif, 409).
