# Application Android

Décision et limites : [ADR-0026](../ADR/0026-application-android-capacitor.md).

## Prérequis
Node.js 22 ou plus, et Android Studio (SDK, émulateur, Java fourni).

## Lancer sur l'émulateur ou un téléphone
1. Démarrer l'API : Visual Studio, ou `./scripts/run.ps1`.
2. Démarrer l'émulateur (Android Studio, Device Manager), ou brancher un téléphone avec le débogage USB.
3. `./scripts/run-android.ps1` (option `-ApiPort 5081` si l'API utilise un autre port).

À relancer après chaque modification du jeu, et après un redémarrage de l'émulateur (la liaison `adb reverse` est perdue).

## Préparer une version distribuée
1. Ajouter `https://localhost` (origine de l'application) à `Cors:AllowedOrigins` du serveur.
2. `$env:MATHQUIZ_SERVER_URL = 'https://<domaine-api>'`, puis `npm run sync` dans `mobile/`.
3. Dans Android Studio (dossier `mobile/android`) : *Build > Generate Signed App Bundle*.

La clé de signature et ses mots de passe ne vont **jamais dans Git**. Une clé perdue empêche de mettre l'application à jour :
la garder en deux endroits sûrs.

## Dépannage
- « Pas de connexion au serveur » : l'API est arrêtée, ou la liaison est perdue. Relancer `./scripts/run-android.ps1`.
- L'API répond mais l'application affiche ce message : vérifier `https://localhost` dans `Cors:AllowedOrigins`.
