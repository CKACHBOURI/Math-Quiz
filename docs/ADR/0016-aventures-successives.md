# ADR-0016 — Plusieurs aventures par classe

- Statut : accepté — 2026-12-13
- Complète : [ADR-0012](0012-mondes-et-stages.md), [ADR-0014](0014-classe-du-profil.md)

## Décision
- Une classe peut avoir plusieurs aventures (mondes). Elles se suivent dans l'ordre du champ `order` du monde.
- Une aventure s'ouvre quand la **dernière étape de l'aventure précédente** a au moins une étoile. Avant, toutes ses
  étapes sont verrouillées `previous-world` (une étape déjà jouée reste accessible, comme pour `previous-stage`) et le
  monde est renvoyé avec `locked: true`. Le verrou Premium reste prioritaire.
- Le serveur refuse le lancement d'une étape d'une aventure fermée (HTTP 409 `stage-locked`).
- Deuxième aventure de chaque classe : `content/Worlds/10-CP-aventure-2.json` à `18-3E-aventure-2.json` (codes `W-<classe>-2`,
  étapes `<classe>-A2-S1` à `S8`, ordre = ordre du premier monde + 10). Elle réutilise les exercices existants de la classe :
  2 étapes gratuites, 6 Premium, un défi final.

## Conséquences
- Titres, descriptions et découpage de la 2e aventure : proposition à faire valider par l'équipe pédagogique.
- Le client Unity n'affiche que la première aventure de la classe (`Array.Find`) ; le jeu web les affiche toutes.
- Décors du jeu web, par rang d'aventure dans la classe : l'île (`img/island.jpg`), puis l'archipel dans l'océan
  (`img/ocean.svg`, dessiné en SVG avec les îlots sur les positions des repères). Les titres de la 2e aventure suivent ce décor.
