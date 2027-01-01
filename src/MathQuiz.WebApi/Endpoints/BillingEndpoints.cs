using System.Net;
using System.Security.Claims;
using System.Text;
using MathQuiz.Application.Accounts;
using MathQuiz.Contracts;
using MathQuiz.Infrastructure.Billing;
using MathQuiz.Infrastructure.Identity;
using MathQuiz.WebApi.Infrastructure;
using Microsoft.AspNetCore.Identity;

namespace MathQuiz.WebApi.Endpoints;

/// <summary>
/// Paiement de l'abonnement sur le site web (ADR-0023) : formules, lancement du paiement chez le prestataire, et
/// notifications signées du prestataire (seule source de vérité de l'abonnement web).
/// </summary>
internal static class BillingEndpoints
{
    private const int MaxNotificationBytes = 64 * 1024;

    public static RouteGroupBuilder MapWebBillingEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/billing/web").WithTags("Paiement sur le site");

        group.MapGet("/plans", (WebBillingService billing) => Results.Ok(billing.GetPlans()))
            .AllowAnonymous()
            .WithName("GetWebPlans").WithSummary("Formules proposées sur le site (vide si le paiement web n'est pas disponible).");

        group.MapPost("/checkout", async (WebCheckoutStartRequest request, ClaimsPrincipal user, UserManager<ParentAccount> users,
                WebBillingService billing, CancellationToken ct) =>
            {
                var account = await users.FindByIdAsync(user.ParentId().ToString());
                if (account is null) return Results.Unauthorized();
                return Results.Ok(await billing.StartCheckoutAsync(account.Id, account.Email!, request, ct));
            })
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicies.Authentication)
            .WithName("StartWebCheckout").WithSummary("Ouvre la page de paiement du prestataire (renonciation au délai de rétractation exigée).");

        group.MapPost("/notifications", async (HttpRequest http, WebBillingService billing, IServiceProvider services, CancellationToken ct) =>
            {
                if (http.ContentLength is > MaxNotificationBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                using var reader = new StreamReader(http.Body, Encoding.UTF8);
                var payload = await reader.ReadToEndAsync(ct);
                if (payload.Length > MaxNotificationBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                var header = services.GetService<IWebPaymentProvider>()?.SignatureHeader;
                var signature = header is null ? null : http.Headers[header].ToString();
                return await billing.HandleNotificationAsync(payload, signature, ct) ? Results.Ok() : Results.BadRequest();
            })
            .AllowAnonymous()
            .WithName("WebBillingNotification").WithSummary("Notification signée du prestataire de paiement (paiement, renouvellement, résiliation).");

        return api;
    }

    /// <summary>
    /// Page de paiement du prestataire simulé (développement uniquement) : « Payer » produit une notification signée,
    /// traitée comme une vraie, puis renvoie vers le site ; « Annuler » renvoie vers la page d'abandon.
    /// </summary>
    public static RouteGroupBuilder MapSimulatedCheckoutEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/billing/web/simulated").WithTags("Paiement sur le site").AllowAnonymous().ExcludeFromDescription();

        group.MapGet("/{sessionId}", (string sessionId, SimulatedWebPaymentProvider provider) =>
        {
            var session = provider.FindSession(sessionId);
            if (session is null) return Results.NotFound();
            var plan = WebUtility.HtmlEncode(session.Plan.Label);
            var price = WebUtility.HtmlEncode(session.Plan.Price);
            var id = WebUtility.HtmlEncode(sessionId);
            var html = $$"""
                <!DOCTYPE html>
                <html lang="fr"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
                <title>Paiement simulé</title><link rel="stylesheet" href="/jeu.css"></head>
                <body><section class="card narrow center">
                <h2>Paiement simulé (développement)</h2>
                <p>MathQuiz sans publicité — formule {{plan}}, {{price}}.</p>
                <p>Aucune carte, aucun paiement réel : cette page remplace celle du prestataire de paiement.</p>
                <form method="post" action="{{SimulatedWebPaymentProvider.CheckoutPath}}{{id}}/pay"><button type="submit">Payer (simulation)</button></form>
                <form method="post" action="{{SimulatedWebPaymentProvider.CheckoutPath}}{{id}}/cancel"><button type="submit" class="ghost">Annuler</button></form>
                </section></body></html>
                """;
            return Results.Content(html, "text/html; charset=utf-8");
        });

        group.MapPost("/{sessionId}/pay", async (string sessionId, SimulatedWebPaymentProvider provider, WebBillingService billing, CancellationToken ct) =>
        {
            if (provider.Pay(sessionId) is not { } paid) return Results.NotFound();
            await billing.HandleNotificationAsync(paid.Payload, paid.Signature, ct);
            return Results.Redirect(paid.SuccessUrl);
        });

        group.MapPost("/{sessionId}/cancel", (string sessionId, SimulatedWebPaymentProvider provider) =>
            provider.Cancel(sessionId) is { } cancelUrl ? Results.Redirect(cancelUrl) : Results.NotFound());

        return api;
    }
}
