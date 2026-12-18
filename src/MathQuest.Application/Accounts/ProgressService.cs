using MathQuest.Application.Common;
using MathQuest.Application.Exercises;
using MathQuest.Contracts;
using MathQuest.Domain.Progress;
using Microsoft.EntityFrameworkCore;

namespace MathQuest.Application.Accounts;

/// <summary>Enregistrement des réponses d'un enfant et consultation de sa progression.</summary>
public sealed class ProgressService(
    IApplicationDbContext db, FamilyService family, EntitlementService entitlements, ExerciseService exercises, TimeProvider timeProvider)
{
    /// <summary>
    /// Corrige la réponse côté serveur, puis l'enregistre. Une même instance d'exercice (code + seed) ne rapporte
    /// des points qu'une seule fois : rejouer reste possible, mais ne permet pas d'accumuler des points sans fin.
    /// Deux envois simultanés pour le même enfant sont détectés par le jeton de concurrence du profil (HTTP 409).
    /// Le numéro d'essai est compté par le serveur à partir de l'historique de l'enfant pour cette instance
    /// (code + seed) : le client ne peut ni faire révéler la réponse d'avance, ni se déclarer au premier essai.
    /// </summary>
    public async Task<ChildAnswerResultDto> SubmitAnswerAsync(
        Guid parentAccountId, Guid childId, ValidateAnswerRequest request, CancellationToken cancellationToken) =>
        (await RecordAnswerAsync(
            parentAccountId,
            childId,
            request,
            async (instance, ct) => await db.ExerciseAttempts.CountAsync(
                a => a.ChildProfileId == childId && a.ExerciseCode == instance.ExerciseCode && a.Seed == instance.Seed, ct) + 1,
            cancellationToken)).Result;

    /// <summary>
    /// Réponse donnée dans une partie de stage : le numéro d'essai est celui tenu par la partie, côté serveur.
    /// Renvoie aussi la correction complète, conservée par la partie pour le bilan final.
    /// </summary>
    internal Task<(ChildAnswerResultDto Result, EvaluatedAnswer Evaluated)> SubmitStageAnswerAsync(
        Guid parentAccountId, Guid childId, ValidateAnswerRequest request, int attemptNumber, CancellationToken cancellationToken) =>
        // La partie n'a pu être lancée que sur une étape ouverte : ses exercices sont jouables (ADR-0021).
        RecordAnswerAsync(parentAccountId, childId, request, (_, _) => Task.FromResult(attemptNumber), cancellationToken, unlockedByStage: true);

    private async Task<(ChildAnswerResultDto Result, EvaluatedAnswer Evaluated)> RecordAnswerAsync(
        Guid parentAccountId,
        Guid childId,
        ValidateAnswerRequest request,
        Func<ExerciseInstance, CancellationToken, Task<int>> attemptNumberFor,
        CancellationToken cancellationToken,
        bool unlockedByStage = false)
    {
        var child = await family.GetOwnedChildAsync(parentAccountId, childId, cancellationToken);
        var access = await entitlements.ResolveAsync(parentAccountId, cancellationToken);
        if (unlockedByStage) access = access.ForOpenStage();
        var evaluated = await exercises.EvaluateAsync(request, attemptNumberFor, access, child.SchoolLevelCode, cancellationToken);
        var result = evaluated.Result;

        var alreadyRewarded = await db.ExerciseAttempts.AnyAsync(
            a => a.ChildProfileId == childId && a.ExerciseCode == evaluated.ExerciseCode && a.Seed == evaluated.Seed && a.ExperienceAwarded > 0,
            cancellationToken);
        var experience = alreadyRewarded ? 0 : result.ExperienceEarned;
        var now = timeProvider.GetUtcNow().UtcDateTime;

        db.ExerciseAttempts.Add(ExerciseAttempt.Record(
            childId, evaluated.ExerciseCode, evaluated.SkillCode, evaluated.Seed, evaluated.AttemptNumber,
            result.Outcome, result.IsCorrect, request.HintUsed, experience, now));

        var progress = await db.SkillProgress.FirstOrDefaultAsync(
            s => s.ChildProfileId == childId && s.SkillCode == evaluated.SkillCode, cancellationToken);
        if (progress is null)
        {
            progress = SkillProgress.Start(childId, evaluated.SkillCode);
            db.SkillProgress.Add(progress);
        }

        progress.Register(result.IsCorrect, experience, now);
        child.AddExperience(experience);
        await db.SaveChangesAsync(cancellationToken);

        return (new ChildAnswerResultDto(result with { ExperienceEarned = experience }, alreadyRewarded, child.TotalExperience), evaluated);
    }

    public async Task<ChildProgressDto> GetProgressAsync(Guid parentAccountId, Guid childId, CancellationToken cancellationToken)
    {
        var child = await family.GetOwnedChildAsync(parentAccountId, childId, cancellationToken);
        var skills = await db.SkillProgress.AsNoTracking()
            .Where(s => s.ChildProfileId == childId)
            .ToListAsync(cancellationToken);
        var attempts = await db.ExerciseAttempts.CountAsync(a => a.ChildProfileId == childId, cancellationToken);
        return new ChildProgressDto(
            child.Id,
            child.TotalExperience,
            attempts,
            skills.OrderBy(s => s.SkillCode, StringComparer.Ordinal).Select(ToDto).ToList());
    }

    internal static SkillProgressDto ToDto(SkillProgress s) =>
        new(s.SkillCode, s.AttemptCount, s.CorrectCount, s.SuccessRatePercent, s.ExperienceEarned, s.LastPracticedAtUtc);
}
