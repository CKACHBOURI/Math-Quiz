using MathQuest.Domain.Common;

namespace MathQuest.Domain.Progress;

/// <summary>
/// Réponse d'un enfant à un exercice, corrigée par le serveur. Seuls le résultat et les points sont conservés :
/// la réponse saisie n'est pas stockée (minimisation).
/// </summary>
public sealed class ExerciseAttempt : Entity
{
    private ExerciseAttempt()
    {
    }

    public Guid ChildProfileId { get; private set; }

    public string ExerciseCode { get; private set; } = string.Empty;

    public string SkillCode { get; private set; } = string.Empty;

    /// <summary>Seed de l'instance pour un modèle dynamique ; null pour un exercice fixe.</summary>
    public long? Seed { get; private set; }

    public int AttemptNumber { get; private set; }

    public string Outcome { get; private set; } = string.Empty;

    public bool IsCorrect { get; private set; }

    public bool HintUsed { get; private set; }

    public int ExperienceAwarded { get; private set; }

    public DateTime AnsweredAtUtc { get; private set; }

    public static ExerciseAttempt Record(
        Guid childProfileId,
        string exerciseCode,
        string skillCode,
        long? seed,
        int attemptNumber,
        string outcome,
        bool isCorrect,
        bool hintUsed,
        int experienceAwarded,
        DateTime nowUtc)
    {
        if (childProfileId == Guid.Empty) throw new DomainException("Tentative sans profil enfant.");
        if (experienceAwarded < 0) throw new DomainException("Les points d'expérience ne peuvent pas être négatifs.");
        if (attemptNumber < 1) throw new DomainException("Le numéro d'essai commence à 1.");
        return new ExerciseAttempt
        {
            ChildProfileId = childProfileId,
            ExerciseCode = exerciseCode,
            SkillCode = skillCode,
            Seed = seed,
            AttemptNumber = attemptNumber,
            Outcome = outcome,
            IsCorrect = isCorrect,
            HintUsed = hintUsed,
            ExperienceAwarded = experienceAwarded,
            AnsweredAtUtc = nowUtc,
        };
    }
}

/// <summary>Progression agrégée d'un enfant sur une compétence.</summary>
public sealed class SkillProgress : Entity
{
    private SkillProgress()
    {
    }

    public Guid ChildProfileId { get; private set; }

    public string SkillCode { get; private set; } = string.Empty;

    public int AttemptCount { get; private set; }

    public int CorrectCount { get; private set; }

    public int ExperienceEarned { get; private set; }

    public DateTime LastPracticedAtUtc { get; private set; }

    /// <summary>Taux de réussite en pourcentage (0 si aucune tentative).</summary>
    public int SuccessRatePercent => AttemptCount == 0 ? 0 : (int)Math.Round(CorrectCount * 100.0 / AttemptCount, MidpointRounding.AwayFromZero);

    public static SkillProgress Start(Guid childProfileId, string skillCode)
    {
        if (childProfileId == Guid.Empty) throw new DomainException("Progression sans profil enfant.");
        return new SkillProgress { ChildProfileId = childProfileId, SkillCode = skillCode };
    }

    public void Register(bool isCorrect, int experience, DateTime nowUtc)
    {
        if (experience < 0) throw new DomainException("Les points d'expérience ne peuvent pas être négatifs.");
        AttemptCount++;
        if (isCorrect) CorrectCount++;
        ExperienceEarned = checked(ExperienceEarned + experience);
        LastPracticedAtUtc = nowUtc;
    }
}
