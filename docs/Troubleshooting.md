# Dépannage

## `MSB3030 : Impossible de copier le fichier obj\...dll` (Windows)
Chemin du dépôt trop long (> 260 caractères) et `LongPathsEnabled` désactivé. Solutions :
- cloner le dépôt dans un chemin court (`C:\src\MathQuest`) ;
- ou définir une sortie de build courte : `$env:MATHQUEST_ARTIFACTS_PATH = 'C:\mq-artifacts'` (pris en charge par `Directory.Build.props`) ;
- pour Git : `git config core.longpaths true`.

## `NU1507` : plusieurs sources de packages
Le dépôt fournit son propre `nuget.config` (nuget.org uniquement) ; ne pas le supprimer.

## L'API refuse de démarrer : « Chaîne de connexion 'ConnectionStrings:MathQuest' absente »
En dehors de `Development`, aucune base n'est configurée par défaut : définir `ConnectionStrings__MathQuest`.

## La liste des exercices est vide
En production seuls les contenus `Published` sont servis ; le jeu de données initial est `PendingValidation`.
En développement, `Content:IncludeUnpublished=true` (appsettings.Development.json).

## Repartir d'une base de développement vierge
Arrêter l'API et supprimer `src/MathQuest.WebApi/mathquest-dev.db`.

## « no such table » au démarrage en développement

La base SQLite de développement (`src/MathQuest.WebApi/mathquest-dev.db`) est créée par `EnsureCreated`, qui n'ajoute pas les
tables d'un schéma modifié (erreur `no such table`). En développement, `Database:RecreateOutdatedSqlite` (activé dans
`appsettings.Development.json`) détecte une base périmée au démarrage, la supprime et la recrée : les comptes de test sont perdus,
le contenu est réimporté. Sans cette option : arrêter l'API, supprimer `mathquest-dev.db*` puis relancer.

## Se connecter en développement

Les e-mails (confirmation d'adresse, code de mot de passe oublié) sont écrits dans `src/MathQuest.WebApi/dev-mail/` :
ouvrir le dernier fichier `.eml` et suivre le lien. Les achats se simulent avec un jeton `sim:{transaction}:{jours}` (ADR-0011).

## Profils de lancement (Visual Studio : liste déroulante à côté de ▶, ou `dotnet run --launch-profile "<nom>"`)

| Profil | Usage |
|---|---|
| `http` / `https` | Développement courant : SQLite, contenus importés, e-mails dans `dev-mail/`, achats simulés |
| `http - sans confirmation d'e-mail` | Comme `http`, mais connexion possible juste après l'inscription (tests rapides) |
| `http - SQL Server LocalDB` | Vrai SQL Server local (base `MathQuestDev`). Exécuter d'abord `./scripts/publish-localdb.ps1`, et à nouveau après chaque modification du schéma |
| `http - OpenAPI` | Ouvre la description OpenAPI de l'API (`/openapi/v1.json`) |

Avec LocalDB, les tables se consultent dans l'Explorateur d'objets SQL Server de Visual Studio ou dans SSMS : serveur `(localdb)\MSSQLLocalDB`.