namespace MathQuiz.Contracts;

/// <summary>
/// Stage sur la carte d'un enfant. <see cref="LockReason"/> : « previous-stage » (franchir le stage précédent),
/// « previous-world » (terminer l'aventure précédente) ou « premium » (abonnement nécessaire) ; null si le stage est jouable.
/// <see cref="BestPoints"/> : meilleur nombre de bonnes réponses (1 point par bonne réponse) sur <see cref="QuestionCount"/>.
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
    int CompletedCount,
    int BestPoints = 0);

/// <summary>
/// Aventure (monde) d'une classe. Les aventures d'une même classe se suivent : <see cref="Locked"/> tant que la
/// dernière étape de l'aventure précédente n'a pas au moins une étoile. <see cref="EarnedPoints"/> / <see cref="MaxPoints"/> :
/// score de l'aventure (somme des meilleurs points de chaque étape / nombre total de questions).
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
    bool Locked = false,
    int EarnedPoints = 0,
    int MaxPoints = 0);

/// <summary>Partie lancée : questions tirées par le serveur, sans les réponses.</summary>
public sealed record StageRunDto(Guid RunId, string StageCode, string StageTitle, int QuestionCount, IReadOnlyList<PlayableExerciseDto> Questions);

/// <summary>Réponse à la question <see cref="QuestionIndex"/> (à partir de 0). Le numéro d'essai est tenu par le serveur.</summary>
public sealed record StageAnswerRequest(int QuestionIndex, string Answer, bool HintUsed = false);

/// <summary>
/// Bilan d'une partie terminée. <see cref="Stars"/> va de 0 à 5. <see cref="Review"/> donne, question par question,
/// le résultat et la correction : en mode évaluation, c'est le seul moment où l'enfant les découvre.
/// <see cref="Ad"/> : publicité à montrer avant l'étape suivante, ou null (ADR-0025).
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
    int MaxStars = 5,
    AdDto? Ad = null);

/// <summary>Publicité hébergée par MathQuiz, sans lien ni traceur ; fermable après <see cref="CloseAfterSeconds"/> secondes.</summary>
public sealed record AdDto(string Advertiser, string Title, string Text, string ImageUrl, int CloseAfterSeconds);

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

/// <summary>
/// Lancement du mode invité : seule la classe est demandée (aucune donnée personnelle). <see cref="Save"/> : sauvegarde
/// de progression renvoyée telle quelle par le navigateur (<see cref="GuestSaveDto"/>), pour reprendre là où l'invité
/// s'était arrêté (ADR-0019).
/// </summary>
public sealed record GuestSessionRequest(string SchoolLevel, string? Save = null);

/// <summary>
/// Session invité. <see cref="Token"/> est secret : le client le renvoie dans l'en-tête <c>X-Guest-Session</c> et le garde
/// seulement le temps de l'onglet. La session est effacée après <see cref="IdleTimeoutMinutes"/> minutes sans activité.
/// <see cref="Restored"/> : la progression d'une sauvegarde a été reprise.
/// </summary>
public sealed record GuestSessionDto(string Token, string SchoolLevel, int TotalExperience, int IdleTimeoutMinutes, bool Restored = false);

/// <summary>
/// Sauvegarde de la progression invité, chiffrée et signée par le serveur : le navigateur la garde sans pouvoir la lire
/// ni la modifier, et la renvoie à l'ouverture d'une nouvelle session.
/// </summary>
public sealed record GuestSaveDto(string Save, string SchoolLevel, DateTime SavedAtUtc);

/// <summary>Demande de résumé d'une sauvegarde invité (pour que le parent choisisse de la reprendre ou non).</summary>
public sealed record GuestSavePreviewRequest(string Save);

/// <summary>Résumé d'une sauvegarde invité : classe, étapes jouées, étoiles et points (aucune donnée personnelle).</summary>
public sealed record GuestSavePreviewDto(string SchoolLevel, int Stages, int Stars, int TotalExperience, DateTime SavedAtUtc);

/// <summary>Reprise d'une partie invité dans un profil enfant neuf : la sauvegarde renvoyée telle quelle (ADR-0020).</summary>
public sealed record GuestProgressImportRequest(string Save);

/// <summary>Résultat de la reprise : étapes reprises, étoiles et points d'expérience du profil.</summary>
public sealed record GuestProgressImportDto(int StagesImported, int StarsImported, int TotalExperience);

public sealed record StageProgressDto(
    string StageCode, int BestStars, int BestScorePercent, int CompletedCount, DateTime? FirstPassedAtUtc, DateTime LastPlayedAtUtc);
