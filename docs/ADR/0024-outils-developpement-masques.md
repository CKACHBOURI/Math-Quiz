# ADR-0024 — Outils de développement masqués hors développement

- Statut : accepté — 2026-12-18

## Contexte
La page web du jeu montrait à tous des outils de développement : bouton « Simuler un abonnement Premium (développement) »,
liens vers le banc d'essai des exercices (`index.html`) et vers la description OpenAPI, mention « Prototype web ». La racine
du site servait le banc d'essai au lieu du jeu. En production, ces éléments sont inutiles, trompeurs (le bouton renverrait
une erreur) et exposent un outil interne.

## Décision
- **Réglage `DevTools:Enabled`** : `true` dans `appsettings.Development.json`, `false` par défaut, **refusé au démarrage en
  production** (`ProductionGuards`).
- **Côté serveur** : sans outils de développement, le banc d'essai (`/index.html`, `/app.js`, `/app.css`) répond 404 ; la
  racine du site sert toujours le jeu (`jeu.html`). Masquer seulement dans la page ne suffirait pas.
- **Côté page** : `GET /api/v1/client-config` → `{ devTools }`. Les éléments marqués `dev-only` (achat simulé, liens du
  pied de page, mention « prototype ») ne s'affichent que si `devTools` vaut `true`.

## Conséquences
- Préproduction et production n'affichent plus d'outil de développement, sans réglage particulier.
- Pour retrouver le banc d'essai hors du profil de développement, il faut activer `DevTools:Enabled` (jamais en production).
- Les tests d'intégration tournent sans outils de développement (cas de la production) ; `DevToolsApiFactory` couvre le
  cas inverse.
