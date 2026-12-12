# ADR-0001 — Monolithe modulaire et Clean Architecture

- Statut : accepté — 2026-12-12

## Contexte
Porteur de projet unique, budget d'hébergement de 15 à 50 € HT/mois, besoin de livrer vite un produit maintenable.

## Décision
Un seul backend ASP.NET Core (.NET 10) organisé en couches : Domain → Application → Infrastructure → WebApi,
plus Contracts (DTO) et ExerciseEngine (bibliothèque partagée). Pas de microservices, Kubernetes ni bus de messages.
Les futurs modules (Identity, Gaming, Progression, Billing, Administration) seront des dossiers/espaces de noms
et des schémas SQL distincts dans la même base.

## Conséquences
- Déploiement simple (Docker Compose sur un VPS), coûts maîtrisés.
- Les règles de dépendance sont testées (`MathQuest.ArchitectureTests`) pour éviter l'érosion.
- Une extraction ultérieure d'un module reste possible grâce aux frontières explicites.
