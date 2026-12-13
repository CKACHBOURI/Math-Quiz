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
    /// <summary>
    /// Mode évaluation (ADR-0017) : une seule réponse par question, juste ou fausse, pour mesurer le vrai niveau.
    /// Aucune correction pendant la partie : elle est donnée question par question dans le bilan final.
    /// </summary>
    public const int AttemptsPerQuestion = 1;

    public const string LockedByPreviousStage = "previous-stage";
    public const string LockedByPremium = "premium";
    public const string LockedByPreviousWorld = "previous-world";

    public async Task<IReadOnlyList<WorldDto>> GetWorldsAsync(Guid parentAccountId, Guid childId, CancellationToken cancellationToken)
    {
        var child = await family.GetOwnedChildAsync(parentAccountId, childId, cancellationToken);
        var access = await entitlements.ResolveAsync(parentAccountId, cancellationToken);
        var map = await LoadMapAsync(child.SchoolLevelCode, cancellationToken);
        var stageProgress = await db.StageProgress.AsNoTracking()
            .Where(p => p.ChildProfileId == childId)
            .ToDictionaryAsync(p => p.StageCode, StringComparer.Ordinal, cancellationToken);

        return BuildWorlds(map, stageProgress, access).Select(w => new WorldDto(
            w.Map.World.Code, w.Map.World.Title, w.Map.World.Description, w.Map.World.SchoolLevelCode, w.Map.World.Theme, w.Map.World.Order,
            string.Equals(w.Map.World.SchoolLevelCode, child.SchoolLevelCode, StringComparison.Ordinal),
            w.Stages.Sum(s => s.BestStars),
            w.Stages.Count * StageScoring.MaxStars,
            w.Stages,
            w.Locked)).ToList();
    }

    public async Task<StageRunDto> StartRunAsync(Guid parentAccountId, Guid childId, string stageCode, CancellationToken cancellationToken)
    {
        var child = await family.GetOwnedChildAsync(parentAccountId, childId, cancellationToken);
        var access = await entitlements.ResolveAsync(parentAccountId, cancellationToken);
        var (_, stage) = await FindStageAsync(stageCode, child.SchoolLevelCode, cancellationToken);
        var stageProgress = await db.StageProgress.AsNoTracking()
            .Where(p => p.ChildProfileId == child.Id)
            .ToDictionaryAsync(p => p.StageCode, StringComparer.Ordinal, cancellationToken);
        var map = await LoadMapAsync(child.SchoolLevelCode, cancellationToken);
        var state = BuildWorlds(map, stageProgress, access).SelectMany(w => w.Stages).Single(s => s.Code == stage.Code);
        if (state.LockReason == LockedByPremium) throw new PremiumRequiredException($"Le stage '{stage.Code}' est réservé aux abonnés.");
        if (state.LockReason == LockedByPreviousWorld)
            throw new ConflictException("stage-locked", "Termine d'abord l'aventure précédente pour ouvrir celle-ci.");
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
                    // La seed reste côté serveur : la partie se joue par numéro de question. Envoyée au client, elle
                    // permettrait de recalculer la réponse ou de la faire corriger ailleurs avant de répondre.
                    var generated = (await exercises.GenerateAsync(new GenerateExercisesRequest(round.Exercise, seed, 1), access, cancellationToken))[0];
                    playable.Add(generated with { Seed = null });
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

        var (world, _) = await FindStageAsync(run.StageCode, child.SchoolLevelCode, cancellationToken);
        var questions = JsonSerializer.Deserialize<List<RunQuestion>>(run.QuestionsJson, ContentJson.Options) ?? [];
        if (request.QuestionIndex < 0 || request.QuestionIndex >= questions.Count)
        {
            throw RequestValidationException.For("questionIndex", $"Doit être compris entre 0 et {questions.Count - 1}.");
        }

        var question = questions[request.QuestionIndex];
        if (question.Finished) throw new ConflictException("question-finished", "Cette question est déjà terminée.");

        var attempt = question.Attempts + 1;
        var (result, evaluated) = await progress.SubmitStageAnswerAsync(
            parentAccountId, child.Id, new ValidateAnswerRequest(question.Exercise, request.Answer, question.Seed, request.HintUsed), attempt, cancellationToken);

        // La correction est gardée dans la partie (côté serveur) et ne sera révélée que dans le bilan final.
        question.Attempts = attempt;
        question.IsCorrect = result.Answer.IsCorrect;
        question.Feedback = result.Answer.Feedback;
        question.CorrectAnswer = evaluated.CorrectAnswer;
        question.Explanation = evaluated.Explanation;
        if (result.Answer.IsCorrect) question.SolvedOnAttempt = attempt;
        question.Finished = result.Answer.IsCorrect || attempt >= AttemptsPerQuestion;

        run.QuestionsJson = Serialize(questions);
        run.AddExperience(result.Answer.ExperienceEarned);

        StageCompletionDto? completion = null;
        if (questions.TrueForAll(q => q.Finished))
        {
            completion = await CompleteAsync(parentAccountId, child, run, questions, world, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        if (completion is not null) completion = completion with { TotalExperience = child.TotalExperience };
        return new StageAnswerResultDto(
            result with { TotalExperience = child.TotalExperience }, request.QuestionIndex, attempt, question.Finished, completion);
    }

    private async Task<StageCompletionDto> CompleteAsync(
        Guid parentAccountId, Domain.Accounts.ChildProfile child, StageRun run, List<RunQuestion> questions, WorldMap world, CancellationToken cancellationToken)
    {
        var now = Now();
        var correct = questions.Count(q => q.IsCorrect == true);
        var score = StageScoring.ScorePercent(correct, questions.Count);
        var stars = StageScoring.Stars(correct, questions.Count);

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
        var next = world.Stages.Where(s => s.Order > world.Stages.Single(x => x.Code == run.StageCode).Order).OrderBy(s => s.Order).FirstOrDefault();
        var access = await entitlements.ResolveAsync(parentAccountId, cancellationToken);
        var nextUnlocked = next is not null && stageProgress.IsPassed && (next.AccessTier == AccessTier.Free || access.HasPremium);

        var review = questions.Select((q, i) => new StageReviewItemDto(i, q.IsCorrect == true, q.Feedback ?? string.Empty, q.CorrectAnswer ?? string.Empty, q.Explanation)).ToList();
        return new StageCompletionDto(
            stars, score, stageProgress.BestStars, newStars, bonus, run.ExperienceEarned, child.TotalExperience, next?.Code, nextUnlocked,
            review, correct, StageScoring.MaxStars);
    }

    /// <summary>
    /// Mondes et stages jouables. Un stage n'apparaît que si tous ses exercices sont visibles
    /// (en production : publiés après validation humaine). Un monde sans stage visible n'apparaît pas.
    /// </summary>
    private async Task<List<WorldMap>> LoadMapAsync(string schoolLevel, CancellationToken cancellationToken)
    {
        var statuses = contentOptions.Value.VisibleStatuses.ToArray();
        var visible = (await db.Exercises.AsNoTracking().Where(e => statuses.Contains(e.Status) && e.Skill!.Chapter!.SchoolLevel!.Code == schoolLevel).Select(e => e.Code).ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.Ordinal);
        var worlds = await db.Worlds.AsNoTracking().Where(w => w.SchoolLevelCode == schoolLevel).OrderBy(w => w.Order).ToListAsync(cancellationToken);
        var stages = await db.Stages.AsNoTracking().Where(s => db.Worlds.Any(w => w.Id == s.WorldId && w.SchoolLevelCode == schoolLevel)).OrderBy(s => s.Order).ToListAsync(cancellationToken);

        return worlds
            .Select(w => new WorldMap(w, stages
                .Where(s => s.WorldId == w.Id)
                .Where(s => (JsonSerializer.Deserialize<List<RoundItem>>(s.RoundsJson, ContentJson.Options) ?? []).TrueForAll(r => visible.Contains(r.Exercise)))
                .ToList()))
            .Where(w => w.Stages.Count > 0)
            .ToList();
    }

    private async Task<(WorldMap World, GameStage Stage)> FindStageAsync(string stageCode, string schoolLevel, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(stageCode) || stageCode.Length > 64) throw new NotFoundException("Stage introuvable.");
        foreach (var world in await LoadMapAsync(schoolLevel, cancellationToken))
        {
            var stage = world.Stages.FirstOrDefault(s => s.Code == stageCode);
            if (stage is not null) return (world, stage);
        }

        throw new NotFoundException($"Stage '{stageCode}' introuvable.");
    }

    /// <summary>
    /// Aventures d'une classe, dans l'ordre : chacune s'ouvre quand la dernière étape de la précédente a au moins une étoile.
    /// </summary>
    private static List<(WorldMap Map, List<StageDto> Stages, bool Locked)> BuildWorlds(
        List<WorldMap> map, Dictionary<string, ChildStageProgress> progress, AccessContext access)
    {
        var result = new List<(WorldMap, List<StageDto>, bool)>(map.Count);
        var previousWorldDone = true;
        foreach (var world in map.OrderBy(w => w.World.Order))
        {
            var locked = !previousWorldDone;
            result.Add((world, BuildStages(world.Stages, progress, access, locked), locked));
            var last = world.Stages.OrderBy(s => s.Order).Last();
            previousWorldDone = progress.TryGetValue(last.Code, out var p) && p.IsPassed;
        }

        return result;
    }

    /// <summary>
    /// Le premier stage d'un monde est ouvert ; chaque suivant s'ouvre quand le précédent a au moins une étoile.
    /// Un stage Premium est verrouillé « premium » sans abonnement ; tous les stages d'une aventure encore fermée
    /// sont verrouillés « previous-world ».
    /// </summary>
    private static List<StageDto> BuildStages(
        List<GameStage> stages, Dictionary<string, ChildStageProgress> progress, AccessContext access, bool worldLocked)
    {
        var result = new List<StageDto>(stages.Count);
        var previousPassed = true;
        foreach (var stage in stages.OrderBy(s => s.Order))
        {
            progress.TryGetValue(stage.Code, out var p);
            // Le verrou Premium prime : le parent voit ce que l'abonnement ouvre, quel que soit l'avancement.
            // Une étape déjà jouée reste accessible après insertion de nouvelles étapes.
            var lockReason = stage.AccessTier == AccessTier.Premium && !access.HasPremium ? LockedByPremium
                : worldLocked && p is null ? LockedByPreviousWorld
                : !previousPassed && p is null ? LockedByPreviousStage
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

        // Correction de la question (contenu pédagogique, pas la réponse tapée par l'enfant), pour le bilan final.
        public bool? IsCorrect { get; set; }
        public string? Feedback { get; set; }
        public string? CorrectAnswer { get; set; }
        public string? Explanation { get; set; }
    }
}
