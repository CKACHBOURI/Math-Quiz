# ADR-0002 — Moteur d'exercices partagé avec Unity

- Statut : accepté — 2026-12-12

## Contexte
Le jeu doit fonctionner hors ligne et le serveur doit pouvoir re-vérifier les réponses. Unity supporte .NET Standard 2.1 et C# 9,
sans System.Text.Json ni packages NuGet du backend.

## Décision
- `MathQuest.ExerciseEngine` cible `netstandard2.1`, `LangVersion 9.0`, **aucune dépendance**.
- Calculs exacts avec un type `Rational` (BigInteger) : aucune réponse calculée en `double`.
- Générateur pseudo-aléatoire **SplitMix64** maison (et non `System.Random`, dont l'algorithme n'est pas garanti identique entre runtimes) :
  un couple (modèle, seed) produit le même exercice partout. Valeur de référence testée.
- Désérialisation JSON hors du moteur (System.Text.Json côté serveur, Newtonsoft côté Unity) : le moteur ne manipule que des POCO.

## Conséquences
- Les variables d'un modèle sont une **liste ordonnée** (et non un objet JSON) : l'ordre des tirages est déterministe.
- Toute modification de l'algorithme de tirage casse la reproductibilité des exercices déjà joués : interdite sans versionnement.
- À valider au lot Unity : compilation IL2CPP/AOT et performances sur appareil modeste.
