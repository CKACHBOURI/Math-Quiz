using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using MathQuest.Contracts;
using Microsoft.AspNetCore.Hosting;

namespace MathQuest.IntegrationTests;

/// <summary>
/// API avec comptes : e-mails écrits dans un dossier temporaire (lus par les tests pour confirmer l'adresse),
/// vérificateur d'achats simulé, confirmation d'e-mail obligatoire comme en production.
/// </summary>
public sealed partial class AccountsApiFactory : MathQuestApiFactory
{
    public const string DocumentsVersion = "2026-12";
    public const string Password = "motdepasse42";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string MailDirectory { get; } = Path.Combine(Path.GetTempPath(), $"mq-mail-{Guid.NewGuid():N}");

    protected override void ConfigureSettings(IWebHostBuilder builder)
    {
        builder.UseSetting("Email:Mode", "PickupDirectory");
        builder.UseSetting("Email:PickupDirectory", MailDirectory);
        builder.UseSetting("Email:PublicBaseUrl", "http://localhost");
        builder.UseSetting("Billing:Verifier", "Simulated");
        builder.UseSetting("Billing:Web:Provider", "Simulated");
        builder.UseSetting("Billing:Web:PublicBaseUrl", "http://localhost");
        builder.UseSetting("Accounts:RequireConfirmedEmail", "true");
    }

    public static string NewEmail() => $"parent-{Guid.NewGuid():N}@example.test";

    public static RegisterRequest Registration(string email, string password = Password) =>
        new(email, password, true, true, true, true, DocumentsVersion);

    /// <summary>Contenu des e-mails envoyés à une adresse, du plus ancien au plus récent.</summary>
    public IReadOnlyList<string> MailsTo(string email) =>
        Directory.Exists(MailDirectory)
            ? Directory.GetFiles(MailDirectory, "*.eml").Order(StringComparer.Ordinal)
                .Select(File.ReadAllText)
                .Where(m => m.Contains($"To: {email}\n", StringComparison.Ordinal))
                .ToList()
            : [];

    /// <summary>Inscrit un parent, confirme son adresse via le lien reçu et le connecte.</summary>
    public async Task<(HttpClient Client, AccessTokenDto Tokens)> CreateParentAsync(string? email = null)
    {
        email ??= NewEmail();
        var anonymous = CreateClient();
        var register = await anonymous.PostAsJsonAsync("/api/v1/account/register", Registration(email));
        Assert.Equal(HttpStatusCode.Accepted, register.StatusCode);
        await ConfirmEmailAsync(anonymous, email);
        var tokens = await LoginAsync(anonymous, email, Password);
        return (Authenticated(tokens.AccessToken), tokens);
    }

    public async Task ConfirmEmailAsync(HttpClient client, string email)
    {
        var mail = Assert.Single(MailsTo(email));
        var link = ConfirmationLinkRegex().Match(mail);
        Assert.True(link.Success, "Lien de confirmation absent de l'e-mail.");
        var response = await client.GetAsync(new Uri(link.Value).PathAndQuery);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    public static async Task<AccessTokenDto> LoginAsync(HttpClient client, string email, string password)
    {
        var response = await client.PostAsJsonAsync("/api/v1/account/login", new LoginRequest(email, password));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AccessTokenDto>(Json))!;
    }

    public HttpClient Authenticated(string accessToken)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(MailDirectory)) Directory.Delete(MailDirectory, recursive: true);
    }

    [GeneratedRegex(@"http://localhost/api/v1/account/confirm-email\?\S+")]
    private static partial Regex ConfirmationLinkRegex();
}

/// <summary>Réponse de connexion (format du gestionnaire « bearer » d'ASP.NET Core Identity).</summary>
public sealed record AccessTokenDto(string TokenType, string AccessToken, long ExpiresIn, string RefreshToken);
