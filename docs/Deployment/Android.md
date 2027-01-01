# Application Android

Décision et limites : [ADR-0026](../ADR/0026-application-android-capacitor.md).

## Prérequis
Node.js 22 ou plus, et Android Studio (SDK, émulateur, Java fourni).

## Lancer sur l'émulateur ou un téléphone
1. Démarrer l'API : Visual Studio, ou `./scripts/run.ps1`.
2. Démarrer l'émulateur (Android Studio, Device Manager), ou brancher un téléphone avec le débogage USB.
3. `./scripts/run-android.ps1` (option `-ApiPort 5081` si l'API utilise un autre port).

À relancer après chaque modification du jeu, et après un redémarrage de l'émulateur (la liaison `adb reverse` est perdue).

## Construire un package
`scripts/package-android.ps1` range les fichiers dans `mobile/packages/` (hors Git).

| Commande | Résultat | Usage |
|---|---|---|
| `./scripts/package-android.ps1` | APK `local` | Émulateur ou téléphone branché à cet ordinateur (`adb reverse tcp:5080 tcp:5080`) |
| `… -ServerUrl https://<domaine>` | APK `test` | À envoyer aux testeurs, installation hors Google Play |
| `… -ServerUrl https://<domaine> -Release -VersionCode 2 -VersionName 1.1` | APK et AAB signés | Google Play (AAB) |

- L'adresse du serveur est inscrite dans le package : en changer demande un nouveau package.
- Le serveur doit autoriser l'application : `https://localhost` dans `Cors:AllowedOrigins`.
- `VersionCode` doit augmenter à chaque mise à jour.
- Les APK `local` et `test` portent la signature de développement de cet ordinateur : passer ensuite à la version signée oblige
  à désinstaller l'application, donc à perdre la partie invité du téléphone.

### Clé de signature
À créer une seule fois, par le porteur de projet (l'outil demande le mot de passe) :

```powershell
& "$env:ProgramFiles\Android\Android Studio\jbr\bin\keytool.exe" -genkeypair -keystore D:\Cles\mathquiz.jks -alias mathquiz -keyalg RSA -keysize 4096 -validity 10000
```

Puis créer `mobile/android/keystore.properties` (ignoré par Git) :

```properties
storeFile=D:/Cles/mathquiz.jks
storePassword=...
keyAlias=mathquiz
keyPassword=...
```

La clé et ses mots de passe ne vont **jamais dans Git**. Une clé perdue peut empêcher de mettre l'application à jour :
la garder en deux endroits sûrs.

## Dépannage
- « SDK Android introuvable » : indiquer le dossier du SDK dans `mobile/android/local.properties` (`sdk.dir=D:/Android/Sdk`).
- « Connexion impossible. Vérifie Internet. » : l'API est arrêtée, ou la liaison est perdue. Relancer `./scripts/run-android.ps1`.
- L'API répond mais l'application affiche ce message : vérifier `https://localhost` dans `Cors:AllowedOrigins`.
