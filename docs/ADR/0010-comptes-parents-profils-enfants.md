# ADR-0010 — Comptes parents, profils enfants et consentements

- Statut : accepté — 2026-12-12

## Contexte
Le public est mineur (CP → 3ème). En France, le consentement au traitement des données d'un enfant de moins de 15 ans
doit être donné par le titulaire de l'autorité parentale. Les données doivent être minimisées, exportables et supprimables.

## Décision
- **Seul le parent a un compte** (ASP.NET Core Identity, stockage EF Core dans le schéma `Accounts`) : e-mail + mot de passe
  (10 caractères min., au moins un chiffre et une minuscule), confirmation d'e-mail obligatoire, verrouillage après 5 échecs (15 min).
- **L'enfant a un profil de jeu**, sans identifiants : pseudonyme (2–20 caractères, refus de ce qui ressemble à un e-mail
  ou à un téléphone), niveau scolaire, code d'avatar. Ni nom réel, ni date de naissance, ni photo, ni e-mail.
  L'enfant joue sur l'appareil où le parent s'est connecté.
- **Consentements tracés** à l'inscription (CGU, politique de confidentialité, traitement des données des enfants,
  attestation d'autorité parentale) avec la version des documents (`Legal:CurrentDocumentsVersion`). Le retrait du
  consentement « données des enfants » supprime tous les profils et leur progression. Aucune adresse IP n'est conservée.
- **Jetons « bearer » d'Identity** (pas de JWT maison) : jeton d'accès de 15 min, jeton de renouvellement de 30 jours
  invalidé par un changement de mot de passe (security stamp). Les clés Data Protection sont persistées
  (`DataProtection:KeysPath`, volume Docker `dpkeys`).
- **Droits RGPD** : export JSON complet (`GET /account/export`), suppression définitive avec ressaisie du mot de passe
  (cascade sur toutes les données de la famille).
- **Anti-énumération** : inscription, renvoi de confirmation et mot de passe oublié répondent de la même façon que
  l'adresse existe ou non ; la connexion ne distingue pas compte inconnu, mauvais mot de passe et verrouillage.
- **Progression** : chaque réponse est corrigée côté serveur puis enregistrée (résultat, XP ; pas la réponse saisie).
  Une instance d'exercice (code + seed) ne rapporte des XP qu'une fois. Les XP ne sont jamais retirés.

## Conséquences
- Le jeton d'accès reste valable jusqu'à son expiration (15 min) même après un changement de mot de passe ou une suppression.
- E-mails : `Email:Mode=Smtp` en production (relais à choisir) ; `PickupDirectory` (fichiers locaux) en développement et tests,
  refusé au démarrage en production, comme `Billing:Verifier=Simulated` et l'absence de `DataProtection:KeysPath`.
- Non fait : double authentification du parent, association d'appareil par code/QR, mode invité hors ligne, durées de
  rétention (comptes inactifs), textes juridiques eux-mêmes (CGU et politique de confidentialité à rédiger avec un juriste).
- Les colonnes `PhoneNumber`/`TwoFactorEnabled` du schéma Identity existent mais ne sont pas utilisées.
