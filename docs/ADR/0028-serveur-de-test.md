# ADR-0028 — Serveur de test privé

- Statut : accepté
- Date : 2027-01-01

## Contexte
Des familles doivent essayer le jeu avant son ouverture. Les exercices ne sont pas validés : la configuration de production
refuse, à raison, de les montrer (`ProductionGuards`).

## Décision
- Fichier `deployment/docker-compose.test.yml`, ajouté à `docker-compose.yml`, et script `deployment/scripts/test-server.sh`.
- Environnement `Staging` : contenus à valider visibles, publicité fictive, paiements fermés, outils de développement masqués.
  Les contrôles de production restent inchangés.
- **Caddy** remplace Nginx sur ce serveur : certificat HTTPS obtenu et renouvelé sans intervention.
- Mot de passe commun (HTTP Basic) devant les pages, pas devant `/api/` : l'application Android et les comptes parents
  utilisent déjà l'en-tête `Authorization`, qui ne peut porter qu'une seule authentification.
- L'API utilise un compte SQL limité à la lecture et à l'écriture des données ; `sa` sert au schéma et à la création de ce compte.

## Conséquences
- L'API du test est joignable sans le mot de passe commun. Risque accepté pour un test court, sans données sensibles.
- Un `.dockerignore` évite d'envoyer aux images les dossiers de compilation d'un poste de développement.
- Vérifié sans Docker (absent du poste) : les deux compilations des images rejouées dans un dossier neuf, l'API lancée avec ces
  réglages sur une base SQLite temporaire, la syntaxe SQL et YAML. **La pile complète reste à lancer une première fois**
  (images, Caddy, HTTPS, création du compte SQL).
