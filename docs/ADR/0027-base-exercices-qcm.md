# ADR-0027 — Base d'exercices refaite sur les programmes officiels, entièrement en QCM

- Statut : accepté — 2027-01-01 (demande du porteur de projet)
- Complète l'[ADR-0016](0016-aventures-successives.md) : les aventures ne mélangent plus trois notions par classe, mais douze.

## Contexte
La base de démonstration ne couvrait que trois notions par classe et demandait souvent de taper la réponse, ce qui est
pénible sur un téléphone et source d'erreurs de frappe. Le porteur de projet demande une base couvrant le programme
officiel français, sans aucun champ libre.

## Décision
- **QCM partout** : modèles `presentation: "MultipleChoice"`, exercices fixes `type: "MultipleChoice"`, toujours quatre choix
  et une seule bonne réponse. Un test interdit tout retour à la saisie libre. Le moteur sait encore corriger une réponse
  saisie, mais aucun contenu ne s'en sert.
- **Douze notions par classe** (108 en tout), chacune avec 1 à 3 modèles de calcul et 2 à 5 questions de cours :
  208 modèles, 239 questions fixes, plus les 72 problèmes sur les monuments, convertis en QCM.
- **Mauvaises réponses choisies** : chaque modèle déclare des erreurs d'élève (retenue oubliée, périmètre au lieu d'aire…)
  avec un message d'aide. Le moteur ne complète au hasard que si deux erreurs tombent sur la même valeur ; pour une
  fraction, le complément garde le même dénominateur.
- **Aventures** : 1 à 4, trois nouvelles notions chacune ; 5, révision des douze ; 6, monuments et révision. Les codes des
  étapes ne changent pas : les étoiles et l'XP déjà gagnés sont conservés.
- **Tirage** : deux questions au même énoncé mais aux choix différents (« Quel est le plus grand de ces nombres ? ») sont
  deux questions différentes dans une étape.
- **Affichage** : `jeu.js` espace les grands nombres (29 037 000) et écrit le vrai signe moins ; la réponse envoyée est inchangée.

## Programmes de référence (année scolaire 2026-2027)

| Classes | Texte |
|---|---|
| CP, CE1, CE2 | Cycle 2, arrêté du 22 octobre 2024, BOEN n° 41 du 31 octobre 2024 |
| CM1, CM2, 6e | Cycle 3, arrêté du 10 avril 2025, BOEN n° 16 du 17 avril 2025 |
| 5e | Cycle 4, arrêté du 18 février 2026, BOEN n° 10 du 5 mars 2026 |
| 4e, 3e | Cycle 4, BOEN n° 31 du 30 juillet 2020 (le nouveau texte s'applique en 4e en 2027, en 3e en 2028) |

Pages consultées fin décembre 2026 (notions et limites de nombres seulement, aucun exercice repris) :
[programme de 5e](https://ent2d.ac-bordeaux.fr/disciplines/mathematiques/publication-du-nouveau-programme-cycle-4/) et
[cycle 3](https://ent2d.ac-bordeaux.fr/disciplines/mathematiques/le-programme-de-cycle-3-a-partir-de-2025/) (académie de Bordeaux),
[cycle 2](https://teetsh.com/referentiels/france/cycle2/mathematiques/) et [cycle 3](https://teetsh.com/referentiels/france/cycle3/mathematiques/) (Teetsh),
[cycles 2](https://preparemescours.fr/programmes/cycle-2/mathematiques), [3](https://preparemescours.fr/programmes/cycle-3/mathematiques) et [4](https://preparemescours.fr/programmes/cycle-4/mathematiques) (Prépare mes cours),
[résumé du cycle 3](https://maitresselunicole.fr/wp-content/uploads/2025/03/resume-programmes-de-mathematiques-cycle-3-2025.pdf),
[4e](https://www.maths-et-tiques.fr/index.php/cours-maths/niveau-quatrieme) et [3e](https://www.maths-et-tiques.fr/index.php/cours-maths/niveau-troisieme) (maths et tiques),
[4e](https://www.lesclefsdelecole.com/College/4eme/Mathematiques) et [3e](https://www.lesclefsdelecole.com/College/3eme/Mathematiques) (Les clefs de l'école).

## Limites
- Les énoncés ont été rédigés par une IA.
- Les sites du ministère refusent la lecture automatique. Seul le programme de 5e a été lu en entier dans son texte officiel ;
  le cycle 2 et une partie du cycle 3 viennent de reprises, la 4e et la 3e de listes de notions. **Un enseignant doit relire** :
  tous les exercices restent `PendingValidation` et `referenceVerified` reste `false`.
- Pas d'image dans les questions : la géométrie, l'heure et les graphiques sont décrits par des mots. La construction de
  figures, la lecture de graphiques et la programmation sont donc peu ou pas travaillées.
- Un QCM se devine une fois sur quatre : une étape réussie prouve moins qu'une réponse écrite.
