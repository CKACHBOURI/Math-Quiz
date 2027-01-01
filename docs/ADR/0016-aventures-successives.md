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
- Six aventures par classe, dans l'ordre : l'île (`img/island.jpg`), l'archipel dans l'océan (`img/ocean.svg`), la montagne
  jusqu'au sommet (`img/mountain.svg`, codes `W-<classe>-3`, étapes `<classe>-A3-S1` à `S8`) et le désert jusqu'au puits
  (`img/desert.svg`, `W-<classe>-4`, `<classe>-A4-S1` à `S8`). Les décors SVG sont dessinés avec leurs étapes sur les positions
  des repères du jeu web ; chaque décor a son thème de popups. Ordre des mondes : classe + 10, + 20, + 30, + 40, + 50.
- Cinquième aventure (2026-12-18) : le glacier jusqu'à la grotte de glace (`img/glacier.jpg`, `content/Worlds/37-CP-aventure-5.json`
  à `45-3E-aventure-5.json`, codes `W-<classe>-5`, étapes `<classe>-A5-S1` à `S8`). C'est un parcours de révision : elle réutilise
  les exercices existants et mélange les trois notions de la classe dès la 2e étape. Étape 1 gratuite, 7 Premium, un défi final.
  Titres, descriptions et découpage : proposition à faire valider par l'équipe pédagogique. Pas de dessin SVG de secours : un
  dégradé de bleus s'affiche si l'image manque.
- Sixième aventure (2026-12-18) : le tour du monde des monuments (`img/monuments.jpg`, `content/Worlds/46-CP-aventure-6.json` à
  `54-3E-aventure-6.json`, codes `W-<classe>-6`, étapes `<classe>-A6-S1` à `S8`) : Rome, Paris, Londres, Le Caire, Agra, Pékin,
  New York, Istanbul. Chaque étape mélange des calculs de révision et des problèmes sur son monument : 72 modèles
  `<classe>-MON-<ville>` (`content/Templates/10-CP-monuments.json` à `18-3E-monuments.json`), un par monument et par classe, rattachés
  aux compétences existantes. Étape 1 gratuite, 7 Premium, un défi final.
  - Ces énoncés ont été rédigés par une IA : ils restent `PendingValidation` jusqu'à leur relecture par l'équipe pédagogique.
  - Faits réels cités : 4 cadrans à Big Ben, 7 rayons et 25 fenêtres à la couronne de la statue de la Liberté (National Park
    Service), 40 fenêtres à la base de la coupole de Sainte-Sophie. Les prix, distances, températures et autres nombres sont inventés.
- Depuis l'[ADR-0027](0027-base-exercices-qcm.md) (2027-01-01), chaque classe a douze notions : trois par aventure de 1 à 4, puis révision.
- Une partie ne pose plus deux fois la même question : le serveur refait le tirage (10 essais au maximum) si l'énoncé est déjà sorti.
