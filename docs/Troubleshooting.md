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
