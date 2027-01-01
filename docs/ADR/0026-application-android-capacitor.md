# ADR-0026 — Application Android avec Capacitor

- Statut : accepté — 2026-12-31 (décision du porteur de projet)
- Remplace le client Unity prévu par [ADR-0013](0013-client-unity.md) pour l'application Android : Unity n'est plus utilisé.

## Contexte
Le jeu existe sous forme de page web (`jeu.html`, `jeu.js`, `jeu.css`), déjà adaptée au téléphone. Il faut une application
Android à publier sur Google Play, sans maintenir un deuxième jeu.

## Décision
- **Capacitor 8** (Node 22) dans `mobile/` : la page du jeu est embarquée dans l'application et appelle l'API.
- **Une seule source** : `src/MathQuiz.WebApi/wwwroot`. `mobile/scripts/prepare.mjs` en fait une copie (`mobile/www`, hors
  Git) et y inscrit l'adresse du serveur (`MATHQUIZ_SERVER_URL`) et une politique de sécurité (CSP) limitée à ce serveur.
- **HTTPS obligatoire** hors développement. En développement seulement, HTTP est permis vers `localhost`, relié à
  l'ordinateur par `adb reverse`.
- **CORS** : l'application a pour origine `https://localhost`, à ajouter à `Cors:AllowedOrigins` du serveur.
- **Aucun achat dans l'application** pour l'instant : les formules et l'offre parent y sont masquées, car un abonnement vendu
  dans l'application doit passer par Google Play, pas encore branché.
- Bouton Retour géré par la page (`goBack`) ; sauvegarde automatique Android désactivée (`allowBackup=false`) ; seule
  permission : Internet.
- Gradle 9.1, nécessaire au Java 25 fourni par Android Studio.

## Conséquences
- Une modification du jeu n'arrive dans l'application qu'avec une nouvelle version.
- L'application ne marche pas sans Internet : le serveur tire et corrige les questions (ADR-0007).
- L'identifiant `fr.mathquiz.app` devient définitif à la première publication ; il est à confirmer avant.
- **À faire** : connexion parent gardée de façon sécurisée (elle disparaît quand Android ferme l'application), achats Google
  Play, régie certifiée Familles éventuelle (ADR-0025), signature et publication.
