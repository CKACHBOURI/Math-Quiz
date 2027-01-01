# Passer au paiement réel (site web et boutiques)

Cette procédure décrit comment passer des paiements **simulés** (développement) aux paiements **réels** au moment du
déploiement. Elle s'appuie sur [ADR-0011](../ADR/0011-freemium-abonnement-in-app.md) (abonnement dans les boutiques) et
[ADR-0023](../ADR/0023-paiement-web.md) (abonnement payé sur le site).

> Aucune vente réelle ne doit être ouverte sans l'accord explicite du porteur de projet (AGENTS.md, règle 14) : ouverture des
> comptes, contrats, prix, TVA et textes juridiques relèvent de sa décision.

## 1. Principe

Le serveur ne parle aux prestataires de paiement qu'à travers des **adaptateurs**, choisis par configuration :

| Canal | Réglage | Valeurs disponibles aujourd'hui | À livrer |
|---|---|---|---|
| Site web | `Billing:Web:Provider` | `None` (défaut, paiement web fermé), `Simulated` (développement) | `Stripe` |
| Application mobile | `Billing:Verifier` | `None` (défaut, achats refusés), `Simulated` (développement) | vérificateurs App Store et Google Play |

- **Garde-fou** : en environnement `Production`, le serveur refuse de démarrer avec `Simulated` sur l'un ou l'autre canal
  (`ProductionGuards`). Avec `None`, la vente est simplement fermée (réponse 503) : c'est l'état sûr par défaut.
- **Ce qui ne change pas** : les droits Premium (`EntitlementService`), la table `Billing.Subscription` (canaux `AppStore`,
  `GooglePlay`, `Web`), la renonciation au délai de rétractation, la page web. Seuls les adaptateurs et la configuration changent.
- **Seule source de vérité** : la vérification serveur auprès de la boutique, ou la notification signée du prestataire web.
  La page de retour après paiement ne prouve rien et n'active jamais l'abonnement.

## 2. Comptes et contrats (porteur de projet)

| Prestataire | À faire | Ce qu'il faut transmettre à l'équipe (jamais par e-mail ni dans Git) |
|---|---|---|
| **Stripe** (site web) | Créer le compte, compléter l'activation du mode *live* (entreprise, compte bancaire, TVA), créer deux produits mensuels : « MathQuiz Solo » (3 €) et « MathQuiz Famille » (4,99 €) | Clés de **test** d'abord : clé secrète `sk_test_…`, identifiants de prix `price_…` ; plus tard les équivalents *live* |
| **Apple** (iPhone, iPad) | Apple Developer Program, accord « Paid Apps » signé, informations bancaires et fiscales, abonnements auto-renouvelables dans App Store Connect (groupe d'abonnement, prix) | Identifiant de l'application (bundle id), clé d'API App Store Server (fichier `.p8`, identifiant de clé, identifiant d'émetteur) |
| **Google** (Android) | Google Play Console, profil de paiements (compte marchand), abonnements et offres de base | Nom du paquet de l'application, compte de service Google Cloud autorisé sur la Play Console (fichier JSON) |

Les **identifiants produits** doivent correspondre à la configuration : boutiques `mathquiz.solo.monthly` et
`mathquiz.family.monthly` (`Billing:PremiumProductIds`) ; site web `mathquiz.solo.web.monthly` et
`mathquiz.family.web.monthly` (`Billing:Web:Plans`). Le prix affiché (`Price`) doit être identique à celui du prestataire (ADR-0025).

## 3. Adaptateurs à développer (équipe)

| Adaptateur | Contenu | Tests |
|---|---|---|
| **Stripe** (`Billing:Web:Provider=Stripe`) | Page de paiement Stripe Checkout en mode abonnement (identifiant du compte parent en métadonnées) ; notifications (*webhooks*) vérifiées avec le secret de signature : paiement, renouvellement, impayé, résiliation, remboursement ; passage de Solo à Famille en modifiant l'abonnement existant (`ReplacesSubscriptionId`) ; portail client Stripe pour gérer et résilier depuis l'espace parent | Mode test Stripe, cartes de test, outil Stripe CLI pour rejouer les notifications |
| **App Store** | Vérification des transactions signées (App Store Server API) et des notifications serveur (*App Store Server Notifications V2*), avec la chaîne de certificats d'Apple | Bac à sable (*sandbox*) d'App Store Connect |
| **Google Play** | Lecture de l'état d'un abonnement (Google Play Developer API) et notifications en temps réel (*Real-time developer notifications*, via Pub/Sub) | Testeurs de licence de la Play Console |

Les noms exacts des nouveaux réglages (clés, secrets) seront fixés avec chaque adaptateur et ajoutés à ce document et à
`.env.example`. Chaque adaptateur doit rester idempotent (une même notification peut arriver plusieurs fois) et ne jamais
journaliser de jeton, de secret ou de donnée personnelle.

## 4. Configuration du serveur

Les secrets vont **uniquement** dans `deployment/.env` (droits 600) ou dans le coffre de secrets de l'hébergeur, jamais dans
Git ni dans `appsettings*.json`. La pile Docker les transmet à l'API sous forme de variables d'environnement
(`deployment/docker-compose.yml`).

Réglages existants :

| Variable `.env` | Réglage de l'API | Valeur en production |
|---|---|---|
| `MATHQUIZ_BILLING_VERIFIER` | `Billing:Verifier` | `None` jusqu'à la livraison des vérificateurs des boutiques |
| `MATHQUIZ_BILLING_WEB_PROVIDER` | `Billing:Web:Provider` | `None`, puis `Stripe` une fois l'adaptateur livré |
| `MATHQUIZ_SITE_BASE_URL` | `Billing:Web:PublicBaseUrl` | Adresse publique du site, ex. `https://mathquiz.fr` (pages de retour après paiement) |

Identifiants de prix (après création chez Stripe), en variables d'environnement de l'API :
`Billing__Web__Plans__0__ProviderPriceId=price_…` (Solo) et `Billing__Web__Plans__1__ProviderPriceId=price_…` (Famille),
dans l'ordre de `Billing:Web:Plans`.

Adresses à déclarer chez les prestataires (HTTPS obligatoire) :

| Prestataire | Adresse |
|---|---|
| Stripe (notifications) | `https://<domaine-api>/api/v1/billing/web/notifications` |
| Apple, Google (notifications serveur) | Routes créées avec leurs adaptateurs ; à reporter ici |

## 5. Recette avant l'ouverture

Sur un environnement de préproduction (`ASPNETCORE_ENVIRONMENT=Staging`), avec les **clés de test** et les bacs à sable :

- [ ] Paiement web Solo et Famille : retour sur le site, abonnement actif, plus de publicité.
- [ ] Passage de Solo à Famille : un seul abonnement, un seul prélèvement.
- [ ] Paiement annulé sur la page du prestataire : rien n'est activé.
- [ ] Renouvellement, impayé (période de grâce), résiliation, remboursement : l'état de l'abonnement suit.
- [ ] Notification à la signature invalide : refusée (400), aucune modification.
- [ ] Même notification reçue deux fois : un seul abonnement.
- [ ] Achat dans l'application (iOS, Android), restauration des achats, résiliation depuis la boutique.
- [ ] Compte déjà abonné à la même formule : le paiement web est refusé (pas de double paiement).
- [ ] Renonciation au délai de rétractation présente dans l'export RGPD du compte.
- [ ] Suppression du compte : rappel que la résiliation se fait chez la boutique ou le prestataire.
- [ ] Journaux : aucun jeton, secret, numéro de carte ni donnée personnelle.

## 6. Cadre légal (porteur de projet)

- Conditions générales de vente et texte de renonciation au délai de rétractation (contenu numérique fourni immédiatement),
  relus et validés ; le texte de la case à cocher de la page web en dépend.
- TVA : régime et taux selon les pays de vente (Stripe Tax ou gestion comptable ; les boutiques collectent la TVA pour leurs ventes).
- Politique de confidentialité mise à jour : le prestataire de paiement et les boutiques reçoivent des données du parent.
- Factures et comptabilité : rapprochement des versements des prestataires.

## 7. Mise en ligne

1. Déployer la version qui contient les adaptateurs, encore avec `None` (vente fermée) : vérifier que tout démarre.
2. Renseigner les clés **live** et les identifiants de prix *live*, déclarer les adresses de notification *live*.
3. Passer `MATHQUIZ_BILLING_WEB_PROVIDER=Stripe` (et le réglage des boutiques une fois livré), redémarrer l'API.
4. Faire un achat réel de contrôle, puis le rembourser ; vérifier l'état de l'abonnement à chaque étape.
5. Surveiller les premiers jours : notifications reçues et échouées (tableaux de bord des prestataires), erreurs de l'API.

**Retour arrière** : remettre `None` et redémarrer ferme immédiatement la vente sans toucher aux abonnements existants, qui
restent valides jusqu'à leur échéance.
