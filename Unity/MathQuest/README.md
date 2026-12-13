# MathQuest sur Unity 6

## Première ouverture

1. Dans Unity Hub, ajouter le dossier `Unity/MathQuest` qui contient Assets, Packages et ProjectSettings. La version ciblée est 6000.0.62f1.
2. Après import, choisir **MathQuest → Préparer la scène** dans la barre de menus. La commande crée Adventure.unity, définit la scène de démarrage et autorise HTTP pour le développement local. Utiliser uniquement dans ce projet dédié, car elle remplace la liste des scènes de build.
3. En vue Game, choisir le format 16:9 paysage puis Play. L’interface est construite au lancement. Le bouton Animations coupe le mouvement des lucioles, des repères et des fenêtres. Après connexion, seule la carte de la classe du profil sélectionné est accessible.
4. Pour jouer, démarrer MathQuest.WebApi avec le profil **http** depuis Visual Studio. Créer un compte de test et un profil fictif sur [le prototype web](http://localhost:5080/jeu.html), puis se connecter dans Unity. Les sessions du navigateur et d’Unity sont indépendantes.

## Recette dans l’éditeur

- Vérifier qu’aucune classe ne peut être choisie sans profil.
- Sur le serveur local, vérifier la sélection du profil et de sa classe, les étapes verrouillées et Premium.
- Tester un choix, une saisie au clavier avec Entrée, un indice et deux essais. Vérifier que la correction vient du serveur.
- Terminer une partie, comparer le bilan et la carte actualisée au prototype web. Vérifier aussi l’annulation de la sortie en cours de jeu.
- Couper l’API et vérifier le message de connexion. Après expiration du jeton, se reconnecter.

## Contenu

`Assets/Resources/Atlas.json` est une archive non utilisée en jeu. Elle reprend les titres, descriptions et nombres de questions de `content/Worlds` au 12 décembre 2026. Mettre à jour cet extrait si les mondes évoluent. L’illustration Island.png a été générée avec ImageGen pour MathQuest. Le son est synthétisé au démarrage.

La connexion à localhost est réservée au développement sur le même ordinateur. Ne pas utiliser de données personnelles réelles. Aucun build mobile ou WebGL n’est fourni.
