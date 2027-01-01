# ADR-0025 — Tout le jeu gratuit avec publicité, abonnements Solo et Famille sans publicité

- Statut : accepté — 2026-12-31 (décision du porteur de projet)
- Remplace le découpage gratuit / Premium d'[ADR-0021](0021-offre-par-aventure.md) (le mécanisme `access` reste disponible)
  et le moment de l'offre d'[ADR-0022](0022-offre-premium-fin-avant-gout.md) (le contrôle parental reste obligatoire).
- Modifie les formules d'[ADR-0011](0011-freemium-abonnement-in-app.md) et d'[ADR-0023](0023-paiement-web.md).

## Contexte
Bloquer la suite du jeu derrière un abonnement arrêtait l'enfant. Le porteur de projet préfère un jeu entièrement ouvert,
même en invité, financé par la publicité, que le parent peut enlever en s'abonnant. Le public est mineur : la publicité ne
doit ni cibler ni suivre l'enfant, et un invité n'a pas de parent pour donner un consentement.

## Décision
- **Contenu** : toutes les aventures sont `"access": "Free"`. L'ordre des étapes et des aventures reste à respecter.
- **Formules**

  | Formule | Prix affiché | Publicité | Profils enfants |
  |---|---|---|---|
  | Invité | gratuit | oui | sans compte |
  | Gratuit | gratuit | oui | 1 |
  | Solo | 3 € / mois | non | 1 |
  | Famille | 4,99 € / mois | non | 10 (plafond contre le partage de comptes) |

- **Publicité toutes les 2 étapes réussies** (`Ads:EveryStages`), entre le bilan et la suite. Une étape ratée ne compte pas
  et n'est jamais suivie d'une publicité. Le bouton « Continuer » s'active après 5 secondes au plus (`Ads:CloseAfterSeconds`).
- **Le serveur décide** : la publicité à montrer est dans le bilan (`completion.ad`), nulle pour un abonné.
- **Sans donnée personnelle** : annonces déclarées dans la configuration (`Ads:Items`), images hébergées par MathQuiz (toute
  autre adresse est refusée au démarrage), rotation dans l'ordre, sans cookie, traceur, régie ni lien cliquable. Rien n'est
  enregistré sur les publicités vues. La mention « Publicité » et l'annonceur sont toujours affichés.
- **Offre au parent** : lien « Parents : jouer sans publicité » sur l'écran de publicité, derrière le contrôle parental.
- **Changement de formule** : Solo → Famille modifie l'abonnement web en cours (`ReplacesSubscriptionId`), sans jamais en
  ouvrir un deuxième. Un abonnement pris dans une boutique se change dans la boutique.

## Rentabilité estimée
Par abonné et par mois, TVA de 20 % et tarif public de Stripe pour les cartes européennes (1,5 % + 0,25 €, plus environ
0,7 % pour les abonnements, à vérifier sur la page de Stripe) :

| | Prix | Hors TVA | Frais | Reste |
|---|---|---|---|---|
| Solo | 3,00 € | 2,50 € | 0,32 € | 2,18 € |
| Famille | 4,99 € | 4,16 € | 0,36 € | 3,80 € |

Solo reste rentable par abonné, donc conservée. Ce calcul ne compte ni l'hébergement, ni les impôts et cotisations. Pour ne
garder que Famille, il suffit de retirer Solo de `Billing:Web:Plans` et de `Billing:PremiumProductIds`.

## Conséquences
- Le prix affiché (`Billing:Web:Plans:*:Price`) doit être identique à celui réglé chez le prestataire.
- Les anciens abonnements `mathquiz.premium.*` donnent la formule Famille.
- La publicité est désactivée par défaut (`Ads:Enabled=false`) ; les annonces du développement sont fictives.
- **À faire avant la mise en ligne** : trouver les annonceurs et choisir des annonces adaptées aux enfants ; faire valider le
  dispositif et la politique de confidentialité par un juriste ou un DPO.
- **Régie publicitaire** (application Android) : à décider dans un autre ADR. Seulement une régie certifiée pour le programme
  Familles de Google Play, sans publicité personnalisée.
- Les exercices joués seuls hors du jeu (banc d'essai) gardent leur `accessTier`.
