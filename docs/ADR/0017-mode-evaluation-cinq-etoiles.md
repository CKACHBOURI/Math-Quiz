# ADR-0017 — Parties en mode évaluation, note sur 5 étoiles

- Statut : accepté — 2026-12-13
- Remplace, pour les parties de stage, le barème « 2 essais, ½ point au 2e essai, 3 étoiles » d'[ADR-0012](0012-mondes-et-stages.md).

## Contexte
Avec deux essais et une correction immédiate, une partie mesurait mal le niveau réel de l'élève : l'erreur était aussitôt
corrigée et la bonne réponse donnée avant la question suivante.

## Décision
- **Une seule réponse par question**, juste ou fausse : elle est acceptée telle quelle et la question est terminée.
- **Aucun retour pendant la partie** : ni message (« Bravo »…), ni bonne réponse, ni explication. Les questions s'enchaînent
  sans bouton « Question suivante ».
- **Bilan final détaillé** (`completion.review`) : pour chaque question, résultat, message pédagogique, bonne réponse et
  explication. La correction est conservée dans la partie côté serveur et n'est révélée qu'une fois la partie terminée.
  La réponse tapée par l'enfant n'est pas stockée : le client l'affiche à partir de sa propre saisie.
- **Note de 0 à 5 étoiles**, proportionnelle aux bonnes réponses et arrondie (5 questions : 1 étoile par bonne réponse ;
  6 questions : 3 bonnes réponses → 3 étoiles). `scorePercent` = bonnes réponses / questions.
- Une étoile suffit toujours pour réussir l'étape et ouvrir la suivante. Bonus inchangé : 10 XP par nouvelle étoile (50 au plus).
- Schéma : contraintes `CK_StageProgress_BestStars` et `CK_StageRun_Stars` portées de 0–3 à 0–5 (DACPAC à republier).

## Conséquences
- Les meilleurs résultats déjà enregistrés sur 3 étoiles ne sont pas convertis : remettre à zéro la progression de test.
- `POST /exercises/validate` et `POST /children/{id}/answers` (entraînement libre) gardent la règle « 2e essai » d'ADR-0015.
- Le client Unity n'a pas été adapté : il affiche encore un retour après chaque réponse.
