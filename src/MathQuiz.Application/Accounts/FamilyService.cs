using MathQuiz.Application.Common;
using MathQuiz.Contracts;
using MathQuiz.Domain.Accounts;
using MathQuiz.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MathQuiz.Application.Accounts;

/// <summary>Profils enfants et consentements d'un compte parent.</summary>
public sealed class FamilyService(
    IApplicationDbContext db, EntitlementService entitlements, TimeProvider timeProvider, IOptions<LegalOptions> legal)
{
    private static readonly ConsentType[] RegistrationConsents =
        [ConsentType.TermsOfService, ConsentType.PrivacyPolicy, ConsentType.ChildDataProcessing, ConsentType.ParentalAuthority];

    /// <summary>Vérifie les consentements d'inscription avant toute création de compte.</summary>
    public void ValidateRegistrationConsents(RegisterRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        if (!request.AcceptTermsOfService) errors["acceptTermsOfService"] = ["L'acceptation des conditions d'utilisation est obligatoire."];
        if (!request.AcceptPrivacyPolicy) errors["acceptPrivacyPolicy"] = ["La prise de connaissance de la politique de confidentialité est obligatoire."];
        if (!request.ConsentChildDataProcessing)
        {
            errors["consentChildDataProcessing"] = ["Le consentement au traitement des données de jeu de vos enfants est nécessaire pour créer leurs profils."];
        }

        if (!request.ConfirmParentalAuthority)
        {
            errors["confirmParentalAuthority"] = ["Le compte doit être créé par un adulte titulaire de l'autorité parentale."];
        }

        if (!string.Equals(request.DocumentsVersion, legal.Value.CurrentDocumentsVersion, StringComparison.Ordinal))
        {
            errors["documentsVersion"] = [$"Les documents acceptés ne sont pas la version en vigueur ({legal.Value.CurrentDocumentsVersion})."];
        }

        if (errors.Count > 0) throw new RequestValidationException(errors);
    }

    public async Task RecordRegistrationConsentsAsync(Guid parentAccountId, CancellationToken cancellationToken)
    {
        var now = Now();
        foreach (var type in RegistrationConsents)
        {
            db.Consents.Add(ConsentRecord.Give(parentAccountId, type, legal.Value.CurrentDocumentsVersion, now));
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ConsentDto>> GetConsentsAsync(Guid parentAccountId, CancellationToken cancellationToken)
    {
        var consents = await db.Consents.AsNoTracking()
            .Where(c => c.ParentAccountId == parentAccountId)
            .OrderBy(c => c.GivenAtUtc)
            .ToListAsync(cancellationToken);
        return consents.Select(ToDto).ToList();
    }

    /// <summary>Donne (ou redonne) le consentement au traitement des données des enfants.</summary>
    public async Task GiveChildDataConsentAsync(Guid parentAccountId, string documentsVersion, CancellationToken cancellationToken)
    {
        if (!string.Equals(documentsVersion, legal.Value.CurrentDocumentsVersion, StringComparison.Ordinal))
        {
            throw RequestValidationException.For("documentsVersion", $"Version en vigueur : {legal.Value.CurrentDocumentsVersion}.");
        }

        if (await HasChildDataConsentAsync(parentAccountId, cancellationToken)) return;
        db.Consents.Add(ConsentRecord.Give(parentAccountId, ConsentType.ChildDataProcessing, documentsVersion, Now()));
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Retrait du consentement au traitement des données des enfants : les données ne peuvent plus être traitées,
    /// donc tous les profils enfants et leur progression sont supprimés. Le compte parent est conservé.
    /// </summary>
    public async Task<int> WithdrawChildDataConsentAsync(Guid parentAccountId, CancellationToken cancellationToken)
    {
        var now = Now();
        var active = await db.Consents
            .Where(c => c.ParentAccountId == parentAccountId && c.Type == ConsentType.ChildDataProcessing && c.WithdrawnAtUtc == null)
            .ToListAsync(cancellationToken);
        foreach (var consent in active) consent.Withdraw(now);

        // Le retrait est enregistré d'abord : plus aucun traitement n'est possible, même si la suppression échouait ensuite.
        await db.SaveChangesAsync(cancellationToken);
        var childIds = await db.ChildProfiles.Where(c => c.ParentAccountId == parentAccountId).Select(c => c.Id).ToListAsync(cancellationToken);
        await DeleteChildDataAsync(childIds, cancellationToken);
        await db.ChildProfiles.Where(c => c.ParentAccountId == parentAccountId).ExecuteDeleteAsync(cancellationToken);
        return childIds.Count;
    }

    public async Task<IReadOnlyList<ChildProfileDto>> ListChildrenAsync(Guid parentAccountId, CancellationToken cancellationToken)
    {
        var children = await db.ChildProfiles.AsNoTracking()
            .Where(c => c.ParentAccountId == parentAccountId)
            .OrderBy(c => c.CreatedAtUtc)
            .ToListAsync(cancellationToken);
        return children.Select(ToDto).ToList();
    }

    public async Task<ChildProfileDto> GetChildAsync(Guid parentAccountId, Guid childId, CancellationToken cancellationToken) =>
        ToDto(await GetOwnedChildAsync(parentAccountId, childId, cancellationToken));

    public async Task<ChildProfileDto> CreateChildAsync(Guid parentAccountId, ChildProfileRequest request, CancellationToken cancellationToken)
    {
        if (!await HasChildDataConsentAsync(parentAccountId, cancellationToken))
        {
            throw new ConflictException("child-data-consent-required", "Le consentement au traitement des données des enfants est nécessaire pour créer un profil.");
        }

        await EnsureSchoolLevelExistsAsync(request.SchoolLevel, cancellationToken);
        var access = await entitlements.ResolveAsync(parentAccountId, cancellationToken);
        var max = entitlements.MaxChildProfiles(access);
        var count = await db.ChildProfiles.CountAsync(c => c.ParentAccountId == parentAccountId, cancellationToken);
        if (count >= max)
        {
            throw new ConflictException(
                access.HasPremium ? "child-profile-limit" : "child-profile-limit-free",
                access.Plan == AccountPlan.Family
                    ? $"Nombre maximal de profils enfants atteint ({max})."
                    : $"Votre offre permet {max} profil(s) enfant(s). La formule Famille permet d'en ajouter.");
        }

        var child = Domain(() => ChildProfile.Create(parentAccountId, request.DisplayName, request.SchoolLevel, request.AvatarCode));
        db.ChildProfiles.Add(child);
        await db.SaveChangesAsync(cancellationToken);
        return ToDto(child);
    }

    public async Task<ChildProfileDto> UpdateChildAsync(Guid parentAccountId, Guid childId, ChildProfileRequest request, CancellationToken cancellationToken)
    {
        var child = await GetOwnedChildAsync(parentAccountId, childId, cancellationToken);
        await EnsureSchoolLevelExistsAsync(request.SchoolLevel, cancellationToken);
        Domain(() =>
        {
            child.Update(request.DisplayName, request.SchoolLevel, request.AvatarCode);
            return child;
        });
        await db.SaveChangesAsync(cancellationToken);
        return ToDto(child);
    }

    /// <summary>Supprime définitivement un profil enfant et toute sa progression.</summary>
    public async Task DeleteChildAsync(Guid parentAccountId, Guid childId, CancellationToken cancellationToken)
    {
        var child = await GetOwnedChildAsync(parentAccountId, childId, cancellationToken);
        await DeleteChildDataAsync([child.Id], cancellationToken);
        db.ChildProfiles.Remove(child);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Données de la famille pour l'export RGPD (consentements, enfants, progression, abonnements).</summary>
    public async Task<FamilyExportDto> ExportAsync(Guid parentAccountId, CancellationToken cancellationToken)
    {
        var now = Now();
        var children = await db.ChildProfiles.AsNoTracking().Where(c => c.ParentAccountId == parentAccountId).OrderBy(c => c.CreatedAtUtc).ToListAsync(cancellationToken);
        var childIds = children.Select(c => c.Id).ToList();
        var skills = await db.SkillProgress.AsNoTracking().Where(s => childIds.Contains(s.ChildProfileId)).ToListAsync(cancellationToken);
        var attempts = await db.ExerciseAttempts.AsNoTracking().Where(a => childIds.Contains(a.ChildProfileId)).OrderBy(a => a.AnsweredAtUtc).ToListAsync(cancellationToken);
        var subscriptions = await db.Subscriptions.AsNoTracking().Where(s => s.ParentAccountId == parentAccountId).ToListAsync(cancellationToken);
        var stages = await db.StageProgress.AsNoTracking().Where(p => childIds.Contains(p.ChildProfileId)).ToListAsync(cancellationToken);

        return new FamilyExportDto(
            await GetConsentsAsync(parentAccountId, cancellationToken),
            children.Select(c => new ChildExportDto(
                ToDto(c),
                skills.Where(s => s.ChildProfileId == c.Id).OrderBy(s => s.SkillCode, StringComparer.Ordinal).Select(ProgressService.ToDto).ToList(),
                attempts.Where(a => a.ChildProfileId == c.Id).Select(a => new AttemptExportDto(
                    a.ExerciseCode, a.SkillCode, a.Seed, a.AttemptNumber, a.Outcome, a.IsCorrect, a.HintUsed, a.ExperienceAwarded, a.AnsweredAtUtc)).ToList(),
                stages.Where(p => p.ChildProfileId == c.Id).OrderBy(p => p.StageCode, StringComparer.Ordinal)
                    .Select(p => new StageProgressDto(p.StageCode, p.BestStars, p.BestScorePercent, p.CompletedCount, p.FirstPassedAtUtc, p.LastPlayedAtUtc)).ToList())).ToList(),
            subscriptions.Select(s => SubscriptionService.ToDto(s, now)).ToList());
    }

    internal async Task<ChildProfile> GetOwnedChildAsync(Guid parentAccountId, Guid childId, CancellationToken cancellationToken) =>
        // Un profil d'une autre famille répond « introuvable » (pas 403) : on ne révèle pas son existence.
        await db.ChildProfiles.FirstOrDefaultAsync(c => c.Id == childId && c.ParentAccountId == parentAccountId, cancellationToken)
        ?? throw new NotFoundException("Profil enfant introuvable.");

    private Task<bool> HasChildDataConsentAsync(Guid parentAccountId, CancellationToken cancellationToken) =>
        db.Consents.AnyAsync(
            c => c.ParentAccountId == parentAccountId && c.Type == ConsentType.ChildDataProcessing && c.WithdrawnAtUtc == null,
            cancellationToken);

    private async Task DeleteChildDataAsync(List<Guid> childIds, CancellationToken cancellationToken)
    {
        if (childIds.Count == 0) return;
        await db.ExerciseAttempts.Where(a => childIds.Contains(a.ChildProfileId)).ExecuteDeleteAsync(cancellationToken);
        await db.SkillProgress.Where(s => childIds.Contains(s.ChildProfileId)).ExecuteDeleteAsync(cancellationToken);
        await db.StageRuns.Where(r => childIds.Contains(r.ChildProfileId)).ExecuteDeleteAsync(cancellationToken);
        await db.StageProgress.Where(p => childIds.Contains(p.ChildProfileId)).ExecuteDeleteAsync(cancellationToken);
    }

    private async Task EnsureSchoolLevelExistsAsync(string? schoolLevel, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(schoolLevel) || !await db.SchoolLevels.AnyAsync(l => l.Code == schoolLevel, cancellationToken))
        {
            throw RequestValidationException.For("schoolLevel", "Niveau scolaire inconnu (CP, CE1, CE2, CM1, CM2, 6E, 5E, 4E, 3E).");
        }
    }

    private static T Domain<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (DomainException ex)
        {
            throw RequestValidationException.For("profile", ex.Message);
        }
    }

    private DateTime Now() => timeProvider.GetUtcNow().UtcDateTime;

    internal static ChildProfileDto ToDto(ChildProfile c) =>
        new(c.Id, c.DisplayName, c.SchoolLevelCode, c.AvatarCode, c.TotalExperience, c.CreatedAtUtc);

    private static ConsentDto ToDto(ConsentRecord c) => new(c.Type.ToString(), c.DocumentVersion, c.GivenAtUtc, c.WithdrawnAtUtc);
}
