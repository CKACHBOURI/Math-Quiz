# Bilan du lot 3 — Mondes, stages et progression des élèves

Date : 2026-12-12. Décision : [ADR-0012](../ADR/0012-mondes-et-stages.md).

## Terminé
- **9 mondes** (un par niveau, CP → 3E) de **4 stages** chacun, dont un « défi du gardien » final : 36 stages, décrits
  en JSON dans `content/Worlds/` et importés avec contrôles (exercices existants, nombre de questions).
- **Parties tenues par le serveur** : tirage des questions, 2 essais par question, score, étoiles (★ à ★★★),
  bonus de 10 XP par nouvelle étoile, aucune pénalité, rejouable à volonté.
- **Progression enregistrée** par enfant et par stage : meilleures étoiles, meilleur score, nombre de parties,
  date de première réussite ; incluse dans l'export RGPD, supprimée avec le profil.
- **Déverrouillage** : stage suivant ouvert à partir d'1 étoile ; stages Premium verrouillés sans abonnement
  (stages 1 et 2 de chaque monde gratuits).
- **API** : `GET /children/{id}/worlds`, `POST /children/{id}/stages/{code}/runs`, `POST /children/{id}/stage-runs/{runId}/answers`.
- **Prototype web jouable** : http://localhost:5080/jeu.html (connexion parent, création du profil enfant, carte des mondes,
  partie, bilan avec étoiles, simulation d'abonnement en développement).
- **Base** : schéma `Gaming` (World, Stage) et tables `Progress.StageProgress`, `Progress.StageRun` dans le DACPAC.

## Vérifications
- 327 tests exécutés, tous réussis (moteur 150, unitaires 113, intégration 57, architecture 7), dont 5 tests d'intégration
  de stages (carte, partie parfaite, 2e essai et échec, verrous, isolement entre familles) et les tests du barème.
- Partie jouée de bout en bout dans le navigateur (SQLite) : 1 erreur puis 2e essai, partie parfaite → 3 étoiles,
  +30 XP de bonus, stage 2 ouvert, stages Premium verrouillés. Un défaut trouvé à cette occasion (champ de réponse resté
  désactivé à la question suivante) a été corrigé.

## Non fait / limites
- Pas d'essai sur SQL Server LocalDB : republier le DACPAC (`./scripts/publish-localdb.ps1`) avant d'utiliser ce profil.
- Pas de purge des parties abandonnées (durée de rétention à décider).
- Le jeu final reste l'application Unity (carte, personnage, combats) ; la page web est un prototype de test.
- Titres et découpage des stages : proposition à faire valider par l'équipe pédagogique.
