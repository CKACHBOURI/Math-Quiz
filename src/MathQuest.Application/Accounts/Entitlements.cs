using MathQuest.Application.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MathQuest.Application.Accounts;

/// <summary>Règles des offres Gratuit / Premium (valeurs provisoires, à fixer par le porteur de projet).</summary>
public sealed class PlanOptions
{
    public const string SectionName = "Plans";

    /// <summary>Nombre de profils enfants autorisés sans abonnement.</summary>
    public int FreeMaxChildProfiles { get; set; } = 1;

    /// <summary>Nombre de profils enfants autorisés avec un abonnement actif.</summary>
    public int PremiumMaxChildProfiles { get; set; } = 4;
}

/// <summary>Version en vigueur des documents juridiques (CGU, politique de confidentialité).</summary>
public sealed class LegalOptions
{
    public const string SectionName = "Legal";

    public string CurrentDocumentsVersion { get; set; } = "2026-12";
}

/// <summary>Droits de l'appelant : anonyme, compte gratuit ou compte Premium.</summary>
public sealed record AccessContext(Guid? ParentAccountId, bool HasPremium)
{
    public static AccessContext Anonymous { get; } = new(null, false);

    /// <summary>
    /// Accès donné par une étape ouverte (ADR-0021) : l'offre est décidée par l'étape, donc ses exercices se jouent même
    /// s'ils sont marqués Premium dans le catalogue. Le serveur ne le pose qu'après avoir vérifié les verrous de l'étape.
    /// </summary>
    public bool UnlockedByStage { get; init; }

    /// <summary>Droits pour jouer les exercices d'une étape dont l'ouverture vient d'être vérifiée.</summary>
    internal AccessContext ForOpenStage() => this with { UnlockedByStage = true };

    public string PlanName => HasPremium ? "Premium" : "Free";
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
        return new AccessContext(id, subscriptions.Any(s => s.GrantsAccessAt(now)));
    }

    public int MaxChildProfiles(AccessContext access) =>
        access.HasPremium ? _plans.PremiumMaxChildProfiles : _plans.FreeMaxChildProfiles;
}
