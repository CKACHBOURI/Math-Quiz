namespace MathQuest.Contracts;

/// <summary>Page de résultats.</summary>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}

public sealed record SchoolLevelDto(string Code, string Name, int Order, string CycleCode, string CycleName);

public sealed record LearningDomainDto(string Code, string Name);

public sealed record ChapterDto(string Code, string Name, string SchoolLevel, string DomainCode, int Order, int SkillCount);

public sealed record SkillDto(
    string Code,
    string Name,
    string? Description,
    string SchoolLevel,
    string ChapterCode,
    string ChapterName,
    string DomainCode,
    string? OfficialReference,
    bool ReferenceVerified,
    IReadOnlyList<string> Prerequisites);

/// <summary>Résumé d'un exercice (fixe ou modèle) sans la réponse.</summary>
public sealed record ExerciseSummaryDto(
    string Code,
    string Kind,
    string ExerciseType,
    string SkillCode,
    string SchoolLevel,
    int Difficulty,
    int ExperiencePoints,
    string Status,
    int Version,
    string Title,
    string AccessTier = "Premium",
    bool Locked = false);

/// <summary>Exercice prêt à être joué. Ne contient jamais la réponse attendue.</summary>
public sealed record PlayableExerciseDto(
    string Code,
    string Kind,
    long? Seed,
    string SkillCode,
    string SchoolLevel,
    string Question,
    string Presentation,
    IReadOnlyList<string> Choices,
    string? Hint,
    string? Unit,
    int Difficulty,
    int ExperiencePoints,
    int EstimatedDurationSeconds);

public sealed record GenerateExercisesRequest(string TemplateCode, long? Seed = null, int Count = 1);

/// <summary>
/// Réponse d'un joueur. Pour un modèle dynamique, <see cref="Seed"/> est obligatoire : le serveur régénère
/// l'exercice et vérifie la réponse lui-même (le client n'est jamais cru sur parole).
/// Le numéro d'essai n'est pas fourni par le client : il est compté par le serveur (voir ADR-0015).
/// </summary>
public sealed record ValidateAnswerRequest(
    string ExerciseCode,
    string Answer,
    long? Seed = null,
    bool HintUsed = false);

public sealed record AnswerResultDto(
    string Outcome,
    bool IsCorrect,
    string Feedback,
    string? ErrorCode,
    string? CorrectAnswer,
    string? Explanation,
    int ExperienceEarned);

public sealed record ContentImportReportDto(
    int SchoolLevels,
    int Chapters,
    int Skills,
    int FixedExercises,
    int Templates,
    IReadOnlyList<string> Errors,
    int Worlds = 0,
    int Stages = 0);
