using MathQuest.Application.Common;
using MathQuest.Contracts;
using MathQuest.Domain.Accounts;
using MathQuest.Domain.Billing;
using MathQuest.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MathQuest.Application.Accounts;

/// <summary>Paiement de l'abonnement sur le site web (ADR-0023).</summary>
public sealed class WebBillingOptions
{
    public const string SectionName = "Billing:Web";

    /// <summary>
    /// Prestataire : « None » (paiement web désactivé) ou « Simulated » (développement et tests uniquement, interdit en
    /// production). Le prestataire réel (Stripe) sera branché avec ses clés de test.
    /// </summary>
    public string Provider { get; set; } = "None";

    /// <summary>Adresse publique du site, pour les pages de retour après paiement (ex. https://mathquest.fr).</summary>
    public string? PublicBaseUrl { get; set; }

    /// <summary>Formules proposées sur le site ; les prix sont fixés chez le prestataire, jamais dans le code.</summary>
    public List<WebPlanOptions> Plans { get; set; } = [];
}

public sealed class WebPlanOptions
{
    /// <summary>Code de la formule côté site (« monthly », « yearly »).</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>Libellé affiché (« Mensuel »).</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>Identifiant produit MathQuest enregistré sur l'abonnement.</summary>
    public string ProductId { get; set; } = string.Empty;

    /// <summary>Identifiant du prix chez le prestataire (ex. price_… pour Stripe).</summary>
    public string? ProviderPriceId { get; set; }
}

/// <summary>Demande de page de paiement hébergée chez le prestataire.</summary>
public sealed record WebCheckoutRequest(Guid ParentAccountId, string Email, WebPlanOptions Plan, string SuccessUrl, string CancelUrl);

/// <summary>Événement de paiement confirmé par le prestataire (signature vérifiée).</summary>
public sealed record WebBillingEvent(
    Guid ParentAccountId, string ProviderSubscriptionId, string ProductId, SubscriptionStatus Status, DateTime ExpiresAtUtc, bool IsSandbox);

/// <summary>
/// Prestataire de paiement web : page de paiement hébergée (la carte bancaire ne passe jamais par MathQuest) et
/// notifications serveur signées. Implémentations : simulée (développement), Stripe (à brancher avec ses clés).
/// </summary>
public interface IWebPaymentProvider
{
    /// <summary>En-tête HTTP qui porte la signature des notifications du prestataire.</summary>
    string SignatureHeader { get; }

    /// <summary>Crée la page de paiement et renvoie son adresse.</summary>
    Task<string> CreateCheckoutAsync(WebCheckoutRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Vérifie la signature d'une notification (<paramref name="signatureValid"/>) et la traduit ; null pour une
    /// notification sans effet sur l'abonnement (ou à la signature invalide).
    /// </summary>
    WebBillingEvent? ParseNotification(string payload, string? signature, out bool signatureValid);
}

/// <summary>
/// Abonnement payé sur le site : lancement du paiement (renonciation au délai de rétractation tracée) et prise en compte
/// des notifications du prestataire, seule source de vérité de l'abonnement web.
/// </summary>
public sealed partial class WebBillingService(
    IApplicationDbContext db,
    EntitlementService entitlements,
    TimeProvider timeProvider,
    IOptions<WebBillingOptions> options,
    IOptions<LegalOptions> legal,
    ILogger<WebBillingService> logger,
    IWebPaymentProvider? provider = null)
{
    public IReadOnlyList<WebPlanDto> GetPlans() =>
        provider is null ? [] : options.Value.Plans.Select(p => new WebPlanDto(p.Code, p.Label)).ToList();

    /// <summary>
    /// Ouvre une page de paiement pour une formule. Le parent doit demander l'accès immédiat et renoncer au délai de
    /// rétractation (contenu numérique fourni tout de suite) : cette renonciation est enregistrée comme un consentement.
    /// </summary>
    public async Task<WebCheckoutDto> StartCheckoutAsync(Guid parentAccountId, string email, WebCheckoutStartRequest request, CancellationToken cancellationToken)
    {
        if (provider is null) throw new ServiceUnavailableException("Le paiement sur le site n'est pas disponible sur ce serveur.");
        var plan = options.Value.Plans.FirstOrDefault(p => string.Equals(p.Code, request.Plan, StringComparison.Ordinal))
            ?? throw RequestValidationException.For("plan", "Formule inconnue.");
        if (!request.AcceptImmediateAccess)
        {
            throw RequestValidationException.For("acceptImmediateAccess",
                "Pour un accès immédiat, il faut le demander et renoncer au délai de rétractation de 14 jours.");
        }

        if ((await entitlements.ResolveAsync(parentAccountId, cancellationToken)).HasPremium)
        {
            throw new ConflictException("already-premium", "Ce compte a déjà un abonnement Premium actif.");
        }

        var baseUrl = (options.Value.PublicBaseUrl ?? string.Empty).TrimEnd('/');
        if (baseUrl.Length == 0) throw new ServiceUnavailableException("L'adresse publique du site (Billing:Web:PublicBaseUrl) n'est pas configurée.");

        db.Consents.Add(ConsentRecord.Give(parentAccountId, ConsentType.ImmediateAccessWaiver, legal.Value.CurrentDocumentsVersion, Now()));
        await db.SaveChangesAsync(cancellationToken);

        var url = await provider.CreateCheckoutAsync(
            new WebCheckoutRequest(parentAccountId, email, plan, $"{baseUrl}/jeu.html?abonnement=ok", $"{baseUrl}/jeu.html?abonnement=annule"),
            cancellationToken);
        return new WebCheckoutDto(url);
    }

    /// <summary>
    /// Notification du prestataire (paiement, renouvellement, impayé, résiliation). Idempotente : l'abonnement est créé
    /// ou mis à jour d'après l'état transmis. Un abonnement déjà rattaché à un autre compte n'est jamais déplacé.
    /// </summary>
    /// <returns>false si la signature est invalide (aucune modification).</returns>
    public async Task<bool> HandleNotificationAsync(string payload, string? signature, CancellationToken cancellationToken)
    {
        if (provider is null) throw new ServiceUnavailableException("Le paiement sur le site n'est pas disponible sur ce serveur.");
        var notification = provider.ParseNotification(payload, signature, out var signatureValid);
        if (!signatureValid) return false;
        if (notification is null) return true;

        if (!options.Value.Plans.Any(p => string.Equals(p.ProductId, notification.ProductId, StringComparison.Ordinal)))
        {
            LogUnknownProduct(logger, notification.ProductId);
            return true;
        }

        // Tout compte parent a ses consentements d'inscription : c'est le moyen de vérifier qu'il existe encore.
        if (!await db.Consents.AnyAsync(c => c.ParentAccountId == notification.ParentAccountId, cancellationToken))
        {
            LogUnknownAccount(logger);
            return true;
        }

        var subscription = await db.Subscriptions.FirstOrDefaultAsync(
            s => s.Store == StoreKind.Web && s.OriginalTransactionId == notification.ProviderSubscriptionId, cancellationToken);
        if (subscription is null)
        {
            subscription = Subscription.Create(
                notification.ParentAccountId, StoreKind.Web, notification.ProductId, notification.ProviderSubscriptionId, notification.IsSandbox);
            db.Subscriptions.Add(subscription);
        }
        else if (subscription.ParentAccountId != notification.ParentAccountId)
        {
            LogForeignSubscription(logger);
            return true;
        }

        try
        {
            subscription.ApplyVerification(notification.ProductId, notification.Status, notification.ExpiresAtUtc, Now());
        }
        catch (DomainException)
        {
            LogInvalidNotification(logger);
            return true;
        }

        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private DateTime Now() => timeProvider.GetUtcNow().UtcDateTime;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Notification de paiement web ignorée : produit {ProductId} inconnu.")]
    private static partial void LogUnknownProduct(ILogger logger, string productId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Notification de paiement web ignorée : compte parent introuvable.")]
    private static partial void LogUnknownAccount(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Notification de paiement web ignorée : abonnement rattaché à un autre compte.")]
    private static partial void LogForeignSubscription(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Notification de paiement web ignorée : valeurs invalides.")]
    private static partial void LogInvalidNotification(ILogger logger);
}
