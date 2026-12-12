using System.Globalization;
using MathQuest.Application.Accounts;
using MathQuest.Domain.Billing;

namespace MathQuest.Infrastructure.Billing;

/// <summary>
/// Vérificateur simulé pour le développement et les tests automatisés : aucun appel aux boutiques, aucun paiement.
/// Jetons acceptés : « sim:{transaction}:{jours} » (abonnement actif pendant ce nombre de jours, 1 à 400)
/// et « sim:{transaction}:expired » (abonnement expiré). Tous les achats sont marqués « sandbox ».
/// Son utilisation est refusée au démarrage en environnement Production.
/// </summary>
public sealed class SimulatedStorePurchaseVerifier(TimeProvider timeProvider) : IStorePurchaseVerifier
{
    public Task<VerifiedPurchase?> VerifyAsync(StoreKind store, string productId, string purchaseToken, CancellationToken cancellationToken)
    {
        var parts = purchaseToken.Split(':');
        if (parts.Length != 3 || parts[0] != "sim" || parts[1].Length is 0 or > 100)
        {
            return Task.FromResult<VerifiedPurchase?>(null);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var transactionId = $"sim-{store}-{parts[1]}";
        if (parts[2] == "expired")
        {
            return Task.FromResult<VerifiedPurchase?>(new VerifiedPurchase(productId, transactionId, SubscriptionStatus.Expired, now.AddDays(-1), IsSandbox: true));
        }

        if (!int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var days) || days is < 1 or > 400)
        {
            return Task.FromResult<VerifiedPurchase?>(null);
        }

        return Task.FromResult<VerifiedPurchase?>(new VerifiedPurchase(productId, transactionId, SubscriptionStatus.Active, now.AddDays(days), IsSandbox: true));
    }
}
