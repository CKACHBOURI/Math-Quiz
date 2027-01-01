namespace MathQuiz.Contracts;

// ----- Compte parent -----

/// <summary>
/// Création d'un compte parent. Les quatre consentements sont obligatoires et tracés avec la version des documents
/// présentés (<see cref="DocumentsVersion"/>), qui doit être la version en vigueur.
/// </summary>
public sealed record RegisterRequest(
    string Email,
    string Password,
    bool AcceptTermsOfService,
    bool AcceptPrivacyPolicy,
    bool ConsentChildDataProcessing,
    bool ConfirmParentalAuthority,
    string DocumentsVersion);

public sealed record LoginRequest(string Email, string Password);

public sealed record RefreshRequest(string RefreshToken);

public sealed record EmailRequest(string Email);

public sealed record ResetPasswordRequest(string Email, string ResetCode, string NewPassword);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

/// <summary>Suppression définitive du compte : le mot de passe est redemandé.</summary>
public sealed record DeleteAccountRequest(string Password);

/// <summary>Compte parent. <see cref="Plan"/> : « Free » (avec publicité), « Solo » ou « Family » (sans publicité).</summary>
public sealed record AccountDto(
    string Email,
    bool EmailConfirmed,
    DateTime CreatedAtUtc,
    string Plan,
    int MaxChildProfiles,
    int ChildProfileCount,
    SubscriptionDto? Subscription);

public sealed record ConsentDto(string Type, string DocumentVersion, DateTime GivenAtUtc, DateTime? WithdrawnAtUtc);

// ----- Profils enfants et progression -----

public sealed record ChildProfileRequest(string DisplayName, string SchoolLevel, string AvatarCode);

public sealed record ChildProfileDto(
    Guid Id, string DisplayName, string SchoolLevel, string AvatarCode, int TotalExperience, DateTime CreatedAtUtc);

public sealed record SkillProgressDto(
    string SkillCode, int AttemptCount, int CorrectCount, int SuccessRatePercent, int ExperienceEarned, DateTime LastPracticedAtUtc);

public sealed record ChildProgressDto(Guid ChildProfileId, int TotalExperience, int AttemptCount, IReadOnlyList<SkillProgressDto> Skills);

/// <summary>
/// Résultat d'une réponse enregistrée pour un enfant. <see cref="AlreadyRewarded"/> indique que cette instance
/// d'exercice avait déjà rapporté des points : on peut rejouer, mais les points ne sont attribués qu'une fois.
/// </summary>
public sealed record ChildAnswerResultDto(AnswerResultDto Answer, bool AlreadyRewarded, int TotalExperience);

// ----- Abonnement -----

/// <summary>
/// Achat effectué dans l'application mobile. Le jeton d'achat est vérifié par le serveur auprès de la boutique :
/// le client n'est jamais cru sur parole.
/// </summary>
public sealed record SubmitPurchaseRequest(string Store, string ProductId, string PurchaseToken);

public sealed record SubscriptionDto(string Store, string ProductId, string Status, DateTime ExpiresAtUtc, bool IsSandbox, bool GrantsAccess);

/// <summary>Réglages publics de la page web : outils de développement visibles ou non (ADR-0024).</summary>
public sealed record ClientConfigDto(bool DevTools);

// ----- Paiement sur le site web (ADR-0023) -----

/// <summary>Formule proposée sur le site : nom, prix affiché et nombre maximal de profils enfants.</summary>
public sealed record WebPlanDto(string Code, string Label, string Price, int MaxChildProfiles);

/// <summary>
/// Lancement du paiement d'une formule. <see cref="AcceptImmediateAccess"/> : le parent demande l'accès immédiat et renonce
/// au délai de rétractation de 14 jours (obligatoire pour un contenu numérique fourni tout de suite).
/// </summary>
public sealed record WebCheckoutStartRequest(string Plan, bool AcceptImmediateAccess);

/// <summary>Adresse de la page de paiement hébergée par le prestataire.</summary>
public sealed record WebCheckoutDto(string Url);

// ----- Export RGPD -----

public sealed record AttemptExportDto(
    string ExerciseCode, string SkillCode, long? Seed, int AttemptNumber, string Outcome, bool IsCorrect, bool HintUsed, int ExperienceAwarded, DateTime AnsweredAtUtc);

public sealed record ChildExportDto(
    ChildProfileDto Profile, IReadOnlyList<SkillProgressDto> Skills, IReadOnlyList<AttemptExportDto> Attempts, IReadOnlyList<StageProgressDto>? Stages = null);

public sealed record FamilyExportDto(
    IReadOnlyList<ConsentDto> Consents, IReadOnlyList<ChildExportDto> Children, IReadOnlyList<SubscriptionDto> Subscriptions);

/// <summary>Export de toutes les données personnelles du compte (droit d'accès et de portabilité, RGPD art. 15 et 20).</summary>
public sealed record AccountExportDto(string Email, DateTime CreatedAtUtc, DateTime ExportedAtUtc, FamilyExportDto Family);
