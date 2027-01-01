using System.Security.Cryptography;
using System.Text.Json;
using MathQuiz.Application.Accounts;
using MathQuiz.Application.Common;
using MathQuiz.Application.Content;
using MathQuiz.Application.Exercises;
using MathQuiz.Contracts;
using MathQuiz.Domain.Education;
using MathQuiz.Domain.Gaming;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MathQuiz.Application.Gaming;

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
    AdService ads,
    TimeProvider timeProvider,
    IOptions<ContentOptions> contentOptions)
{
    /// <summary>
    /// Mode évaluation (ADR-0017) : une seule réponse par question, juste ou fausse, pour mesurer le vrai niveau.
    /// Aucune correction pendant la partie : elle est donnée question par question dans le bilan final.
    /// </summary>
    public const int AttemptsPerQuestion = 1;

    /// <summary>
    /// Message d'une réponse fausse dans le bilan. Le message générique du moteur (« Regarde l'indice et réessaie ! ») sert
    /// là où l'on peut réessayer (banc d'essai) ; dans le bilan la correction suffit : pas de message générique.
    /// </summary>
    public const string IncorrectReviewFeedback = "";

    public const string LockedByPreviousStage = "previous-stage";
    public const string LockedByPremium = "premium";
    public const string LockedByPreviousWorld = "previous-world";

    public async Task<IReadOnlyList<WorldDto>> GetWorldsAsync(Guid parentAccountId, Guid childId, CancellationToken cancellationToken)
    {
        var child = await family.GetOwnedChildAsync(parentAccountId, childId, cancellationToken);
        var access = await entitlements.ResolveAsync(parentAccountId, cancellationToken);
        var stageProgress = await db.StageProgress.AsNoTracking()
            .Where(p => p.ChildProfileId == childId)
            .ToDictionaryAsync(p => p.StageCode, StringComparer.Ordinal, cancellationToken);
        return await GetWorldsForAsync(child.SchoolLevelCode, stageProgress, access, cancellationToken);
    }

    /// <summary>Carte d'une classe pour une progression donnée (profil enfant ou session invité).</summary>
    internal async Task<IReadOnlyList<WorldDto>> GetWorldsForAsync(
        string schoolLevel, IReadOnlyDictionary<string, ChildStageProgress> stageProgress, AccessContext access, CancellationToken cancellationToken)
    {
        var map = await LoadMapAsync(schoolLevel, cancellationToken);
        return BuildWorlds(map, stageProgress, access).Select(w => new WorldDto(
            w.Map.World.Code, w.Map.World.Title, w.Map.World.Description, w.Map.World.SchoolLevelCode, w.Map.World.Theme, w.Map.World.Order,
            string.Equals(w.Map.World.SchoolLevelCode, schoolLevel, StringComparison.Ordinal),
            w.Stages.Sum(s => s.BestStars),
            w.Stages.Count * StageScoring.MaxStars,
            w.Stages,
            w.Locked,
            w.Stages.Sum(s => s.BestPoints),
            w.Stages.Sum(s => s.QuestionCount))).ToList();
    }

    public async Task<StageRunDto> StartRunAsync(Guid parentAccountId, Guid childId, string stageCode, CancellationToken cancellationToken)
    {
        var child = await family.GetOwnedChildAsync(parentAccountId, childId, cancellationToken);
        var access = await entitlements.ResolveAsync(parentAccountId, cancellationToken);
        var stageProgress = await db.StageProgress.AsNoTracking()
            .Where(p => p.ChildProfileId == child.Id)
            .ToDictionaryAsync(p => p.StageCode, StringComparer.Ordinal, cancellationToken);
        var prepared = await PrepareRunAsync(child.SchoolLevelCode, stageProgress, access, stageCode, cancellationToken);

        var run = StageRun.Start(child.Id, prepared.Stage.Code, Serialize(prepared.Questions), prepared.Questions.Count, Now());
        db.StageRuns.Add(run);
        await db.SaveChangesAsync(cancellationToken);
        return new StageRunDto(run.Id, prepared.Stage.Code, prepared.Stage.Title, prepared.Questions.Count, prepared.Playable);
    }

    /// <summary>Nombre maximal de tirages pour éviter deux fois la même question dans une partie.</summary>
    private const int MaxDrawsPerQuestion = 10;

    /// <summary>
    /// Vérifie que le stage est jouable pour cette progression (verrous Premium, étape et aventure précédentes),
    /// puis tire les questions côté serveur.
    /// </summary>
    internal async Task<PreparedRun> PrepareRunAsync(
        string schoolLevel, IReadOnlyDictionary<string, ChildStageProgress> stageProgress, AccessContext access, string stageCode, CancellationToken cancellationToken)
    {
        var map = await LoadMapAsync(schoolLevel, cancellationToken);
        var (_, stage) = FindStage(map, stageCode);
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
                    // La seed reste côté serveur : la partie se joue par numéro de question. Envoyée au client, elle
                    // permettrait de recalculer la réponse ou de la faire corriger ailleurs avant de répondre.
                    // Un modèle à peu de variantes peut redonner une question déjà tirée : on en tire alors une autre.
                    long seed;
                    PlayableExerciseDto generated;
                    var draw = 0;
                    do
                    {
                        seed = RandomNumberGenerator.GetInt32(int.MaxValue);
                        generated = (await exercises.GenerateAsync(new GenerateExercisesRequest(round.Exercise, seed, 1), access.ForOpenStage(), cancellationToken))[0];
                    }
                    while (++draw < MaxDrawsPerQuestion && playable.Exists(p => IsSameQuestion(p, generated)));

                    playable.Add(generated with { Seed = null });
                    questions.Add(new RunQuestion { Exercise = round.Exercise, Seed = seed });
                }
                else
                {
                    playable.Add(await exercises.GetFixedAsync(round.Exercise, access.ForOpenStage(), cancellationToken));
                    questions.Add(new RunQuestion { Exercise = round.Exercise });
                }
            }
        }

        return new PreparedRun(stage, questions, playable);
    }

    public async Task<StageAnswerResultDto> AnswerAsync(
        Guid parentAccountId, Guid childId, Guid runId, StageAnswerRequest request, CancellationToken cancellationToken)
    {
        var child = await family.GetOwnedChildAsync(parentAccountId, childId, cancellationToken);
        var run = await db.StageRuns.FirstOrDefaultAsync(r => r.Id == runId && r.ChildProfileId == child.Id, cancellationToken)
            ?? throw new NotFoundException("Partie introuvable.");
        if (run.IsCompleted) throw new ConflictException("run-completed", "Cette partie est terminée : lance une nouvelle partie.");

        var (world, _) = FindStage(await LoadMapAsync(child.SchoolLevelCode, cancellationToken), run.StageCode);
        var questions = JsonSerializer.Deserialize<List<RunQuestion>>(run.QuestionsJson, ContentJson.Options) ?? [];
        var question = OpenQuestion(questions, request.QuestionIndex);

        var attempt = question.Attempts + 1;
        var (result, evaluated) = await progress.SubmitStageAnswerAsync(
            parentAccountId, child.Id, new ValidateAnswerRequest(question.Exercise, request.Answer, question.Seed, request.HintUsed), attempt, cancellationToken);
        question.Record(attempt, evaluated);

        run.QuestionsJson = Serialize(questions);
        run.AddExperience(result.Answer.ExperienceEarned);

        StageCompletionDto? completion = null;
        if (questions.TrueForAll(q => q.Finished))
        {
            var stageProgress = await db.StageProgress.FirstOrDefaultAsync(p => p.ChildProfileId == child.Id && p.StageCode == run.StageCode, cancellationToken);
            if (stageProgress is null)
            {
                stageProgress = ChildStageProgress.Start(child.Id, run.StageCode);
                db.StageProgress.Add(stageProgress);
            }

            var access = await entitlements.ResolveAsync(parentAccountId, cancellationToken);
            var outcome = Complete(questions, stageProgress, world, run.StageCode, access, Now());
            child.AddExperience(outcome.BonusExperience);
            run.AddExperience(outcome.BonusExperience);
            run.Complete(outcome.Stars, outcome.ScorePercent, Now());
            // Une étape ratée ne compte pas : la rejouer n'amène pas de publicité (ADR-0025).
            var ad = outcome.Stars == 0 ? null : ads.Next(access, 1 + await db.StageRuns.CountAsync(
                r => r.ChildProfileId == child.Id && r.Id != run.Id && r.CompletedAtUtc != null && r.Stars > 0, cancellationToken));
            completion = outcome.ToDto(stageProgress.BestStars, run.ExperienceEarned, child.TotalExperience) with { Ad = ad };
        }

        await db.SaveChangesAsync(cancellationToken);
        return new StageAnswerResultDto(
            result with { TotalExperience = child.TotalExperience }, request.QuestionIndex, attempt, question.Finished, completion);
    }

    /// <summary>Question de la partie à laquelle on peut encore répondre.</summary>
    internal static RunQuestion OpenQuestion(List<RunQuestion> questions, int questionIndex)
    {
        if (questionIndex < 0 || questionIndex >= questions.Count)
        {
            throw RequestValidationException.For("questionIndex", $"Doit être compris entre 0 et {questions.Count - 1}.");
        }

        var question = questions[questionIndex];
        if (question.Finished) throw new ConflictException("question-finished", "Cette question est déjà terminée.");
        return question;
    }

    /// <summary>
    /// Fin de partie : étoiles et score, meilleur résultat du stage, bonus des nouvelles étoiles, stage suivant et
    /// correction question par question. Mêmes règles pour un profil enfant et une session invité.
    /// </summary>
    internal static RunOutcome Complete(
        List<RunQuestion> questions, ChildStageProgress stageProgress, WorldMap world, string stageCode, AccessContext access, DateTime nowUtc)
    {
        var correct = questions.Count(q => q.IsCorrect == true);
        var score = StageScoring.ScorePercent(correct, questions.Count);
        var stars = StageScoring.Stars(correct, questions.Count);
        var newStars = stageProgress.RegisterCompletion(stars, score, nowUtc);

        // Stage suivant du même monde, et s'il devient jouable.
        var order = world.Stages.Single(x => x.Code == stageCode).Order;
        var next = world.Stages.Where(s => s.Order > order).OrderBy(s => s.Order).FirstOrDefault();
        var nextUnlocked = next is not null && stageProgress.IsPassed && (next.AccessTier == AccessTier.Free || access.HasPremium);

        var review = questions.Select((q, i) => new StageReviewItemDto(i, q.IsCorrect == true, q.Feedback ?? string.Empty, q.CorrectAnswer ?? string.Empty, q.Explanation)).ToList();
        return new RunOutcome(stars, score, correct, newStars, newStars * StageScoring.ExperiencePerNewStar, next?.Code, nextUnlocked, review);
    }

    /// <summary>
    /// Mondes et stages jouables. Un stage n'apparaît que si tous ses exercices sont visibles
    /// (en production : publiés après validation humaine). Un monde sans stage visible n'apparaît pas.
    /// </summary>
    internal async Task<List<WorldMap>> LoadMapAsync(string schoolLevel, CancellationToken cancellationToken)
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

    internal static (WorldMap World, GameStage Stage) FindStage(List<WorldMap> map, string stageCode)
    {
        if (string.IsNullOrWhiteSpace(stageCode) || stageCode.Length > 64) throw new NotFoundException("Stage introuvable.");
        foreach (var world in map)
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
        List<WorldMap> map, IReadOnlyDictionary<string, ChildStageProgress> progress, AccessContext access)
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
        List<GameStage> stages, IReadOnlyDictionary<string, ChildStageProgress> progress, AccessContext access, bool worldLocked)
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
                stage.AccessTier.ToString(), lockReason is not null, lockReason, p?.BestStars ?? 0, p?.CompletedCount ?? 0,
                p is null ? 0 : StageScoring.Points(p.BestScorePercent, stage.QuestionCount)));
            previousPassed = p?.IsPassed ?? false;
        }

        return result;
    }

    /// <summary>« Quel est le plus grand de ces nombres ? » : même énoncé, mais d'autres choix font une autre question.</summary>
    private static bool IsSameQuestion(PlayableExerciseDto a, PlayableExerciseDto b) =>
        a.Question == b.Question && a.Choices.ToHashSet(StringComparer.Ordinal).SetEquals(b.Choices);

    private static string Serialize(List<RunQuestion> questions) => JsonSerializer.Serialize(questions, ContentJson.Options);

    private DateTime Now() => timeProvider.GetUtcNow().UtcDateTime;

    internal sealed record WorldMap(GameWorld World, List<GameStage> Stages);

    /// <summary>Stage jouable et questions tirées : état serveur (avec les seeds) et version envoyée au client (sans).</summary>
    internal sealed record PreparedRun(GameStage Stage, List<RunQuestion> Questions, List<PlayableExerciseDto> Playable);

    /// <summary>Résultat d'une partie terminée, avant prise en compte des points d'expérience du joueur.</summary>
    internal sealed record RunOutcome(
        int Stars, int ScorePercent, int CorrectCount, int NewStars, int BonusExperience, string? NextStageCode, bool NextStageUnlocked,
        IReadOnlyList<StageReviewItemDto> Review)
    {
        public StageCompletionDto ToDto(int bestStars, int runExperience, int totalExperience) => new(
            Stars, ScorePercent, bestStars, NewStars, BonusExperience, runExperience, totalExperience, NextStageCode, NextStageUnlocked,
            Review, CorrectCount, StageScoring.MaxStars);
    }

    /// <summary>État d'une question dans une partie (stocké en JSON dans la partie, ou en mémoire pour un invité).</summary>
    internal sealed class RunQuestion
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

        /// <summary>Garde la correction dans la partie (côté serveur) : elle ne sera révélée que dans le bilan final.</summary>
        internal void Record(int attempt, EvaluatedAnswer evaluated)
        {
            var isCorrect = evaluated.Result.IsCorrect;
            Attempts = attempt;
            IsCorrect = isCorrect;
            Feedback = ReviewFeedback(evaluated.Result.Feedback);
            CorrectAnswer = evaluated.CorrectAnswer;
            Explanation = evaluated.Explanation;
            if (isCorrect) SolvedOnAttempt = attempt;
            Finished = isCorrect || attempt >= AttemptsPerQuestion;
        }

        /// <summary>Les messages ciblés (erreur fréquente, unité, fraction à simplifier) sont gardés tels quels.</summary>
        private static string ReviewFeedback(string feedback) =>
            feedback == ExerciseEngine.Answers.AnswerValidator.IncorrectFeedback ? IncorrectReviewFeedback : feedback;
    }
}
