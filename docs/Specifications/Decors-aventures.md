# Décors peints des aventures

Le jeu web affiche un décor par aventure : l'île, l'océan, la montagne, le désert, le glacier et les
monuments du monde. Il utilise **en priorité** une image
peinte réaliste si elle existe, sinon l'illustration SVG fournie en attendant (`img/island.svg`, `img/ocean.svg`,
`img/mountain.svg`, `img/desert.svg` ; le glacier et les monuments n'ont qu'un dégradé de secours). Il suffit de déposer les fichiers ci-dessous ; le code ne change que si les étapes
doivent être recalées sur le chemin de l'image (voir plus bas).

L'ancienne image `img/island.jpg` n'est plus utilisée : elle contient une zone floue, là où un personnage a été effacé.

| Aventure | Fichier à déposer dans `src/MathQuiz.WebApi/wwwroot/img/` | Objectif de l'étape 8 |
|---|---|---|
| 1 — Île | `island-peinte.jpg` | un château au bout du chemin |
| 2 — Océan | `ocean.jpg` | un phare sur le dernier îlot |
| 3 — Montagne | `mountain.jpg` | un drapeau au sommet enneigé |
| 4 — Désert | `desert.jpg` | un puits rempli d'eau dans une oasis |
| 5 — Glacier | `glacier.jpg` | une grotte de glace d'où sort une lumière bleue |
| 6 — Monuments | `monuments.jpg` | une porte de lumière à côté de Sainte-Sophie |

## Contraintes techniques
- **1672 × 941 pixels** (format paysage ≈ 16:9), JPEG qualité ~85, **moins de 500 Ko** si possible.
- **Aucun personnage, animal mis en avant ni texte** : le compagnon de l'enfant est ajouté par le jeu.
  Exception : `monuments.jpg` porte le nom des villes. Relire ces textes si l'image est régénérée : deux fautes du générateur
  (« Colisée », « Statue de la Liberté ») ont été corrigées à la main dans le fichier du jeu, et les repères sont à côté des panneaux.
- **Un chemin continu** (sentier, traces, route maritime) passe par les 8 étapes, aux positions suivantes
  (en % de la largeur, puis de la hauteur, depuis le coin supérieur gauche) :

| Étape | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 |
|---|---|---|---|---|---|---|---|---|
| Horizontal | 23 % | 34 % | 45 % | 55 % | 65 % | 54 % | 72 % | 82 % |
| Vertical | 73 % | 68 % | 64 % | 59 % | 52 % | 40 % | 37 % | 27 % |

  Le chemin monte de gauche à droite, fait un lacet vers la gauche à l'étape 6, puis repart vers l'objectif en haut à droite.
  Aux positions des étapes, un petit replat dégagé (sans arbre ni rocher dessus) laisse voir les repères ronds du jeu.
- Une image générée ne place pas les éléments au pixel près : vérifier dans le jeu que chaque repère tombe sur le chemin.
  Sinon, donner à ce décor ses propres positions dans `decorPins` (`jeu.js`), par exemple
  `ocean: { x: [8 valeurs], y: [8 valeurs] }`, en %. Les repères, le compagnon, son saut et les feux d'artifice les suivent.
  Ces positions valent aussi pour le dessin SVG de secours : ne les régler qu'une fois l'image déposée.

## Consignes pour un générateur d'images
Style commun à ajouter à chaque consigne :

> Painted fantasy landscape for a children's educational video game, same art style as a bright storybook digital
> painting: soft volumetric light, rich saturated colours, detailed foliage, cinematic depth, high detail.
> Wide 16:9 landscape, 1672×941. No characters, no animals in the foreground, no text, no logo, no watermark.
> A clear winding path with eight small flat clearings goes from the
> lower-left area up to the upper-right, with one switchback towards the left near the middle.

**Île** (`island-peinte.jpg`)
> A large floating island above a sea of clouds. A sandy path starts at the lower-left edge of the island, passes
> through a small village with red-roofed cottages and an old stone well, then climbs past round green trees,
> wildflowers and a river that ends in a waterfall falling into the clouds, up to a white castle with blue-green
> roofs and a small red flag in the upper-right. A few tiny floating islets far away, bright blue sky, soft morning sun.

**Océan** (`ocean.jpg`)
> A tropical archipelago in a turquoise sea seen from a sandy beach in the lower-left corner. A chain of eight small
> sandy islets with palm trees forms a route across the water from the lower-left to the upper-right, linked by
> wooden stepping stones and little rope bridges. On the farthest islet, upper-right, a white and red lighthouse.
> Calm waves, coral reefs visible under clear water, a distant sailboat, fluffy clouds, golden afternoon light.

**Montagne** (`mountain.jpg`)
> An alpine mountain seen from a flowery meadow in the lower-left corner. A dirt trail climbs in switchbacks through
> green pastures, pine forests, a small wooden rope bridge and a stone refuge, up to a snowy summit in the upper-right
> with a small red flag planted on top. Distant blue peaks, a few clouds below the summit, clear morning light.

**Désert** (`desert.jpg`)
> A golden sand desert seen from a dune with a palm tree in the lower-left corner. Footprints in the sand wind across
> the dunes past cacti, red rock formations and a distant camel caravan silhouette, towards a lush oasis in the
> upper-right with palm trees, a small pool and an old stone well filled with sparkling water, with a wooden roof
> and a bucket. Warm sunset sky, soft haze, long shadows.

## Droits
Utiliser uniquement des images générées ou créées pour le projet, ou dont la licence permet l'usage commercial.
Tracer la source et la licence (outil de génération, date, auteur) dans ce document avant publication.

| Image | Source | Licence | Ajoutée le |
|---|---|---|---|
| `island-peinte.jpg` | générée par une IA (confirmé par le porteur de projet le 2026-12-18 ; nom de l'outil à préciser) | selon les conditions de l'outil, usage commercial à vérifier avant publication | 2026-12-18 |
| `ocean.jpg` | générée par une IA (confirmé par le porteur de projet le 2026-12-18 ; nom de l'outil à préciser) | selon les conditions de l'outil, usage commercial à vérifier avant publication | 2026-12-18 |
| `mountain.jpg` | générée par une IA (confirmé par le porteur de projet le 2026-12-18 ; nom de l'outil à préciser) | selon les conditions de l'outil, usage commercial à vérifier avant publication | 2026-12-18 |
| `desert.jpg` | générée par une IA (confirmé par le porteur de projet le 2026-12-18 ; nom de l'outil à préciser) | selon les conditions de l'outil, usage commercial à vérifier avant publication | 2026-12-18 |
| `glacier.jpg` | générée par une IA (confirmé par le porteur de projet le 2026-12-18 ; nom de l'outil à préciser) | selon les conditions de l'outil, usage commercial à vérifier avant publication | 2026-12-18 |
| `monuments.jpg` (deux textes corrigés) | générée par une IA (confirmé par le porteur de projet le 2026-12-18 ; nom de l'outil à préciser) | selon les conditions de l'outil, usage commercial à vérifier avant publication | 2026-12-18 |
| `school.jpg` (page d'accueil) | générée par une IA (confirmé par le porteur de projet le 2026-12-18 ; nom de l'outil à préciser) | selon les conditions de l'outil, usage commercial à vérifier avant publication | 2026-12-18 |
