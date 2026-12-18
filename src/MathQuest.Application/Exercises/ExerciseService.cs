using System.Security.Cryptography;
using System.Text.Json;
using MathQuest.Application.Accounts;
using MathQuest.Application.Common;
using MathQuest.Contracts;
using MathQuest.Domain.Education;
using MathQuest.ExerciseEngine.Answers;
using MathQuest.ExerciseEngine.Generation;
using MathQuest.ExerciseEngine.Model;
using MathQuest.ExerciseEngine.Scoring;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace MathQuest.Application.Exercises;

/// <summary>Consultation, génération et correction des exercices.</summary>
public sealed class ExerciseService(IApplicationDbContext db, IMemoryCache cache, IOptions<ContentOptions> options)
{
    public const int MaxGeneratedPerRequest = 20;

    /// <summary>Nombre d'essais à partir duquel la bonne réponse et l'explication sont révélées.</summary>
    public const int RevealAnswerFromAttempt = 2;

    private static readonly ExerciseGenerator Generator = new();
    private readonly ContentOptions _options = options.Value;

    public async Task<PagedResult<ExerciseSummaryDto>> ListAsync(
        string? schoolLevel, string? skill, string? kind, int? difficulty, int? page, int? pageSize, AccessContext access, CancellationToken cancellationToken)
    {
        var paging = Paging.Normalize(page, pageSize);
        var query = VisibleExercises();
        if (!string.IsNullOrWhiteSpace(schoolLevel)) query = query.Where(e => e.Skill!.Chapter!.SchoolLevel!.Code == schoolLevel);
        if (!string.IsNullOrWhiteSpace(skill)) query = query.Where(e => e.Skill!.Code == skill);
        if (!string.IsNullOrWhiteSpace(kind))
        {
            if (!Enum.TryParse<ExerciseKind>(kind, ignoreCase: true, out var parsedKind))
            {
                throw RequestValidationException.For("kind", "Valeurs possibles : Fixed, Template.");
            }

            query = query.Where(e => e.Kind == parsedKind);
        }

        if (difficulty.HasValue) query = query.Where(e => e.Difficulty == difficulty.Value);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(e => e.Skill!.Chapter!.SchoolLevel!.Order).ThenBy(e => e.Code)
            .Skip(paging.Skip).Take(paging.PageSize)
            .Select(e => new
            {
                e.Code,
                e.Kind,
                e.ExerciseType,
                SkillCode = e.Skill!.Code,
                Level = e.Skill.Chapter!.SchoolLevel!.Code,
                e.Difficulty,
                e.ExperiencePoints,
                e.Status,
                e.Version,
                e.Title,
                e.AccessTier,
            })
            .ToListAsync(cancellationToken);

        return new PagedResult<ExerciseSummaryDto>(
            items.Select(e => new ExerciseSummaryDto(
                e.Code, e.Kind.ToString(), e.ExerciseType, e.SkillCode, e.Level, e.Difficulty, e.ExperiencePoints, e.Status.ToString(), e.Version, e.Title,
                e.AccessTier.ToString(), e.AccessTier == AccessTier.Premium && !access.HasPremium)).ToList(),
            paging.Page,
            paging.PageSize,
            total);
    }

    /// <summary>Renvoie un exercice fixe jouable (sans la réponse).</summary>
    public async Task<PlayableExerciseDto> GetFixedAsync(string code, AccessContext access, CancellationToken cancellationToken)
    {
        var row = await LoadAsync(code, access, cancellationToken);
        if (row.Kind != ExerciseKind.Fixed)
        {
            throw RequestValidationException.For("code", "Cet exercice est un modèle dynamique : utilisez /exercises/generate.");
        }

        var definition = GetDefinition<FixedExerciseDefinition>(row);
        return new PlayableExerciseDto(
            row.Code,
            row.Kind.ToString(),
            null,
            row.SkillCode,
            row.SchoolLevel,
            definition.Question,
            definition.Type == FixedExerciseType.MultipleChoice ? "MultipleChoice" : definition.Type == FixedExerciseType.TrueFalse ? "TrueFalse" : "Input",
            definition.Type == FixedExerciseType.TrueFalse ? ["Vrai", "Faux"] : definition.Choices,
            definition.Hint,
            definition.Unit,
            definition.Difficulty,
            definition.ExperiencePoints,
            definition.EstimatedDurationSeconds);
    }

    public async Task<IReadOnlyList<PlayableExerciseDto>> GenerateAsync(GenerateExercisesRequest request, AccessContext access, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.TemplateCode)) throw RequestValidationException.For("templateCode", "Obligatoire.");
        if (request.Count is < 1 or > MaxGeneratedPerRequest)
        {
            throw RequestValidationException.For("count", $"Doit être compris entre 1 et {MaxGeneratedPerRequest}.");
        }

        if (request.Seed is < 0) throw RequestValidationException.For("seed", "Doit être positif ou nul.");

        var row = await LoadAsync(request.TemplateCode, access, cancellationToken);
        if (row.Kind != ExerciseKind.Template)
        {
            throw RequestValidationException.For("templateCode", "Cet exercice n'est pas un modèle dynamique.");
        }

        var template = GetDefinition<ExerciseTemplateDefinition>(row);
        var firstSeed = request.Seed ?? RandomNumberGenerator.GetInt32(int.MaxValue);
        var result = new List<PlayableExerciseDto>(request.Count);
        for (var i = 0; i < request.Count; i++)
        {
            var exercise = Generator.Generate(template, firstSeed + i);
            result.Add(new PlayableExerciseDto(
                row.Code,
                row.Kind.ToString(),
                exercise.Seed,
                row.SkillCode,
                row.SchoolLevel,
                exercise.Question,
                template.Presentation.ToString(),
                exercise.Choices,
                string.IsNullOrEmpty(exercise.Hint) ? null : exercise.Hint,
                template.Unit,
                template.Difficulty,
                template.ExperiencePoints,
                template.EstimatedDurationSeconds));
        }

        return result;
    }

    /// <summary>
    /// Corrige une réponse côté serveur, sans compte ni historique. Pour un modèle dynamique, l'exercice est régénéré
    /// à partir de la seed : la correction ne dépend jamais d'une information fournie par le client autre que la réponse.
    /// Sans historique, chaque envoi est un premier essai : la réponse attendue n'est révélée qu'après une réussite
    /// (sinon cet appel servirait à obtenir la réponse de n'importe quelle question, y compris celle d'une partie).
    /// </summary>
    public async Task<AnswerResultDto> ValidateAsync(ValidateAnswerRequest request, AccessContext access, CancellationToken cancellationToken) =>
        (await EvaluateAsync(request, FirstAttempt, access, null, cancellationToken)).Result;

    /// <summary>
    /// Correction avec les informations nécessaires à l'enregistrement de la progression.
    /// Le numéro d'essai est toujours déterminé par le serveur, jamais lu dans la requête : <paramref name="attemptNumberFor"/>
    /// le calcule pour l'instance réellement jouée (code et seed normalisés, seed ignorée pour un exercice fixe).
    /// </summary>
    internal async Task<EvaluatedAnswer> EvaluateAsync(
        ValidateAnswerRequest request,
        Func<ExerciseInstance, CancellationToken, Task<int>> attemptNumberFor,
        AccessContext access,
        string? schoolLevel,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.ExerciseCode)) throw RequestValidationException.For("exerciseCode", "Obligatoire.");
        if (request.Answer is null || request.Answer.Length > AnswerParser.MaxInputLength * 4)
        {
            throw RequestValidationException.For("answer", "Réponse absente ou trop longue.");
        }

        var row = await LoadAsync(request.ExerciseCode, access, cancellationToken);
        if (schoolLevel is not null && row.SchoolLevel != schoolLevel) throw new NotFoundException("Exercice introuvable.");
        AnswerValidationResult validation;
        string? explanation;
        int baseXp;

        if (row.Kind == ExerciseKind.Template)
        {
            if (request.Seed is null or < 0) throw RequestValidationException.For("seed", "Obligatoire pour un modèle dynamique.");
            var template = GetDefinition<ExerciseTemplateDefinition>(row);
            var exercise = Generator.Generate(template, request.Seed.Value);
            validation = AnswerValidator.Validate(exercise, request.Answer);
            explanation = exercise.Explanation;
            baseXp = template.ExperiencePoints;
        }
        else
        {
            var definition = GetDefinition<FixedExerciseDefinition>(row);
            validation = AnswerValidator.Validate(definition, request.Answer);
            explanation = definition.Explanation;
            baseXp = definition.ExperiencePoints;
        }

        var instance = new ExerciseInstance(row.Code, row.Kind == ExerciseKind.Template ? request.Seed : null);
        var attemptNumber = await attemptNumberFor(instance, cancellationToken);
        ArgumentOutOfRangeException.ThrowIfLessThan(attemptNumber, 1);
        var reveal = validation.IsCorrect || attemptNumber >= RevealAnswerFromAttempt;
        var result = new AnswerResultDto(
            validation.Outcome.ToString(),
            validation.IsCorrect,
            validation.Feedback,
            validation.ErrorCode,
            reveal ? validation.CorrectAnswer : null,
            reveal && !string.IsNullOrWhiteSpace(explanation) ? explanation : null,
            ExperienceCalculator.Calculate(baseXp, validation.IsCorrect, attemptNumber, request.HintUsed));
        return new EvaluatedAnswer(
            result, instance.ExerciseCode, row.SkillCode, instance.Seed, attemptNumber,
            validation.CorrectAnswer, string.IsNullOrWhiteSpace(explanation) ? null : explanation);
    }

    private static Task<int> FirstAttempt(ExerciseInstance instance, CancellationToken cancellationToken) => Task.FromResult(1);

    private IQueryable<ExerciseContent> VisibleExercises()
    {
        var statuses = _options.VisibleStatuses.ToArray();
        return db.Exercises.AsNoTracking().Where(e => statuses.Contains(e.Status));
    }

    /// <summary>
    /// Charge un exercice visible et vérifie l'offre : un contenu Premium n'est ni servi ni corrigé sans abonnement actif
    /// (la correction est aussi protégée, sinon elle permettrait de jouer un contenu Premium connu à l'avance).
    /// </summary>
    private async Task<ExerciseRow> LoadAsync(string code, AccessContext access, CancellationToken cancellationToken)
    {
        if (code.Length > 64) throw RequestValidationException.For("code", "64 caractères maximum.");
        var row = await VisibleExercises()
            .Where(e => e.Code == code)
            .Select(e => new ExerciseRow(
                e.Code, e.Kind, e.Version, e.RowVersion, e.DefinitionJson, e.Skill!.Code, e.Skill.Chapter!.SchoolLevel!.Code, e.AccessTier))
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException($"Exercice '{code}' introuvable.");
        if (row.AccessTier == AccessTier.Premium && !access.HasPremium && !access.UnlockedByStage)
        {
            throw new PremiumRequiredException($"L'exercice '{code}' est réservé aux abonnés.");
        }

        return row;
    }

    private T GetDefinition<T>(ExerciseRow row)
        where T : class
    {
        var key = $"exercise-definition:{row.Code}:{row.Version}:{row.RowVersion}";
        return cache.GetOrCreate(key, entry =>
        {
            entry.SlidingExpiration = TimeSpan.FromMinutes(30);
            entry.Size = 1;
            return JsonSerializer.Deserialize<T>(row.DefinitionJson, ContentJson.Options)
                ?? throw new InvalidOperationException($"Définition JSON vide pour l'exercice {row.Code}.");
        })!;
    }

    private sealed record ExerciseRow(
        string Code, ExerciseKind Kind, int Version, long RowVersion, string DefinitionJson, string SkillCode, string SchoolLevel, AccessTier AccessTier);
}

/// <summary>Réponse corrigée et identifiants de l'instance jouée (seed null pour un exercice fixe).</summary>
/// <remarks>
/// <see cref="CorrectAnswer"/> et <see cref="Explanation"/> restent côté serveur : ils ne sont transmis au client que
/// lorsque la règle de révélation l'autorise (réussite, 2e essai, ou bilan d'une partie terminée).
/// </remarks>
internal sealed record EvaluatedAnswer(
    AnswerResultDto Result, string ExerciseCode, string SkillCode, long? Seed, int AttemptNumber, string CorrectAnswer, string? Explanation);

/// <summary>Instance d'exercice jouée : code et seed (null pour un exercice fixe).</summary>
internal sealed record ExerciseInstance(string ExerciseCode, long? Seed);
