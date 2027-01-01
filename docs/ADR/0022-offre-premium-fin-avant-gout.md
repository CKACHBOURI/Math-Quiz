# ADR-0022 — Proposer l'abonnement à la fin de l'avant-goût, derrière un contrôle parental

- Statut : accepté — 2026-12-15
- Applique [ADR-0011](0011-freemium-abonnement-in-app.md) (l'offre s'adresse au parent) au découpage de
  [ADR-0021](0021-offre-par-aventure.md) (1re aventure gratuite, première étape des suivantes en avant-goût).
- Moment de l'offre remplacé par [ADR-0025](0025-gratuit-avec-publicite-solo-famille.md) : lien sur l'écran de publicité. Le contrôle parental reste.

## Contexte
L'avant-goût (première étape de la 2e aventure) est le moment où l'enfant a fini une aventure complète et découvert la
suivante : c'est le bon moment pour proposer l'abonnement. Les règles des boutiques pour les applications destinées aux
enfants, et celles du projet, interdisent de présenter un achat à l'enfant ou de le mettre sous pression.

## Décision
- **Quand** : dans le bilan d'une étape réussie (au moins une étoile) dont l'étape suivante est fermée par `premium`.
  Avec le découpage actuel, c'est la fin de l'avant-goût de la 2e aventure.
- **Côté enfant** : un encart « 🔒 La suite de l'aventure t'attend ! » qui nomme l'étape suivante et dit « Demande à un
  adulte de regarder avec toi », avec un seul bouton « Je suis un adulte ». Ni prix, ni compte à rebours, ni insistance ;
  « Rejouer » et « Ma carte » restent disponibles.
- **Contrôle parental** (parent connecté) : le mot de passe du compte parent est demandé et vérifié par le serveur
  (connexion). Ce n'est qu'ensuite que l'offre Premium s'affiche : avantages, mensuel ou annuel sans engagement, paiement
  sur le site chez le prestataire de paiement ([ADR-0023](0023-paiement-web.md)) ou dans l'application mobile (boutiques).
- **Invité** : pas de paiement possible sans compte ; l'adulte est invité à créer un compte parent gratuit, la partie de
  l'enfant étant reprise dans son profil (ADR-0020), puis à choisir l'abonnement.

## Conséquences
- Le moment de l'offre suit le contenu : changer l'avant-goût dans `content/Worlds` déplace l'offre, sans code.
- Aucun prix n'est affiché par MathQuiz : il viendra de la boutique (l'application Unity devra lire les prix des produits).
- À faire dans le client Unity : même encart, contrôle parental natif et achat in-app réel (avec la vérification réelle
  des achats, toujours à faire, ADR-0011).
