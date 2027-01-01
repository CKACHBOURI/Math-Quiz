using MathQuiz.Application.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MathQuiz.Application.Accounts;

/// <summary>Règles des offres (ADR-0025) : Gratuit avec publicité, Solo et Famille sans publicité.</summary>
public sealed class PlanOptions
{
    public const string SectionName = "Plans";

    /// <summary>Nombre de profils enfants autorisés sans abonnement.</summary>
    public int FreeMaxChildProfiles { get; set; } = 1;

    /// <summary>Nombre de profils enfants autorisés avec la formule Solo.</summary>
    public int SoloMaxChildProfiles { get; set; } = 1;

    /// <summary>Nombre de profils enfants autorisés avec la formule Famille (plafond contre le partage de comptes).</summary>
    public int FamilyMaxChildProfiles { get; set; } = 10;

    /// <summary>Produits (boutiques et site) de la formule Solo ; tout autre abonnement vendu donne la formule Famille.</summary>
    public List<string> SoloProductIds { get; set; } = [];
}

/// <summary>Version en vigueur des documents juridiques (CGU, politique de confidentialité).</summary>
public sealed class LegalOptions
{
    public const string SectionName = "Legal";

    public string CurrentDocumentsVersion { get; set; } = "2026-12";
}

/// <summary>Formule d'un compte, de la plus simple à la plus complète.</summary>
public enum AccountPlan
{
    Free,
    Solo,
    Family,
}

/// <summary>Droits de l'appelant : anonyme, compte gratuit ou compte abonné (Solo ou Famille).</summary>
public sealed record AccessContext(Guid? ParentAccountId, AccountPlan Plan)
{
    public static AccessContext Anonymous { get; } = new(null, AccountPlan.Free);

    /// <summary>Abonné, quelle que soit la formule : pas de publicité, contenus Premium ouverts.</summary>
    public bool HasPremium => Plan != AccountPlan.Free;

    /// <summary>
    /// Accès donné par une étape ouverte (ADR-0021) : l'offre est décidée par l'étape, donc ses exercices se jouent même
    /// s'ils sont marqués Premium dans le catalogue. Le serveur ne le pose qu'après avoir vérifié les verrous de l'étape.
    /// </summary>
    public bool UnlockedByStage { get; init; }

    /// <summary>Droits pour jouer les exercices d'une étape dont l'ouverture vient d'être vérifiée.</summary>
    internal AccessContext ForOpenStage() => this with { UnlockedByStage = true };

    public string PlanName => Plan.ToString();
}

/// <summary>Calcule les droits d'un compte à partir de ses abonnements vérifiés.</summary>
public sealed class EntitlementService(IApplicationDbContext db, TimeProvider timeProvider, IOptions<PlanOptions> options)
{
    private readonly PlanOptions _plans = options.Value;

    public async Task<AccessContext> ResolveAsync(Guid? parentAccountId, CancellationToken cancellationToken)
    {
        if (parentAccountId is not { } id) return AccessContext.Anonymous;
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var subscriptions = await db.Subscriptions.AsNoTracking()
            .Where(s => s.ParentAccountId == id)
            .ToListAsync(cancellationToken);
        var plan = subscriptions.Where(s => s.GrantsAccessAt(now)).Select(s => PlanOf(s.ProductId)).DefaultIfEmpty(AccountPlan.Free).Max();
        return new AccessContext(id, plan);
    }

    /// <summary>Formule donnée par un produit d'abonnement.</summary>
    public AccountPlan PlanOf(string productId) =>
        _plans.SoloProductIds.Contains(productId, StringComparer.Ordinal) ? AccountPlan.Solo : AccountPlan.Family;

    public int MaxChildProfiles(AccessContext access) => MaxChildProfiles(access.Plan);

    public int MaxChildProfiles(AccountPlan plan) => plan switch
    {
        AccountPlan.Family => _plans.FamilyMaxChildProfiles,
        AccountPlan.Solo => _plans.SoloMaxChildProfiles,
        _ => _plans.FreeMaxChildProfiles,
    };
}
