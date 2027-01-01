# Installation et déploiement

## Poste de développement (sans Docker)
1. Installer le SDK .NET 10.
2. SQL Server local (Developer ou Express, authentification Windows) : `./scripts/publish-localdb.ps1` crée ou met à jour la base
   `MathQuizDev` sur `localhost` à partir du DACPAC (à relancer après chaque modification du schéma).
3. `./scripts/test.ps1` puis `./scripts/run.ps1` → http://localhost:5080 (contenus importés au démarrage). Sans SQL Server :
   `dotnet run --project src/MathQuiz.WebApi --launch-profile "http - SQLite (fichier local)"` (base `mathquiz-dev.db`).

## Pile Docker Compose (VPS ou poste avec Docker)
1. Copier `.env.example` en `deployment/.env` et le compléter (mot de passe SA fort ; `MSSQL_ACCEPT_EULA=Y` seulement après lecture de la licence SQL Server).
2. Développement : `deployment/scripts/compose-up.ps1` (SQL Server sur 127.0.0.1:1433, API sur 127.0.0.1:8080, contenus non publiés visibles).
3. Production : placer les certificats dans `deployment/nginx/certs/` puis `compose-up.sh --prod`.

Ordre de démarrage : `sqlserver` (sain) → `db-deploy` (publication du DACPAC) → `api` (sain) → `nginx`.

> **Non vérifié dans le lot 1** : la pile Docker n'a pas pu être exécutée (Docker absent de l'environnement de développement).
> Points à vérifier au premier lancement : présence de `sqlcmd` dans l'image `mssql/server:2025-latest`, publication du DACPAC,
> santé de l'API, configuration TLS.

## Serveur de test privé
Pour faire essayer le jeu à quelques familles : [Serveur-de-test.md](Serveur-de-test.md).

## Sécurité du déploiement
- SQL Server attaché uniquement au réseau Docker interne `backend` (aucun port publié en production).
- Créer un compte SQL applicatif à privilèges réduits (`db_datareader`, `db_datawriter`) et le renseigner dans
  `MATHQUIZ_DB_USER`/`MATHQUIZ_DB_PASSWORD` ; `sa` ne doit servir qu'au déploiement du schéma.
- Secrets uniquement dans `deployment/.env` (droits 600), jamais dans Git.
- Sauvegardes chiffrées externalisées et tests de restauration : prévus au lot « Mise en production ».

## Paiements
Passage des paiements simulés aux paiements réels (Stripe sur le site, App Store et Google Play dans l'application) :
comptes, adaptateurs, secrets, adresses de notification, recette et mise en ligne → [Paiements.md](Paiements.md).

## CI/CD
**GitHub** : `.github/workflows/ci.yml` à chaque push et pull request sur `main` (et à la demande) : compilation Release
(avertissements = erreurs), tous les tests, audit des dépendances (échec si vulnérabilité haute ou critique), DACPAC en artefact.
Aucun secret, aucun déploiement.

**Déploiement** : `.github/workflows/deploy.yml`, lancé à la main, en simulation vers des serveurs fictifs → [Pipeline.md](Pipeline.md).

**Azure DevOps** (historique) : `deployment/azure-pipelines.yml` : restore, build (avertissements = erreurs), tests + couverture, audit des vulnérabilités NuGet,
DACPAC en artefact, images Docker. Les déploiements DEV/INT/REC/PRD avec approbations sont à ajouter.
