using MathQuest.Domain.Common;

namespace MathQuest.Domain.Billing;

/// <summary>
/// Canal ayant encaissé l'abonnement : boutique d'applications, ou paiement en ligne sur le site (prestataire de paiement,
/// ADR-0023). MathQuest ne traite jamais de données bancaires.
/// </summary>
public enum StoreKind
{
    AppStore,
    GooglePlay,

    /// <summary>Paiement sur le site web, encaissé par le prestataire de paiement (page de paiement hébergée).</summary>
    Web,
}

public enum SubscriptionStatus
{
    Active,

    /// <summary>Échec de renouvellement, accès maintenu pendant la période de grâce de la boutique.</summary>
    GracePeriod,

    Expired,

    /// <summary>Remboursé ou révoqué par la boutique.</summary>
    Revoked,
}

/// <summary>
/// Abonnement Premium acheté dans l'application mobile et vérifié côté serveur auprès de la boutique.
/// L'identifiant de transaction d'origine est unique : un achat ne peut être rattaché qu'à un seul compte.
/// </summary>
public sealed class Subscription : Entity
{
    private Subscription()
    {
    }

    public Guid ParentAccountId { get; private set; }

    public StoreKind Store { get; private set; }

    public string ProductId { get; private set; } = string.Empty;

    public string OriginalTransactionId { get; private set; } = string.Empty;

    public SubscriptionStatus Status { get; private set; }

    public DateTime ExpiresAtUtc { get; private set; }

    /// <summary>Achat de test (bac à sable de la boutique ou mode simulé) : jamais compté comme revenu.</summary>
    public bool IsSandbox { get; private set; }

    public DateTime LastVerifiedAtUtc { get; private set; }

    public static Subscription Create(
        Guid parentAccountId, StoreKind store, string productId, string originalTransactionId, bool isSandbox)
    {
        if (parentAccountId == Guid.Empty) throw new DomainException("Abonnement sans compte parent.");
        if (string.IsNullOrWhiteSpace(productId) || productId.Length > 100) throw new DomainException("Produit invalide.");
        if (string.IsNullOrWhiteSpace(originalTransactionId) || originalTransactionId.Length > 200)
        {
            throw new DomainException("Identifiant de transaction invalide.");
        }

        return new Subscription
        {
            ParentAccountId = parentAccountId,
            Store = store,
            ProductId = productId,
            OriginalTransactionId = originalTransactionId,
            IsSandbox = isSandbox,
        };
    }

    /// <summary>Applique l'état renvoyé par la boutique lors de la dernière vérification.</summary>
    public void ApplyVerification(string productId, SubscriptionStatus status, DateTime expiresAtUtc, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(productId) || productId.Length > 100) throw new DomainException("Produit invalide.");
        ProductId = productId;
        Status = status;
        ExpiresAtUtc = expiresAtUtc;
        LastVerifiedAtUtc = nowUtc;
    }

    /// <summary>Donne accès au contenu Premium à l'instant donné.</summary>
    public bool GrantsAccessAt(DateTime nowUtc) =>
        Status is SubscriptionStatus.Active or SubscriptionStatus.GracePeriod && ExpiresAtUtc > nowUtc;
}
