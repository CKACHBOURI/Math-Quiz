namespace MathQuest.Contracts;

/// <summary>
/// Stage sur la carte d'un enfant. <see cref="LockReason"/> : « previous-stage » (franchir le stage précédent),
/// « previous-world » (terminer l'aventure précédente) ou « premium » (abonnement nécessaire) ; null si le stage est jouable.
/// </summary>
public sealed record StageDto(
    string Code,
    int Order,
    string Title,
    string? Description,
    bool IsChallenge,
    int QuestionCount,
    string AccessTier,
    bool Locked,
    string? LockReason,
    int BestStars,
    int CompletedCount);

/// <summary>
/// Aventure (monde) d'une classe. Les aventures d'une même classe se suivent : <see cref="Locked"/> tant que la
/// dernière étape de l'aventure précédente n'a pas au moins une étoile.
/// </summary>
public sealed record WorldDto(
    string Code,
    string Title,
    string? Description,
    string SchoolLevel,
    string Theme,
    int Order,
    bool IsRecommended,
    int EarnedStars,
    int MaxStars,
    IReadOnlyList<StageDto> Stages,
    bool Locked = false);

/// <summary>Partie lancée : questions tirées par le serveur, sans les réponses.</summary>
public sealed record StageRunDto(Guid RunId, string StageCode, string StageTitle, int QuestionCount, IReadOnlyList<PlayableExerciseDto> Questions);

/// <summary>Réponse à la question <see cref="QuestionIndex"/> (à partir de 0). Le numéro d'essai est tenu par le serveur.</summary>
public sealed record StageAnswerRequest(int QuestionIndex, string Answer, bool HintUsed = false);

/// <summary>Bilan d'une partie terminée.</summary>
/// <summary>
/// Bilan d'une partie terminée. <see cref="Stars"/> va de 0 à 5. <see cref="Review"/> donne, question par question,
/// le résultat et la correction : en mode évaluation, c'est le seul moment où l'enfant les découvre.
/// </summary>
public sealed record StageCompletionDto(
    int Stars,
    int ScorePercent,
    int BestStars,
    int NewStars,
    int BonusExperience,
    int ExperienceEarned,
    int TotalExperience,
    string? NextStageCode,
    bool NextStageUnlocked,
    IReadOnlyList<StageReviewItemDto>? Review = null,
    int CorrectCount = 0,
    int MaxStars = 5);

/// <summary>Correction d'une question de la partie, révélée dans le bilan final.</summary>
public sealed record StageReviewItemDto(int QuestionIndex, bool IsCorrect, string Feedback, string CorrectAnswer, string? Explanation);

/// <summary>
/// Résultat d'une réponse dans une partie. <see cref="QuestionFinished"/> : réussie, ou deuxième essai utilisé
/// (la bonne réponse est alors donnée). <see cref="Completion"/> est renseigné quand la dernière question est terminée.
/// </summary>
public sealed record StageAnswerResultDto(
    ChildAnswerResultDto Result,
    int QuestionIndex,
    int AttemptsUsed,
    bool QuestionFinished,
    StageCompletionDto? Completion);

public sealed record StageProgressDto(
    string StageCode, int BestStars, int BestScorePercent, int CompletedCount, DateTime? FirstPassedAtUtc, DateTime LastPlayedAtUtc);
