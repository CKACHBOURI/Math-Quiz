# ADR-0029 — Pipeline de déploiement GitHub Actions

- Statut : proposé — 2027-01-01. Aucun serveur réel, aucun déploiement effectué.

## Contexte
L'intégration continue (`ci.yml`) teste le code mais ne déploie rien. Il faut un déploiement répétable de la base, de l'API
avec la page du jeu, des exercices et de l'application Android, avant même d'avoir des serveurs.

## Décision
- **GitHub Actions**, là où se trouve le dépôt. `deployment/azure-pipelines.yml` reste inchangé.
- **Lancement manuel uniquement** ; `ci.yml` est rejoué avant toute construction.
- **Simulation par défaut** et adresses `.example` ; un vrai déploiement vers une adresse fictive est refusé.
- **Images construites par GitHub**, étiquetées par le commit et téléchargées par le serveur (`docker-compose.images.yml`).
  SQL Server n'est jamais exposé : le schéma est publié par `db-deploy`, à l'intérieur du réseau Docker du serveur.
- **Secrets de l'application uniquement sur le serveur** ; GitHub ne détient que la clé SSH et la clé de signature Android.
- **Production** : branche `main`, confirmation écrite et approbateur de l'environnement GitHub.

## Conséquences
- Le retour arrière ne concerne que l'API : les changements de schéma doivent rester compatibles avec la version précédente.
- L'envoi à Google Play reste manuel.
