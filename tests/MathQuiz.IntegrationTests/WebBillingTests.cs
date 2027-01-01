using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using MathQuiz.Contracts;
using MathQuiz.Infrastructure.Billing;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace MathQuiz.IntegrationTests;

/// <summary>Abonnement payé sur le site web, avec le prestataire de paiement simulé (ADR-0023).</summary>
public sealed class WebBillingTests(AccountsApiFactory factory) : IClassFixture<AccountsApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Plans_AreListed_WithTheirPrices()
    {
        var plans = await factory.CreateClient().GetFromJsonAsync<List<WebPlanDto>>("/api/v1/billing/web/plans", Json);
        Assert.Equal(
            [new WebPlanDto("solo", "Solo", "3 € / mois", 1), new WebPlanDto("family", "Famille", "4,99 € / mois", 10)], plans!);
    }

    [Fact]
    public async Task Checkout_RequiresTheWithdrawalWaiver_ThenPaymentActivatesThePlan()
    {
        var (client, _) = await factory.CreateParentAsync();

        var refused = await client.PostAsJsonAsync("/api/v1/billing/web/checkout", new WebCheckoutStartRequest("solo", false));
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync("/api/v1/billing/web/checkout", new WebCheckoutStartRequest("lifetime", true))).StatusCode);

        var checkout = await StartCheckoutAsync(client, "solo");
        Assert.StartsWith("http://localhost/api/v1/billing/web/simulated/", checkout.Url, StringComparison.Ordinal);
        var consents = await client.GetFromJsonAsync<List<ConsentDto>>("/api/v1/account/consents", Json);
        Assert.Contains(consents!, c => c.Type == "ImmediateAccessWaiver" && c.WithdrawnAtUtc is null);

        // Page du prestataire (simulée), puis paiement : retour vers le site, abonnement actif.
        var page = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var path = new Uri(checkout.Url).PathAndQuery;
        Assert.Contains("Payer (simulation)", await page.GetStringAsync(path), StringComparison.Ordinal);
        var paid = await page.PostAsync(new Uri($"{path}/pay", UriKind.Relative), null);
        Assert.Equal(HttpStatusCode.Redirect, paid.StatusCode);
        Assert.Equal("http://localhost/jeu.html?abonnement=ok", paid.Headers.Location!.ToString());
        Assert.Equal(HttpStatusCode.NotFound, (await page.PostAsync(new Uri($"{path}/pay", UriKind.Relative), null)).StatusCode);

        var account = await client.GetFromJsonAsync<AccountDto>("/api/v1/account", Json);
        Assert.Equal("Solo", account!.Plan);
        Assert.Equal("Web", account.Subscription!.Store);
        Assert.Equal("mathquiz.solo.web.monthly", account.Subscription.ProductId);
        Assert.True(account.Subscription.IsSandbox);

        // Même formule : pas de deuxième paiement.
        var again = await client.PostAsJsonAsync("/api/v1/billing/web/checkout", new WebCheckoutStartRequest("solo", true));
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        // Passage à Famille : l'abonnement en cours est modifié, il n'y en a jamais deux.
        var upgrade = await StartCheckoutAsync(client, "family");
        await page.PostAsync(new Uri($"{new Uri(upgrade.Url).PathAndQuery}/pay", UriKind.Relative), null);
        Assert.Equal("Family", (await client.GetFromJsonAsync<AccountDto>("/api/v1/account", Json))!.Plan);
        var export = await client.GetFromJsonAsync<AccountExportDto>("/api/v1/account/export", Json);
        Assert.Equal("mathquiz.family.web.monthly", Assert.Single(export!.Family.Subscriptions).ProductId);
        var downgrade = await client.PostAsJsonAsync("/api/v1/billing/web/checkout", new WebCheckoutStartRequest("solo", true));
        Assert.Equal(HttpStatusCode.Conflict, downgrade.StatusCode);
    }

    [Fact]
    public async Task Upgrade_OfAStoreSubscription_IsSentBackToTheStore()
    {
        var (client, _) = await factory.CreateParentAsync();
        await client.PostAsJsonAsync("/api/v1/subscription/purchases",
            new SubmitPurchaseRequest("GooglePlay", "mathquiz.solo.monthly", $"sim:{Guid.NewGuid():N}:30"));
        var response = await client.PostAsJsonAsync("/api/v1/billing/web/checkout", new WebCheckoutStartRequest("family", true));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("change-plan-in-store", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Notifications_AreVerified_AndCanEndTheSubscription()
    {
        var (client, _) = await factory.CreateParentAsync();
        var (other, _) = await factory.CreateParentAsync();
        var checkout = await StartCheckoutAsync(client, "family");
        var page = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await page.PostAsync(new Uri($"{new Uri(checkout.Url).PathAndQuery}/pay", UriKind.Relative), null);
        var subscriptionId = $"simweb_{new Uri(checkout.Url).Segments[^1]}";
        var parentId = await ParentIdAsync(client);
        var otherId = await ParentIdAsync(other);

        // Signature absente ou fausse : refusée, rien ne change.
        var forged = Notification(parentId, subscriptionId, "Expired");
        Assert.Equal(HttpStatusCode.BadRequest, (await PostNotificationAsync(forged, "00")).StatusCode);
        Assert.Equal("Family", (await client.GetFromJsonAsync<AccountDto>("/api/v1/account", Json))!.Plan);

        // Un abonnement ne change jamais de compte, même avec une notification signée.
        var steal = Notification(otherId, subscriptionId, "Active");
        Assert.Equal(HttpStatusCode.OK, (await PostNotificationAsync(steal, Sign(steal))).StatusCode);
        Assert.Equal("Free", (await other.GetFromJsonAsync<AccountDto>("/api/v1/account", Json))!.Plan);

        // Résiliation (ou impayé) notifiée par le prestataire : retour à l'offre gratuite.
        var ended = Notification(parentId, subscriptionId, "Expired");
        Assert.Equal(HttpStatusCode.OK, (await PostNotificationAsync(ended, Sign(ended))).StatusCode);
        var account = await client.GetFromJsonAsync<AccountDto>("/api/v1/account", Json);
        Assert.Equal("Free", account!.Plan);
        Assert.Equal("Expired", account.Subscription!.Status);
    }

    [Fact]
    public async Task StorePurchases_CannotClaimTheWebChannel()
    {
        var (client, _) = await factory.CreateParentAsync();
        var response = await client.PostAsJsonAsync("/api/v1/subscription/purchases",
            new SubmitPurchaseRequest("Web", "mathquiz.family.monthly", $"sim:{Guid.NewGuid():N}:30"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static async Task<WebCheckoutDto> StartCheckoutAsync(HttpClient client, string plan)
    {
        var response = await client.PostAsJsonAsync("/api/v1/billing/web/checkout", new WebCheckoutStartRequest(plan, true));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<WebCheckoutDto>(Json))!;
    }

    private async Task<Guid> ParentIdAsync(HttpClient client)
    {
        // Le profil enfant porte l'identifiant du compte parent : c'est le moyen le plus simple de le lire ici.
        var response = await client.PostAsJsonAsync("/api/v1/children", new ChildProfileRequest("Léa", "CE2", "renard"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var child = (await response.Content.ReadFromJsonAsync<ChildProfileDto>(Json))!;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MathQuiz.Infrastructure.Persistence.MathQuizDbContext>();
        return db.ChildProfiles.Single(c => c.Id == child.Id).ParentAccountId;
    }

    private static string Notification(Guid parentId, string subscriptionId, string status) => JsonSerializer.Serialize(
        new SimulatedWebPaymentProvider.Notification("subscription.updated", parentId, subscriptionId, "mathquiz.family.web.monthly", status,
            DateTime.UtcNow.AddDays(status == "Active" ? 30 : -1)), Json);

    private string Sign(string payload) => factory.Services.GetRequiredService<SimulatedWebPaymentProvider>().Sign(payload);

    private async Task<HttpResponseMessage> PostNotificationAsync(string payload, string signature)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/billing/web/notifications")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add(SimulatedWebPaymentProvider.SignatureHeaderName, signature);
        return await factory.CreateClient().SendAsync(request);
    }
}
