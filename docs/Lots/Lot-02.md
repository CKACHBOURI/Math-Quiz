# Bilan du lot 2 — Comptes, profils enfants, progression, offre gratuite / Premium

Date : 2026-12-12. Décisions : [ADR-0010](../ADR/0010-comptes-parents-profils-enfants.md), [ADR-0011](../ADR/0011-freemium-abonnement-in-app.md).

## Terminé
- **Compte parent** (ASP.NET Core Identity) : inscription avec 4 consentements tracés et versionnés, confirmation
  d'e-mail obligatoire, connexion par jetons (accès 15 min, renouvellement 30 jours), mot de passe oublié par code,
  changement de mot de passe, verrouillage après 5 échecs, réponses non énumérantes, limite de débit dédiée.
- **Profils enfants** pseudonymes (pseudonyme, niveau, avatar) : création, modification, suppression, isolement par famille.
- **Progression** : réponses corrigées côté serveur et enregistrées, XP attribués une seule fois par instance, agrégat par compétence.
- **Offre gratuite / Premium** : `accessTier` par contenu (18 gratuits sur 54), contrôle serveur sur consultation,
  génération et correction (403 `premium-required`), contenus Premium listés comme verrouillés, limite de profils (1 / 4).
- **Abonnement in-app** : rattachement d'un achat vérifié au compte, un achat = un seul compte, achats expirés sans effet.
  Vérificateur **simulé** pour le développement et les tests.
- **RGPD** : export JSON complet, suppression définitive du compte (cascade), retrait du consentement « données des enfants »
  (supprime les profils).
- **Garde-fous de production** : démarrage refusé avec e-mails en fichiers, vérificateur simulé, confirmation d'e-mail
  désactivée, clés Data Protection non persistées ou contenus non publiés exposés.
- **Base** : schémas `Accounts`, `Progress`, `Billing` (9 tables) et colonne `Exercise.AccessTier` dans le DACPAC, alignés
  avec EF Core (test `SchemaAlignmentTests`).
- **Docker Compose** : volume `dpkeys` pour les clés, variables SMTP et `Billing__Verifier` (voir `.env.example`).
- **Correctif Visual Studio 2026** : SDK `Microsoft.Build.Sql` 2.2.0 (compatible avec les outils SQL intégrés à VS).

## Vérifications exécutées
- `dotnet build -c Release` : 0 avertissement, 0 erreur.
- Tests : **307 réussis / 307** (moteur 150, unitaires 98, intégration 52, architecture 7).
- `dotnet list package --vulnerable --include-transitive` : aucun package vulnérable.
- API lancée en développement : inscription → e-mail (fichier) → confirmation → connexion → profil enfant →
  Premium refusé (403) → achat simulé → Premium accessible → réponse enregistrée (+20 XP) ; journaux sans e-mail ni jeton.

## Non exécuté / limites
- **Vérification réelle des achats** App Store / Google Play non implémentée : en production la vente reste désactivée
  (`Billing:Verifier=None`, 503). Notifications serveur des boutiques, restauration multi-appareils et droits hors ligne : à faire.
- Envoi SMTP réel non testé (aucun relais configuré) ; Docker Compose toujours non exécuté (Docker absent du poste).
- Tests automatisés sur SQLite uniquement. Vérification manuelle sur SQL Server LocalDB (DACPAC publié, inscription →
  achat simulé → réponse → export → suppression en cascade) ; pas encore de tests automatisés sur SQL Server.
- Pas de double authentification, pas d'association d'appareil par code/QR, pas de mode invité hors ligne.
- Le jeton d'accès reste valide jusqu'à 15 min après un changement de mot de passe ou une suppression de compte.
- Les CGU et la politique de confidentialité ne sont pas rédigées ; la version `2026-12` est un repère technique.
  Une analyse d'impact (AIPD) reste à mener.

## À décider par le porteur de projet
- Périmètre gratuit définitif, nombre de profils par offre, identifiants produits des boutiques, prix.
- Relais SMTP (e-mails transactionnels) et durées de conservation des comptes inactifs.

## Prochain lot proposé
1. Vérificateurs App Store Server API et Google Play Developer API + notifications serveur des boutiques (comptes développeur requis).
2. Tests d'intégration sur SQL Server (Testcontainers) et déploiement du DACPAC en CI.
3. Prototype Unity : connexion parent, choix du profil enfant, portail parental devant l'achat, premier monde jouable.
