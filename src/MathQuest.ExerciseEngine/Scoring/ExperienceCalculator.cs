using System;

namespace MathQuest.ExerciseEngine.Scoring
{
    /// <summary>
    /// Calcul des points d'expérience. Principe non punitif : une erreur ne fait jamais perdre de points,
    /// une réussite après plusieurs essais ou avec indice rapporte moins mais toujours au moins 1 XP.
    /// </summary>
    public static class ExperienceCalculator
    {
        public static int Calculate(int baseExperience, bool isCorrect, int attemptNumber, bool hintUsed)
        {
            if (baseExperience < 0) throw new ArgumentOutOfRangeException(nameof(baseExperience));
            if (attemptNumber < 1) throw new ArgumentOutOfRangeException(nameof(attemptNumber));
            if (!isCorrect || baseExperience == 0) return 0;

            // Pourcentages entiers pour rester exact et identique sur toutes les plateformes.
            var percent = attemptNumber == 1 ? 100 : attemptNumber == 2 ? 60 : 30;
            if (hintUsed) percent = percent * 75 / 100;
            return Math.Max(1, baseExperience * percent / 100);
        }
    }
}
