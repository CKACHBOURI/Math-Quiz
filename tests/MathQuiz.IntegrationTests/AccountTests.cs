using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using MathQuiz.Contracts;
using MathQuiz.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MathQuiz.IntegrationTests;

/// <summary>Compte parent : inscription, consentements, confirmation d'e-mail, jetons, mot de passe, RGPD.</summary>
public sealed partial class AccountTests(AccountsApiFactory factory) : IClassFixture<AccountsApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _anonymous = factory.CreateClient();

    [Theory]
    [InlineData(false, true, true, true, "2026-12", "acceptTermsOfService")]
    [InlineData(true, false, true, true, "2026-12", "acceptPrivacyPolicy")]
    [InlineData(true, true, false, true, "2026-12", "consentChildDataProcessing")]
    [InlineData(true, true, true, false, "2026-12", "confirmParentalAuthority")]
    [InlineData(true, true, true, true, "2020-01", "documentsVersion")]
    public async Task Register_WithoutEveryConsent_IsRejected(bool terms, bool privacy, bool childData, bool parental, string version, string field)
    {
        var email = AccountsApiFactory.NewEmail();
        var response = await _anonymous.PostAsJsonAsync("/api/v1/account/register",
            new RegisterRequest(email, AccountsApiFactory.Password, terms, privacy, childData, parental, version));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(field, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Empty(factory.MailsTo(email));
    }

    [Theory]
    [InlineData("court1")]
    [InlineData("sanschiffres")]
    public async Task Register_WeakPassword_IsRejected(string password)
    {
        var response = await _anonymous.PostAsJsonAsync("/api/v1/account/register", AccountsApiFactory.Registration(AccountsApiFactory.NewEmail(), password));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("password", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Register_ExistingEmail_GivesSameAnswerWithoutRevealingTheAccount()
    {
        var email = AccountsApiFactory.NewEmail();
        var first = await _anonymous.PostAsJsonAsync("/api/v1/account/register", AccountsApiFactory.Registration(email));
        var second = await _anonymous.PostAsJsonAsync("/api/v1/account/register", AccountsApiFactory.Registration(email, "autremotdepasse9"));

        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, second.StatusCode);
        Assert.Equal(await first.Content.ReadAsStringAsync(), await second.Content.ReadAsStringAsync());
        Assert.Single(factory.MailsTo(email));
    }

    [Fact]
    public async Task Login_BeforeEmailConfirmation_IsRefused()
    {
        var email = AccountsApiFactory.NewEmail();
        await _anonymous.PostAsJsonAsync("/api/v1/account/register", AccountsApiFactory.Registration(email));

        var response = await _anonymous.PostAsJsonAsync("/api/v1/account/login", new LoginRequest(email, AccountsApiFactory.Password));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("email-not-confirmed", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConfirmEmail_WithForgedCode_Fails()
    {
        var response = await _anonymous.GetAsync($"/api/v1/account/confirm-email?userId={Guid.NewGuid()}&code=abc");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task NewAccount_IsFreeWithFourTracedConsents()
    {
        var (client, tokens) = await factory.CreateParentAsync();
        Assert.Equal("Bearer", tokens.TokenType);
        Assert.False(string.IsNullOrEmpty(tokens.RefreshToken));

        var account = await client.GetFromJsonAsync<AccountDto>("/api/v1/account", Json);
        Assert.True(account!.EmailConfirmed);
        Assert.Equal("Free", account.Plan);
        Assert.Equal(1, account.MaxChildProfiles);
        Assert.Null(account.Subscription);

        var consents = await client.GetFromJsonAsync<List<ConsentDto>>("/api/v1/account/consents", Json);
        Assert.Equal(new[] { "ChildDataProcessing", "ParentalAuthority", "PrivacyPolicy", "TermsOfService" }, consents!.Select(c => c.Type).Order(StringComparer.Ordinal));
        Assert.Equal(4, consents!.Count);
        Assert.All(consents, c => Assert.Equal(AccountsApiFactory.DocumentsVersion, c.DocumentVersion));
        Assert.All(consents, c => Assert.Null(c.WithdrawnAtUtc));
    }

    [Fact]
    public async Task ProtectedEndpoints_RequireAToken()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _anonymous.GetAsync("/api/v1/account")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _anonymous.GetAsync("/api/v1/children")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _anonymous.GetAsync("/api/v1/subscription")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.Authenticated("jeton-forge").GetAsync("/api/v1/account")).StatusCode);
    }

    [Fact]
    public async Task Login_IsLockedAfterFiveFailures_WithTheSameAnswer()
    {
        var email = AccountsApiFactory.NewEmail();
        await factory.CreateParentAsync(email);

        for (var i = 0; i < 5; i++)
        {
            var failed = await _anonymous.PostAsJsonAsync("/api/v1/account/login", new LoginRequest(email, "mauvais-mot-de-passe1"));
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        // Le bon mot de passe est refusé pendant le verrouillage, avec la même réponse qu'un mot de passe faux.
        var locked = await _anonymous.PostAsJsonAsync("/api/v1/account/login", new LoginRequest(email, AccountsApiFactory.Password));
        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
        var unknown = await _anonymous.PostAsJsonAsync("/api/v1/account/login", new LoginRequest(AccountsApiFactory.NewEmail(), AccountsApiFactory.Password));
        Assert.Equal(await TitleAsync(unknown), await TitleAsync(locked));
    }

    [Fact]
    public async Task RefreshToken_Works_UntilThePasswordChanges()
    {
        var (client, tokens) = await factory.CreateParentAsync();

        var refreshed = await _anonymous.PostAsJsonAsync("/api/v1/account/refresh", new RefreshRequest(tokens.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        var newTokens = (await refreshed.Content.ReadFromJsonAsync<AccessTokenDto>(Json))!;
        Assert.Equal(HttpStatusCode.OK, (await factory.Authenticated(newTokens.AccessToken).GetAsync("/api/v1/account")).StatusCode);

        var change = await client.PostAsJsonAsync("/api/v1/account/change-password", new ChangePasswordRequest(AccountsApiFactory.Password, "nouveaumotdepasse7"));
        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);

        var afterChange = await _anonymous.PostAsJsonAsync("/api/v1/account/refresh", new RefreshRequest(newTokens.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, afterChange.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _anonymous.PostAsJsonAsync("/api/v1/account/refresh", new RefreshRequest("forge"))).StatusCode);
    }

    [Fact]
    public async Task ForgotPassword_SendsACode_ThatResetsThePassword()
    {
        var email = AccountsApiFactory.NewEmail();
        await factory.CreateParentAsync(email);

        Assert.Equal(HttpStatusCode.Accepted, (await _anonymous.PostAsJsonAsync("/api/v1/account/forgot-password", new EmailRequest(email))).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await _anonymous.PostAsJsonAsync("/api/v1/account/forgot-password", new EmailRequest(AccountsApiFactory.NewEmail()))).StatusCode);

        var mail = factory.MailsTo(email)[^1];
        var code = ResetCodeRegex().Match(mail).Groups["code"].Value;
        Assert.NotEmpty(code);

        var wrong = await _anonymous.PostAsJsonAsync("/api/v1/account/reset-password", new ResetPasswordRequest(email, "AAAA", "nouveaumotdepasse7"));
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        var reset = await _anonymous.PostAsJsonAsync("/api/v1/account/reset-password", new ResetPasswordRequest(email, code, "nouveaumotdepasse7"));
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);

        await AccountsApiFactory.LoginAsync(_anonymous, email, "nouveaumotdepasse7");
        var old = await _anonymous.PostAsJsonAsync("/api/v1/account/login", new LoginRequest(email, AccountsApiFactory.Password));
        Assert.Equal(HttpStatusCode.Unauthorized, old.StatusCode);
    }

    [Fact]
    public async Task Export_ContainsEveryPersonalData()
    {
        var email = AccountsApiFactory.NewEmail();
        var (client, _) = await factory.CreateParentAsync(email);
        var child = await CreateChildAsync(client, "Léa", "CE2");
        await client.PostAsJsonAsync($"/api/v1/children/{child.Id}/answers", new ValidateAnswerRequest("CE2-FIX-001", "0"));

        var response = await client.GetAsync("/api/v1/account/export");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("attachment", response.Content.Headers.ContentDisposition?.ToString() ?? response.Headers.GetValues("Content-Disposition").Single(), StringComparison.Ordinal);
        var export = (await response.Content.ReadFromJsonAsync<AccountExportDto>(Json))!;
        Assert.Equal(email, export.Email);
        Assert.Equal(4, export.Family.Consents.Count);
        var exportedChild = Assert.Single(export.Family.Children);
        Assert.Equal("Léa", exportedChild.Profile.DisplayName);
        Assert.Single(exportedChild.Attempts);
    }

    [Fact]
    public async Task WithdrawingChildDataConsent_DeletesChildren_AndBlocksNewProfiles()
    {
        var (client, _) = await factory.CreateParentAsync();
        await CreateChildAsync(client, "Tom", "CP");

        var withdraw = await client.DeleteAsync("/api/v1/account/consents/child-data");
        Assert.Equal(HttpStatusCode.OK, withdraw.StatusCode);
        Assert.Contains("\"deletedChildProfiles\":1", await withdraw.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Empty((await client.GetFromJsonAsync<List<ChildProfileDto>>("/api/v1/children", Json))!);

        var blocked = await client.PostAsJsonAsync("/api/v1/children", new ChildProfileRequest("Tom", "CP", "fox-1"));
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Contains("child-data-consent-required", await blocked.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var consents = await client.GetFromJsonAsync<List<ConsentDto>>("/api/v1/account/consents", Json);
        Assert.Contains(consents!, c => c.Type == "ChildDataProcessing" && c.WithdrawnAtUtc != null);

        var again = await client.PostAsJsonAsync("/api/v1/account/consents/child-data", new { DocumentsVersion = AccountsApiFactory.DocumentsVersion });
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/v1/children", new ChildProfileRequest("Tom", "CP", "fox-1"))).StatusCode);
    }

    [Fact]
    public async Task DeleteAccount_RequiresThePassword_AndErasesEverything()
    {
        var email = AccountsApiFactory.NewEmail();
        var (client, _) = await factory.CreateParentAsync(email);
        var child = await CreateChildAsync(client, "Zoé", "6E");
        await client.PostAsJsonAsync($"/api/v1/children/{child.Id}/answers", new ValidateAnswerRequest("6E-FIX-001", "0"));

        var wrong = await client.PostAsJsonAsync("/api/v1/account/delete", new DeleteAccountRequest("mauvais"));
        Assert.Equal(HttpStatusCode.Forbidden, wrong.StatusCode);
        var deleted = await client.PostAsJsonAsync("/api/v1/account/delete", new DeleteAccountRequest(AccountsApiFactory.Password));
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        var login = await _anonymous.PostAsJsonAsync("/api/v1/account/login", new LoginRequest(email, AccountsApiFactory.Password));
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MathQuizDbContext>();
        Assert.False(await db.ChildProfiles.AnyAsync(c => c.Id == child.Id));
        Assert.False(await db.ExerciseAttempts.AnyAsync(a => a.ChildProfileId == child.Id));
        Assert.False(await db.SkillProgress.AnyAsync(s => s.ChildProfileId == child.Id));
        Assert.False(await db.Users.AnyAsync(u => u.Email == email));
    }

    [Fact]
    public void ProductionGuards_RejectDevelopmentSettings()
    {
        var unsafeConfig = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Email:Mode"] = "PickupDirectory",
            ["Billing:Verifier"] = "Simulated",
            ["Billing:Web:Provider"] = "Simulated",
            ["DevTools:Enabled"] = "true",
            ["Accounts:RequireConfirmedEmail"] = "false",
            ["Content:IncludeUnpublished"] = "true",
        }).Build();
        var error = Assert.Throws<InvalidOperationException>(() => ProductionGuards.Check(unsafeConfig));
        Assert.Contains("Simulated", error.Message, StringComparison.Ordinal);
        Assert.Contains("KeysPath", error.Message, StringComparison.Ordinal);
        Assert.Contains("Billing:Web:Provider", error.Message, StringComparison.Ordinal);
        Assert.Contains("DevTools:Enabled", error.Message, StringComparison.Ordinal);

        var safeConfig = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Email:Mode"] = "Smtp",
            ["Billing:Verifier"] = "None",
            ["DataProtection:KeysPath"] = "/keys",
        }).Build();
        ProductionGuards.Check(safeConfig);
    }

    private static async Task<string?> TitleAsync(HttpResponseMessage response) =>
        JsonElement.Parse(await response.Content.ReadAsStringAsync()).GetProperty("title").GetString();

    internal static async Task<ChildProfileDto> CreateChildAsync(HttpClient client, string name, string level)
    {
        var response = await client.PostAsJsonAsync("/api/v1/children", new ChildProfileRequest(name, level, "fox-1"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ChildProfileDto>(Json))!;
    }

    [GeneratedRegex(@"\(valable 2 heures\) :\r?\n(?<code>[A-Za-z0-9_\-]+)")]
    private static partial Regex ResetCodeRegex();
}
