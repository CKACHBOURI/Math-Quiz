using System.Security.Cryptography;
using System.Text.Json;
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
        string? schoolLevel, string? skill, string? kind, int? difficulty, int? page, int? pageSize, CancellationToken cancellationToken)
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
            })
            .ToListAsync(cancellationToken);

        return new PagedResult<ExerciseSummaryDto>(
            items.Select(e => new ExerciseSummaryDto(
                e.Code, e.Kind.ToString(), e.ExerciseType, e.SkillCode, e.Level, e.Difficulty, e.ExperiencePoints, e.Status.ToString(), e.Version, e.Title)).ToList(),
            paging.Page,
            paging.PageSize,
            total);
    }

    /// <summary>Renvoie un exercice fixe jouable (sans la réponse).</summary>
    public async Task<PlayableExerciseDto> GetFixedAsync(string code, CancellationToken cancellationToken)
    {
        var row = await LoadAsync(code, cancellationToken);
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

    public async Task<IReadOnlyList<PlayableExerciseDto>> GenerateAsync(GenerateExercisesRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.TemplateCode)) throw RequestValidationException.For("templateCode", "Obligatoire.");
        if (request.Count is < 1 or > MaxGeneratedPerRequest)
        {
            throw RequestValidationException.For("count", $"Doit être compris entre 1 et {MaxGeneratedPerRequest}.");
        }

        if (request.Seed is < 0) throw RequestValidationException.For("seed", "Doit être positif ou nul.");

        var row = await LoadAsync(request.TemplateCode, cancellationToken);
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
    /// Corrige une réponse côté serveur. Pour un modèle dynamique, l'exercice est régénéré à partir de la seed :
    /// la correction ne dépend jamais d'une information fournie par le client autre que la réponse elle-même.
    /// </summary>
    public async Task<AnswerResultDto> ValidateAsync(ValidateAnswerRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.ExerciseCode)) throw RequestValidationException.For("exerciseCode", "Obligatoire.");
        if (request.Answer is null || request.Answer.Length > AnswerParser.MaxInputLength * 4)
        {
            throw RequestValidationException.For("answer", "Réponse absente ou trop longue.");
        }

        if (request.AttemptNumber is < 1 or > 100) throw RequestValidationException.For("attemptNumber", "Doit être compris entre 1 et 100.");

        var row = await LoadAsync(request.ExerciseCode, cancellationToken);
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

        var reveal = validation.IsCorrect || request.AttemptNumber >= RevealAnswerFromAttempt;
        return new AnswerResultDto(
            validation.Outcome.ToString(),
            validation.IsCorrect,
            validation.Feedback,
            validation.ErrorCode,
            reveal ? validation.CorrectAnswer : null,
            reveal && !string.IsNullOrWhiteSpace(explanation) ? explanation : null,
            ExperienceCalculator.Calculate(baseXp, validation.IsCorrect, request.AttemptNumber, request.HintUsed));
    }

    private IQueryable<ExerciseContent> VisibleExercises()
    {
        var statuses = _options.VisibleStatuses.ToArray();
        return db.Exercises.AsNoTracking().Where(e => statuses.Contains(e.Status));
    }

    private async Task<ExerciseRow> LoadAsync(string code, CancellationToken cancellationToken)
    {
        if (code.Length > 64) throw RequestValidationException.For("code", "64 caractères maximum.");
        var row = await VisibleExercises()
            .Where(e => e.Code == code)
            .Select(e => new ExerciseRow(
                e.Code, e.Kind, e.Version, e.RowVersion, e.DefinitionJson, e.Skill!.Code, e.Skill.Chapter!.SchoolLevel!.Code))
            .FirstOrDefaultAsync(cancellationToken);
        return row ?? throw new NotFoundException($"Exercice '{code}' introuvable.");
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
        string Code, ExerciseKind Kind, int Version, long RowVersion, string DefinitionJson, string SkillCode, string SchoolLevel);
}
