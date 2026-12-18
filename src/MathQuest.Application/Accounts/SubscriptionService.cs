using MathQuest.Application.Common;
using MathQuest.Contracts;
using MathQuest.Domain.Billing;
using MathQuest.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MathQuest.Application.Accounts;

/// <summary>Configuration de la vente d'abonnements dans l'application mobile.</summary>
public sealed class BillingOptions
{
    public const string SectionName = "Billing";

    /// <summary>
    /// Vérificateur des achats : « None » (vente désactivée) ou « Simulated » (développement et tests uniquement,
    /// interdit en production). Les vérificateurs App Store / Google Play ne sont pas encore implémentés.
    /// </summary>
    public string Verifier { get; set; } = "None";

    /// <summary>Identifiants des produits d'abonnement Premium déclarés dans les boutiques.</summary>
    public List<string> PremiumProductIds { get; set; } = [];
}

/// <summary>Achat confirmé par la boutique (App Store Server API, Google Play Developer API…).</summary>
public sealed record VerifiedPurchase(
    string ProductId, string OriginalTransactionId, SubscriptionStatus Status, DateTime ExpiresAtUtc, bool IsSandbox);

/// <summary>Vérification serveur d'un achat auprès de la boutique. Renvoie null si le jeton est invalide.</summary>
public interface IStorePurchaseVerifier
{
    Task<VerifiedPurchase?> VerifyAsync(StoreKind store, string productId, string purchaseToken, CancellationToken cancellationToken);
}

/// <summary>La vérification des achats n'est pas disponible (traduit en HTTP 503).</summary>
public sealed class ServiceUnavailableException(string message) : Exception(message);

/// <summary>Synthèse des droits d'un compte.</summary>
public sealed record AccountOverview(AccessContext Access, int MaxChildProfiles, int ChildProfileCount, SubscriptionDto? Subscription);

/// <summary>Rattachement des abonnements achetés dans l'application au compte parent.</summary>
public sealed class SubscriptionService(
    IApplicationDbContext db,
    EntitlementService entitlements,
    TimeProvider timeProvider,
    IOptions<BillingOptions> options,
    IStorePurchaseVerifier? verifier = null)
{
    public async Task<SubscriptionDto> SubmitPurchaseAsync(Guid parentAccountId, SubmitPurchaseRequest request, CancellationToken cancellationToken)
    {
        // Les achats in-app viennent des boutiques ; un abonnement web n'arrive que par le prestataire de paiement (ADR-0023).
        if (!Enum.TryParse<StoreKind>(request.Store, ignoreCase: false, out var store) || !Enum.IsDefined(store) || store == StoreKind.Web)
        {
            throw RequestValidationException.For("store", "Valeurs possibles : AppStore, GooglePlay.");
        }

        if (string.IsNullOrWhiteSpace(request.ProductId) || !options.Value.PremiumProductIds.Contains(request.ProductId, StringComparer.Ordinal))
        {
            throw RequestValidationException.For("productId", "Produit d'abonnement inconnu.");
        }

        if (string.IsNullOrWhiteSpace(request.PurchaseToken) || request.PurchaseToken.Length > 8192)
        {
            throw RequestValidationException.For("purchaseToken", "Jeton d'achat absent ou trop long.");
        }

        if (verifier is null) throw new ServiceUnavailableException("La vérification des achats n'est pas configurée sur ce serveur.");

        var purchase = await verifier.VerifyAsync(store, request.ProductId, request.PurchaseToken, cancellationToken)
            ?? throw RequestValidationException.For("purchaseToken", "Achat non reconnu par la boutique.");
        if (!options.Value.PremiumProductIds.Contains(purchase.ProductId, StringComparer.Ordinal))
        {
            throw RequestValidationException.For("productId", "Le produit acheté n'est pas un abonnement MathQuest.");
        }

        var subscription = await db.Subscriptions.FirstOrDefaultAsync(
            s => s.Store == store && s.OriginalTransactionId == purchase.OriginalTransactionId, cancellationToken);
        if (subscription is null)
        {
            subscription = Subscription.Create(parentAccountId, store, purchase.ProductId, purchase.OriginalTransactionId, purchase.IsSandbox);
            db.Subscriptions.Add(subscription);
        }
        else if (subscription.ParentAccountId != parentAccountId)
        {
            // Un même achat ne peut pas débloquer plusieurs comptes.
            throw new ConflictException("purchase-already-linked", "Cet achat est déjà rattaché à un autre compte MathQuest.");
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        try
        {
            subscription.ApplyVerification(purchase.ProductId, purchase.Status, purchase.ExpiresAtUtc, now);
        }
        catch (DomainException ex)
        {
            throw RequestValidationException.For("purchaseToken", ex.Message);
        }

        await db.SaveChangesAsync(cancellationToken);
        return ToDto(subscription, now);
    }

    public async Task<AccountOverview> GetOverviewAsync(Guid parentAccountId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var access = await entitlements.ResolveAsync(parentAccountId, cancellationToken);
        var subscriptions = await db.Subscriptions.AsNoTracking().Where(s => s.ParentAccountId == parentAccountId).ToListAsync(cancellationToken);
        var current = subscriptions
            .OrderByDescending(s => s.GrantsAccessAt(now))
            .ThenByDescending(s => s.ExpiresAtUtc)
            .FirstOrDefault();
        var children = await db.ChildProfiles.CountAsync(c => c.ParentAccountId == parentAccountId, cancellationToken);
        return new AccountOverview(access, entitlements.MaxChildProfiles(access), children, current is null ? null : ToDto(current, now));
    }

    internal static SubscriptionDto ToDto(Subscription s, DateTime nowUtc) =>
        new(s.Store.ToString(), s.ProductId, s.Status.ToString(), s.ExpiresAtUtc, s.IsSandbox, s.GrantsAccessAt(nowUtc));
}
