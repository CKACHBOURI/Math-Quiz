# Pipeline de déploiement

Fichier : `.github/workflows/deploy.yml`. Décision : [ADR-0029](../ADR/0029-pipeline-de-deploiement.md).

> **Les serveurs sont fictifs** (`.example` est un domaine réservé qui n'existe pas). Le pipeline tourne en simulation par
> défaut : il teste et construit tout, puis affiche les commandes de déploiement sans rien envoyer.

## Ce qui est déployé

| Projet | Étape | Résultat |
|---|---|---|
| `MathQuiz.Database` (DACPAC) | `images` puis `serveur` | Image `db-deploy`, schéma mis à jour sans perte de données |
| `MathQuiz.WebApi` et les bibliothèques, page du jeu | `images` puis `serveur` | Image `api` |
| `content/` (exercices) | `serveur` | Copié sur le serveur |
| `mobile/` | `android` | APK et AAB en artefact ; dépôt sur Google Play à la main |

## Serveurs fictifs

| Environnement | Site | Serveur SSH | Secrets du serveur |
|---|---|---|---|
| test | `test.mathquiz.example` | `srv-test.mathquiz.example` | `deployment/.env.test` |
| recette | `recette.mathquiz.example` | `srv-recette.mathquiz.example` | `deployment/.env` |
| production | `www.mathquiz.example` | `srv-production.mathquiz.example` | `deployment/.env` |

## Lancer
GitHub > **Actions** > **Déploiement** > **Run workflow**. Le bouton n'apparaît que lorsque le fichier est sur `main`.

## Passer à de vrais serveurs
1. **Serveur** : Linux avec Docker et rsync, un utilisateur `deploy` autorisé à utiliser Docker et propriétaire de `/opt/mathquiz`.
   Y préparer le fichier de secrets : `test-server.sh init` pour le test ([Serveur-de-test.md](Serveur-de-test.md)), ou
   `.env.example` pour la recette et la production, avec les certificats dans `deployment/nginx/certs/`.
2. **Adresses** : remplacer les adresses `.example` dans l'étape `preparer` de `deploy.yml`.
3. **Secrets GitHub**, par environnement (Settings > Environments) :

   | Secret | Contenu |
   |---|---|
   | `SSH_PRIVATE_KEY` | Clé privée réservée au déploiement |
   | `SSH_KNOWN_HOSTS` | Empreinte du serveur, vérifiée avant de l'enregistrer |
   | `ANDROID_KEYSTORE_BASE64`, `ANDROID_KEYSTORE_PASSWORD`, `ANDROID_KEY_ALIAS`, `ANDROID_KEY_PASSWORD` | Clé de signature ([Android.md](Android.md)) |

4. **Approbation** : ajouter un approbateur à l'environnement `production` (selon l'offre GitHub pour un dépôt privé).
5. Lancer avec **Simulation** décochée. La production demande aussi d'écrire `PRODUCTION` et d'être sur `main`.

## En cas d'échec
- Tests en échec : rien n'est construit ni envoyé.
- Mise à jour en échec : l'API revient à l'image précédente. Le schéma de la base n'est pas ramené en arrière.
- Une sauvegarde de la base est faite avant chaque mise à jour, une par jour de la semaine, dans le volume `sqldata` :
  `avant-deploiement-<1 à 7>.bak`. Elle n'est ni chiffrée ni copiée ailleurs : ce n'est pas une sauvegarde de production suffisante.

## Limites
- Jamais exécuté sur GitHub ni avec Docker : premier lancement à faire en simulation, puis sur le serveur de test.
- Chaque lancement consomme des minutes GitHub Actions ; les images occupent le stockage de paquets GitHub.
- Les certificats de Nginx (recette, production) sont à renouveler hors du pipeline.
