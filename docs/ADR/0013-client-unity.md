# 0013 — Client Unity de développement

Remplacé pour l'application Android par [ADR-0026](0026-application-android-capacitor.md).

Le client Unity 6 utilise UI Toolkit en paysage. Il vit dans `Unity/MathQuiz` pour laisser la solution .NET et le prototype web indépendants de l’éditeur. Unity génère ses propres fichiers de solution.

La carte d’exploration utilise un extrait local de `content/Worlds`. La carte connectée et les parties dépendent de l’API v1. Le client conserve le jeton en mémoire, sans journalisation. Il ne contient ni corrigé, ni règle d’attribution des étoiles. La création de compte et les consentements restent dans le parcours web.

La première version vise le poste de développement avec API locale. Une distribution mobile nécessitera un service HTTPS, une configuration par environnement, une vérification des zones sûres et des essais sur appareils.
