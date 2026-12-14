using MathQuest.Application.Accounts;
using MathQuest.Application.Common;
using MathQuest.Application.Exercises;
using MathQuest.Contracts;
using MathQuest.Domain.Gaming;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MathQuest.Application.Gaming;

/// <summary>
/// Mode invité anonyme (ADR-0018) : jouer les stages gratuits d'une classe sans compte. Mêmes règles que pour un profil
/// enfant (questions tirées et corrigées par le serveur, une réponse par question, étoiles, verrous), mais la
/// progression n'est gardée qu'en mémoire, le temps de la session.
/// </summary>
public sealed class GuestPlayService(
    IApplicationDbContext db,
    GuestSessionStore store,
    StageService stages,
    ExerciseService exercises,
    TimeProvider timeProvider,
    IOptions<GuestSessionOptions> options)
{
    /// <summary>Plafond des points repris d'une sauvegarde (bien au-delà de ce qu'une classe peut rapporter).</summary>
    public const int MaxRestoredExperience = 1_000_000;

    /// <summary>Nombre maximal d'étapes reprises d'une sauvegarde.</summary>
    public const int MaxRestoredStages = 512;

    /// <summary>
    /// Ouvre une session invité. Avec <paramref name="saved"/> (sauvegarde déjà vérifiée par le serveur), la progression
    /// est reprise si elle concerne la même classe et n'est pas trop ancienne ; sinon la session part de zéro.
    /// </summary>
    public async Task<GuestSessionDto> CreateSessionAsync(GuestSessionRequest request, GuestProgressSnapshot? saved, CancellationToken cancellationToken)
    {
        if (!store.Enabled) throw new ServiceUnavailableException("Le mode invité est momentanément fermé.");
        var level = (request.SchoolLevel ?? string.Empty).Trim();
        if (level.Length is 0 or > 16 || !await db.SchoolLevels.AnyAsync(l => l.Code == level, cancellationToken))
        {
            throw RequestValidationException.For("schoolLevel", "Classe inconnue.");
        }

        var session = store.Create(level)
            ?? throw new ServiceUnavailableException("Beaucoup de parties invité sont en cours : réessaie dans quelques minutes.");
        var restored = saved is not null && await RestoreAsync(session, saved, cancellationToken);
        return ToDto(session, restored);
    }

    public GuestSessionDto Describe(GuestSession session) => ToDto(session);

    /// <summary>Progression de la session, à chiffrer par l'API avant de la confier au navigateur.</summary>
    public async Task<GuestProgressSnapshot> ExportAsync(GuestSession session, CancellationToken cancellationToken)
    {
        await session.Gate.WaitAsync(cancellationToken);
        try
        {
            var stagesSaved = session.Stages.Values
                .OrderBy(s => s.StageCode, StringComparer.Ordinal)
                .Select(s => new GuestStageSnapshot(s.StageCode, s.BestStars, s.BestScorePercent, s.CompletedCount))
                .ToList();
            return new GuestProgressSnapshot(
                GuestProgressSnapshot.CurrentVersion, session.SchoolLevelCode, session.TotalExperience, timeProvider.GetUtcNow().UtcDateTime, stagesSaved);
        }
        finally
        {
            session.Gate.Release();
        }
    }

    /// <summary>
    /// Reprend une sauvegarde dans une session neuve : seulement pour la même classe, pas trop ancienne, et seulement
    /// les étapes qui existent encore dans la carte de cette classe. Les verrous (étape précédente, Premium) restent
    /// calculés par le serveur à partir de cette progression.
    /// </summary>
    private async Task<bool> RestoreAsync(GuestSession session, GuestProgressSnapshot saved, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        if (saved.Version != GuestProgressSnapshot.CurrentVersion
            || !string.Equals(saved.SchoolLevel, session.SchoolLevelCode, StringComparison.Ordinal)
            || saved.SavedAtUtc > now.AddMinutes(5)
            || now - saved.SavedAtUtc > options.Value.SaveLifetime
            || saved.Stages is null)
        {
            return false;
        }

        var known = (await stages.LoadMapAsync(session.SchoolLevelCode, cancellationToken))
            .SelectMany(w => w.Stages).Select(s => s.Code).ToHashSet(StringComparer.Ordinal);
        foreach (var stage in saved.Stages.Take(MaxRestoredStages))
        {
            if (stage is null || !known.Contains(stage.Code) || session.Stages.ContainsKey(stage.Code)) continue;
            if (stage.BestStars is < 0 or > StageScoring.MaxStars || stage.BestScorePercent is < 0 or > 100 || stage.CompletedCount < 0) continue;
            session.Stages.Add(stage.Code, ChildStageProgress.Restore(
                session.Id, stage.Code, stage.BestStars, stage.BestScorePercent, stage.CompletedCount, saved.SavedAtUtc));
        }

        session.AddExperience(Math.Clamp(saved.TotalExperience, 0, MaxRestoredExperience));
        return true;
    }

    public async Task<IReadOnlyList<WorldDto>> GetWorldsAsync(GuestSession session, CancellationToken cancellationToken)
    {
        await session.Gate.WaitAsync(cancellationToken);
        try
        {
            return await stages.GetWorldsForAsync(session.SchoolLevelCode, session.Stages, AccessContext.Anonymous, cancellationToken);
        }
        finally
        {
            session.Gate.Release();
        }
    }

    public async Task<StageRunDto> StartRunAsync(GuestSession session, string stageCode, CancellationToken cancellationToken)
    {
        await session.Gate.WaitAsync(cancellationToken);
        try
        {
            var prepared = await stages.PrepareRunAsync(session.SchoolLevelCode, session.Stages, AccessContext.Anonymous, stageCode, cancellationToken);

            // Nombre de parties gardées borné : les terminées puis les plus anciennes sont abandonnées.
            session.Runs.RemoveAll(r => r.IsCompleted);
            while (session.Runs.Count >= store.MaxOpenRuns) session.Runs.RemoveAt(0);

            var run = new GuestRun(prepared.Stage.Code, prepared.Questions);
            session.Runs.Add(run);
            return new StageRunDto(run.Id, prepared.Stage.Code, prepared.Stage.Title, prepared.Questions.Count, prepared.Playable);
        }
        finally
        {
            session.Gate.Release();
        }
    }

    /// <summary>
    /// Réponse à une question de la partie. Le numéro d'essai est tenu par la partie (côté serveur) ; une instance
    /// d'exercice (code + seed) ne rapporte des points qu'une fois par session.
    /// </summary>
    public async Task<StageAnswerResultDto> AnswerAsync(GuestSession session, Guid runId, StageAnswerRequest request, CancellationToken cancellationToken)
    {
        await session.Gate.WaitAsync(cancellationToken);
        try
        {
            var run = session.Runs.Find(r => r.Id == runId) ?? throw new NotFoundException("Partie introuvable.");
            if (run.IsCompleted) throw new ConflictException("run-completed", "Cette partie est terminée : lance une nouvelle partie.");

            var (world, _) = StageService.FindStage(await stages.LoadMapAsync(session.SchoolLevelCode, cancellationToken), run.StageCode);
            var question = StageService.OpenQuestion(run.Questions, request.QuestionIndex);
            var attempt = question.Attempts + 1;
            var evaluated = await exercises.EvaluateAsync(
                new ValidateAnswerRequest(question.Exercise, request.Answer, question.Seed, request.HintUsed),
                (_, _) => Task.FromResult(attempt),
                AccessContext.Anonymous,
                session.SchoolLevelCode,
                cancellationToken);
            question.Record(attempt, evaluated);

            var instance = $"{evaluated.ExerciseCode}:{evaluated.Seed}";
            var alreadyRewarded = session.RewardedInstances.Contains(instance);
            var experience = alreadyRewarded ? 0 : evaluated.Result.ExperienceEarned;
            if (experience > 0) session.RewardedInstances.Add(instance);
            session.AddExperience(experience);
            run.ExperienceEarned += experience;

            StageCompletionDto? completion = null;
            if (run.Questions.TrueForAll(q => q.Finished))
            {
                if (!session.Stages.TryGetValue(run.StageCode, out var stageProgress))
                {
                    stageProgress = ChildStageProgress.Start(session.Id, run.StageCode);
                    session.Stages.Add(run.StageCode, stageProgress);
                }

                var outcome = StageService.Complete(
                    run.Questions, stageProgress, world, run.StageCode, AccessContext.Anonymous, timeProvider.GetUtcNow().UtcDateTime);
                session.AddExperience(outcome.BonusExperience);
                run.ExperienceEarned += outcome.BonusExperience;
                run.IsCompleted = true;
                completion = outcome.ToDto(stageProgress.BestStars, run.ExperienceEarned, session.TotalExperience);
            }

            return new StageAnswerResultDto(
                new ChildAnswerResultDto(evaluated.Result with { ExperienceEarned = experience }, alreadyRewarded, session.TotalExperience),
                request.QuestionIndex,
                attempt,
                question.Finished,
                completion);
        }
        finally
        {
            session.Gate.Release();
        }
    }

    private GuestSessionDto ToDto(GuestSession session, bool restored = false) =>
        new(session.Token, session.SchoolLevelCode, session.TotalExperience, (int)options.Value.IdleTimeout.TotalMinutes, restored);
}
