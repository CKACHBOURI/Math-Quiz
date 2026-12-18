using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MathQuest.Application.Accounts;
using MathQuest.Domain.Billing;

namespace MathQuest.Infrastructure.Billing;

/// <summary>
/// Prestataire de paiement web simulé (développement et tests automatisés, ADR-0023) : aucune banque, aucun paiement.
/// La « page de paiement » est servie par l'API (<c>/api/v1/billing/web/simulated/{session}</c>) ; payer y produit une
/// notification signée (HMAC-SHA256, secret tiré au démarrage), traitée exactement comme celle d'un vrai prestataire.
/// Tous les abonnements sont marqués « sandbox ». Son utilisation est refusée au démarrage en environnement Production.
/// </summary>
public sealed class SimulatedWebPaymentProvider(TimeProvider timeProvider) : IWebPaymentProvider
{
    public const string SignatureHeaderName = "X-Simulated-Signature";
    public const string CheckoutPath = "/api/v1/billing/web/simulated/";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly byte[] _secret = RandomNumberGenerator.GetBytes(32);
    private readonly ConcurrentDictionary<string, PendingCheckout> _sessions = new(StringComparer.Ordinal);

    /// <summary>Session de paiement en attente (une heure au plus).</summary>
    public sealed record PendingCheckout(Guid ParentAccountId, WebPlanOptions Plan, string SuccessUrl, string CancelUrl, DateTime ExpiresAtUtc);

    /// <summary>Notification au format du prestataire simulé.</summary>
    public sealed record Notification(string Type, Guid ParentAccountId, string SubscriptionId, string ProductId, string Status, DateTime ExpiresAtUtc);

    public Task<string> CreateCheckoutAsync(WebCheckoutRequest request, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        foreach (var expired in _sessions.Where(s => s.Value.ExpiresAtUtc <= now).Select(s => s.Key).ToList()) _sessions.TryRemove(expired, out _);

        var sessionId = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        _sessions[sessionId] = new PendingCheckout(request.ParentAccountId, request.Plan, request.SuccessUrl, request.CancelUrl, now.AddHours(1));
        var origin = new Uri(request.SuccessUrl).GetLeftPart(UriPartial.Authority);
        return Task.FromResult($"{origin}{CheckoutPath}{sessionId}");
    }

    public PendingCheckout? FindSession(string sessionId) =>
        _sessions.TryGetValue(sessionId, out var session) && session.ExpiresAtUtc > timeProvider.GetUtcNow().UtcDateTime ? session : null;

    /// <summary>Paiement simulé : la session est consommée et la notification signée correspondante est renvoyée.</summary>
    public (string Payload, string Signature, string SuccessUrl)? Pay(string sessionId)
    {
        if (FindSession(sessionId) is null || !_sessions.TryRemove(sessionId, out var session)) return null;
        var days = string.Equals(session.Plan.Code, "yearly", StringComparison.Ordinal) ? 365 : 30;
        var notification = new Notification(
            "subscription.updated", session.ParentAccountId, $"simweb_{sessionId}", session.Plan.ProductId,
            nameof(SubscriptionStatus.Active), timeProvider.GetUtcNow().UtcDateTime.AddDays(days));
        var payload = JsonSerializer.Serialize(notification, Json);
        return (payload, Sign(payload), session.SuccessUrl);
    }

    /// <summary>Abandon du paiement : la session est supprimée et l'adresse de retour « annulé » renvoyée.</summary>
    public string? Cancel(string sessionId) => _sessions.TryRemove(sessionId, out var session) ? session.CancelUrl : null;

    /// <summary>Signature d'une notification (exposée pour les tests et la page de paiement simulée).</summary>
    public string Sign(string payload) =>
        Convert.ToHexString(HMACSHA256.HashData(_secret, Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();

    public WebBillingEvent? ParseNotification(string payload, string? signature, out bool signatureValid)
    {
        signatureValid = !string.IsNullOrEmpty(signature)
            && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Sign(payload)), Encoding.ASCII.GetBytes(signature.Trim().ToLowerInvariant()));
        if (!signatureValid) return null;

        Notification? notification;
        try
        {
            notification = JsonSerializer.Deserialize<Notification>(payload, Json);
        }
        catch (JsonException)
        {
            return null;
        }

        if (notification is null || notification.Type != "subscription.updated"
            || !Enum.TryParse<SubscriptionStatus>(notification.Status, ignoreCase: false, out var status) || !Enum.IsDefined(status))
        {
            return null;
        }

        return new WebBillingEvent(
            notification.ParentAccountId, notification.SubscriptionId, notification.ProductId, status,
            DateTime.SpecifyKind(notification.ExpiresAtUtc, DateTimeKind.Utc), IsSandbox: true);
    }

    public string SignatureHeader => SignatureHeaderName;

    /// <summary>Texte de durée pour la page simulée (« 30 jours »).</summary>
    public static string DurationLabel(WebPlanOptions plan) =>
        string.Equals(plan.Code, "yearly", StringComparison.Ordinal) ? "365 jours" : "30 jours";
}
