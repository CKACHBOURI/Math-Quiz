using System.Security.Cryptography;
using System.Text.Json;
using MathQuest.Application.Accounts;
using MathQuest.Application.Common;
using MathQuest.Application.Content;
using MathQuest.Application.Exercises;
using MathQuest.Contracts;
using MathQuest.Domain.Education;
using MathQuest.Domain.Gaming;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MathQuest.Application.Gaming;

/// <summary>
/// Carte des mondes et parties de stages d'un enfant. Tout est décidé côté serveur : tirage des questions,
/// numéro d'essai, calcul des étoiles et déverrouillage. Pas de vies, pas de chronomètre, pas de pénalité.
/// </summary>
public sealed class StageService(
    IApplicationDbContext db,
    FamilyService family,
    EntitlementService entitlements,
    ExerciseService exercises,
    ProgressService progress,
    TimeProvider timeProvider,
    IOptions<ContentOptions> contentOptions)
{
    /// <summary>Essais par question : au deuxième, la bonne réponse et l'explication sont données.</summary>
    public const int AttemptsPerQuestion = ExerciseService.RevealAnswerFromAttempt;

    public const string LockedByPreviousStage = "previous-stage";
    public const string LockedByPremium = "premium";

    public async Task<IReadOnlyList<WorldDto>> GetWorldsAsync(Guid parentAccountId, Guid childId, CancellationToken cancellationToken)
    {
        var child = await family.GetOwnedChildAsync(parentAccountId, childId, cancellationToken);
        var access = await entitlements.ResolveAsync(parentAccountId, cancellationToken);
        var map = await LoadMapAsync(cancellationToken);
        var stageProgress = await db.StageProgress.AsNoTracking()
            .Where(p => p.ChildProfileId == childId)
            .ToDictionaryAsync(p => p.StageCode, StringComparer.Ordinal, cancellationToken);

        return map.Select(w =>
        {
            var stages = BuildStages(w.Stages, stageProgress, access);
            return new WorldDto(
                w.World.Code, w.World.Title, w.World.Description, w.World.SchoolLevelCode, w.World.Theme, w.World.Order,
                string.Equals(w.World.SchoolLevelCode, child.SchoolLevelCode, StringComparison.Ordinal),
                stages.Sum(s => s.BestStars),
                stages.Count * 3,
                stages);
        }).ToList();
    }

    public async Task<StageRunDto> StartRunAsync(Guid parentAccountId, Guid childId, string stageCode, CancellationToken cancellationToken)
    {
        var child = await family.GetOwnedChildAsync(parentAccountId, childId, cancellationToken);
        var access = await entitlements.ResolveAsync(parentAccountId, cancellationToken);
        var (world, stage) = await FindStageAsync(stageCode, cancellationToken);
        var stageProgress = await db.StageProgress.AsNoTracking()
            .Where(p => p.ChildProfileId == child.Id)
            .ToDictionaryAsync(p => p.StageCode, StringComparer.Ordinal, cancellationToken);
        var state = BuildStages(world.Stages, stageProgress, access).Single(s => s.Code == stage.Code);
        if (state.LockReason == LockedByPremium) throw new PremiumRequiredException($"Le stage '{stage.Code}' est réservé aux abonnés.");
        if (state.Locked) throw new ConflictException("stage-locked", "Termine d'abord le stage précédent pour ouvrir celui-ci.");

        var rounds = JsonSerializer.Deserialize<List<RoundItem>>(stage.RoundsJson, ContentJson.Options) ?? [];
        var kinds = await db.Exercises.AsNoTracking()
            .Where(e => rounds.Select(r => r.Exercise).Contains(e.Code))
            .ToDictionaryAsync(e => e.Code, e => e.Kind, StringComparer.Ordinal, cancellationToken);

        var questions = new List<RunQuestion>();
        var playable = new List<PlayableExerciseDto>();
        foreach (var round in rounds)
        {
            for (var i = 0; i < round.Count; i++)
            {
                if (kinds[round.Exercise] == ExerciseKind.Template)
                {
                    var seed = (long)RandomNumberGenerator.GetInt32(int.MaxValue);
                    playable.Add((await exercises.GenerateAsync(new GenerateExercisesRequest(round.Exercise, seed, 1), access, cancellationToken))[0]);
                    questions.Add(new RunQuestion { Exercise = round.Exercise, Seed = seed });
                }
                else
                {
                    playable.Add(await exercises.GetFixedAsync(round.Exercise, access, cancellationToken));
                    questions.Add(new RunQuestion { Exercise = round.Exercise });
                }
            }
        }

        var run = StageRun.Start(child.Id, stage.Code, Serialize(questions), questions.Count, Now());
        db.StageRuns.Add(run);
        await db.SaveChangesAsync(cancellationToken);
        return new StageRunDto(run.Id, stage.Code, stage.Title, questions.Count, playable);
    }

    public async Task<StageAnswerResultDto> AnswerAsync(
        Guid parentAccountId, Guid childId, Guid runId, StageAnswerRequest request, CancellationToken cancellationToken)
    {
        var child = await family.GetOwnedChildAsync(parentAccountId, childId, cancellationToken);
        var run = await db.StageRuns.FirstOrDefaultAsync(r => r.Id == runId && r.ChildProfileId == child.Id, cancellationToken)
            ?? throw new NotFoundException("Partie introuvable.");
        if (run.IsCompleted) throw new ConflictException("run-completed", "Cette partie est terminée : lance une nouvelle partie.");

        var questions = JsonSerializer.Deserialize<List<RunQuestion>>(run.QuestionsJson, ContentJson.Options) ?? [];
        if (request.QuestionIndex < 0 || request.QuestionIndex >= questions.Count)
        {
            throw RequestValidationException.For("questionIndex", $"Doit être compris entre 0 et {questions.Count - 1}.");
        }

        var question = questions[request.QuestionIndex];
        if (question.Finished) throw new ConflictException("question-finished", "Cette question est déjà terminée.");

        var attempt = question.Attempts + 1;
        var result = await progress.SubmitAnswerAsync(
            parentAccountId, child.Id, new ValidateAnswerRequest(question.Exercise, request.Answer, question.Seed, attempt, request.HintUsed), cancellationToken);

        question.Attempts = attempt;
        if (result.Answer.IsCorrect)
        {
            question.SolvedOnAttempt = attempt;
            question.Finished = true;
        }
        else if (attempt >= AttemptsPerQuestion)
        {
            question.Finished = true;
        }

        run.QuestionsJson = Serialize(questions);
        run.AddExperience(result.Answer.ExperienceEarned);

        StageCompletionDto? completion = null;
        if (questions.TrueForAll(q => q.Finished))
        {
            completion = await CompleteAsync(parentAccountId, child, run, questions, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        if (completion is not null) completion = completion with { TotalExperience = child.TotalExperience };
        return new StageAnswerResultDto(
            result with { TotalExperience = child.TotalExperience }, request.QuestionIndex, attempt, question.Finished, completion);
    }

    private async Task<StageCompletionDto> CompleteAsync(
        Guid parentAccountId, Domain.Accounts.ChildProfile child, StageRun run, List<RunQuestion> questions, CancellationToken cancellationToken)
    {
        var now = Now();
        var firstTry = questions.Count(q => q.SolvedOnAttempt == 1);
        var secondTry = questions.Count(q => q.SolvedOnAttempt == 2);
        var score = StageScoring.ScorePercent(firstTry, secondTry, questions.Count);
        var stars = StageScoring.Stars(score);

        var stageProgress = await db.StageProgress.FirstOrDefaultAsync(p => p.ChildProfileId == child.Id && p.StageCode == run.StageCode, cancellationToken);
        if (stageProgress is null)
        {
            stageProgress = ChildStageProgress.Start(child.Id, run.StageCode);
            db.StageProgress.Add(stageProgress);
        }

        var newStars = stageProgress.RegisterCompletion(stars, score, now);
        var bonus = newStars * StageScoring.ExperiencePerNewStar;
        child.AddExperience(bonus);
        run.AddExperience(bonus);
        run.Complete(stars, score, now);

        // Stage suivant du même monde, et s'il devient jouable.
        var (world, _) = await FindStageAsync(run.StageCode, cancellationToken);
        var next = world.Stages.Where(s => s.Order > world.Stages.Single(x => x.Code == run.StageCode).Order).OrderBy(s => s.Order).FirstOrDefault();
        var access = await entitlements.ResolveAsync(parentAccountId, cancellationToken);
        var nextUnlocked = next is not null && stageProgress.IsPassed && (next.AccessTier == AccessTier.Free || access.HasPremium);

        return new StageCompletionDto(stars, score, stageProgress.BestStars, newStars, bonus, run.ExperienceEarned, child.TotalExperience, next?.Code, nextUnlocked);
    }

    /// <summary>
    /// Mondes et stages jouables. Un stage n'apparaît que si tous ses exercices sont visibles
    /// (en production : publiés après validation humaine). Un monde sans stage visible n'apparaît pas.
    /// </summary>
    private async Task<List<WorldMap>> LoadMapAsync(CancellationToken cancellationToken)
    {
        var statuses = contentOptions.Value.VisibleStatuses.ToArray();
        var visible = (await db.Exercises.AsNoTracking().Where(e => statuses.Contains(e.Status)).Select(e => e.Code).ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.Ordinal);
        var worlds = await db.Worlds.AsNoTracking().OrderBy(w => w.Order).ToListAsync(cancellationToken);
        var stages = await db.Stages.AsNoTracking().OrderBy(s => s.Order).ToListAsync(cancellationToken);

        return worlds
            .Select(w => new WorldMap(w, stages
                .Where(s => s.WorldId == w.Id)
                .Where(s => (JsonSerializer.Deserialize<List<RoundItem>>(s.RoundsJson, ContentJson.Options) ?? []).TrueForAll(r => visible.Contains(r.Exercise)))
                .ToList()))
            .Where(w => w.Stages.Count > 0)
            .ToList();
    }

    private async Task<(WorldMap World, GameStage Stage)> FindStageAsync(string stageCode, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(stageCode) || stageCode.Length > 64) throw new NotFoundException("Stage introuvable.");
        foreach (var world in await LoadMapAsync(cancellationToken))
        {
            var stage = world.Stages.FirstOrDefault(s => s.Code == stageCode);
            if (stage is not null) return (world, stage);
        }

        throw new NotFoundException($"Stage '{stageCode}' introuvable.");
    }

    /// <summary>
    /// Le premier stage d'un monde est ouvert ; chaque suivant s'ouvre quand le précédent a au moins une étoile.
    /// Un stage Premium est verrouillé « premium » sans abonnement.
    /// </summary>
    private static List<StageDto> BuildStages(List<GameStage> stages, Dictionary<string, ChildStageProgress> progress, AccessContext access)
    {
        var result = new List<StageDto>(stages.Count);
        var previousPassed = true;
        foreach (var stage in stages.OrderBy(s => s.Order))
        {
            progress.TryGetValue(stage.Code, out var p);
            // Le verrou Premium prime : le parent voit ce que l'abonnement ouvre, quel que soit l'avancement.
            var lockReason = stage.AccessTier == AccessTier.Premium && !access.HasPremium ? LockedByPremium
                : !previousPassed ? LockedByPreviousStage
                : null;
            result.Add(new StageDto(
                stage.Code, stage.Order, stage.Title, stage.Description, stage.IsChallenge, stage.QuestionCount,
                stage.AccessTier.ToString(), lockReason is not null, lockReason, p?.BestStars ?? 0, p?.CompletedCount ?? 0));
            previousPassed = p?.IsPassed ?? false;
        }

        return result;
    }

    private static string Serialize(List<RunQuestion> questions) => JsonSerializer.Serialize(questions, ContentJson.Options);

    private DateTime Now() => timeProvider.GetUtcNow().UtcDateTime;

    private sealed record WorldMap(GameWorld World, List<GameStage> Stages);

    /// <summary>État d'une question dans une partie (stocké en JSON dans la partie).</summary>
    private sealed class RunQuestion
    {
        public required string Exercise { get; init; }
        public long? Seed { get; init; }
        public int Attempts { get; set; }
        public int? SolvedOnAttempt { get; set; }
        public bool Finished { get; set; }
    }
}
