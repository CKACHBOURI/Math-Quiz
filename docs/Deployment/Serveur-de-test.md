# Serveur de test privé

Met le jeu en ligne pour quelques familles, avant toute ouverture au public. Décision : [ADR-0028](../ADR/0028-serveur-de-test.md).

## Ce qu'il faut
- Un VPS Linux **x86-64** (SQL Server ne tourne pas sur ARM), 8 Go de mémoire, 40 Go de disque, hébergé dans l'Union européenne.
- Un nom de domaine, par exemple `test.exemple.fr`, dont l'enregistrement DNS **A** pointe vers l'adresse IP du serveur.
- Ports 80 et 443 ouverts ; le port 22 (SSH) réservé à l'administrateur. Aucun autre port.
- Git, et Docker avec le module Compose : [installation officielle](https://docs.docker.com/engine/install/).

## Installer
Sur le serveur :

```bash
git clone --branch <branche> <adresse du dépôt> mathquiz
cd mathquiz
bash deployment/scripts/test-server.sh init     # licence SQL Server, domaine, mot de passe commun des testeurs
bash deployment/scripts/test-server.sh start    # construit les images et démarre
bash deployment/scripts/test-server.sh status
```

`db-deploy` et `db-user` doivent être « exited (0) », les autres services « running ». Le certificat HTTPS est demandé
automatiquement à Let's Encrypt au premier démarrage : le domaine doit déjà pointer vers le serveur.

## Vérifier
1. `https://<domaine>` demande l'identifiant et le mot de passe communs, puis affiche le jeu.
2. Une partie en invité : jouer une étape, voir la correction, puis la publicité fictive après deux étapes réussies.
3. Android : `./scripts/package-android.ps1 -ServerUrl https://<domaine>` sur le poste de développement, puis installer l'APK.

## Mettre à jour, arrêter
- Mise à jour : `git pull`, puis `bash deployment/scripts/test-server.sh start`. Les comptes et progressions sont conservés.
- Journaux : `bash deployment/scripts/test-server.sh logs api`.
- Arrêt : `bash deployment/scripts/test-server.sh stop` (les données restent dans les volumes Docker).

## Comptes parents
Le mode invité fonctionne tout de suite. La création de compte échoue tant que les lignes `MATHQUIZ_SMTP_*` et
`MATHQUIZ_EMAIL_FROM` de `deployment/.env.test` ne sont pas remplies (relancer `start` ensuite).
Avant d'ouvrir les comptes à des familles : politique de confidentialité et conditions d'utilisation rédigées et accessibles.

## Limites à connaître
- Le mot de passe commun protège **les pages, pas l'API** (`/api/…`) : une personne qui connaît l'adresse peut l'interroger.
  L'API garde sa limitation de débit, et les données d'un compte restent réservées à ce compte.
- Les exercices sont **à valider** : prévenir les familles, ne pas diffuser l'adresse.
- Pas de sauvegarde automatique : ne rien y mettre d'irremplaçable.
- `deployment/.env.test` contient des secrets (droits 600) : ne jamais le copier dans Git ni l'envoyer par message.

## Dépannage
| Constat | Cause probable |
|---|---|
| Pas de certificat HTTPS | DNS pas encore à jour, ou port 80 fermé. Voir `logs caddy`. |
| `sqlserver` redémarre en boucle | Mémoire insuffisante, ou serveur ARM. Voir `logs sqlserver`. |
| `db-user` en erreur sur `sqlcmd` | Emplacement de l'outil changé dans l'image SQL Server. Voir `logs db-user`. |
| `api` reste « starting » | Premier import des exercices en cours (5 minutes au plus). Voir `logs api`. |
