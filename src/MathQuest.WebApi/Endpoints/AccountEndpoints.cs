using System.Security.Claims;
using System.Text;
using MathQuest.Application.Accounts;
using MathQuest.Application.Gaming;
using MathQuest.Contracts;
using MathQuest.Infrastructure.Identity;
using MathQuest.WebApi.Infrastructure;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace MathQuest.WebApi.Endpoints;

internal static class Principal
{
    /// <summary>Identifiant du compte parent authentifié.</summary>
    public static Guid ParentId(this ClaimsPrincipal user) =>
        Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new InvalidOperationException("Utilisateur non authentifié."));

    /// <summary>Identifiant du compte parent si la requête porte un jeton valide, sinon null (accès anonyme).</summary>
    public static Guid? OptionalParentId(this ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true && Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
}

/// <summary>
/// Compte parent : inscription avec consentements, confirmation d'e-mail, connexion par jetons (accès court +
/// renouvellement), mot de passe oublié, export et suppression des données (RGPD).
/// Les réponses ne révèlent jamais si une adresse e-mail possède un compte (pas d'énumération).
/// </summary>
internal static class AccountEndpoints
{
    private const string AcceptedMessage = "Si cette adresse peut être utilisée, un e-mail vient d'y être envoyé.";

    public static RouteGroupBuilder MapAccountEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/account").WithTags("Compte parent");

        group.MapPost("/register", RegisterAsync).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Authentication)
            .WithName("Register").WithSummary("Crée un compte parent (consentements obligatoires) et envoie l'e-mail de confirmation.");
        group.MapGet("/confirm-email", ConfirmEmailAsync).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Authentication)
            .WithName("ConfirmEmail").WithSummary("Lien reçu par e-mail : confirme l'adresse du compte.");
        group.MapPost("/resend-confirmation", ResendConfirmationAsync).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Authentication)
            .WithName("ResendConfirmation").WithSummary("Renvoie l'e-mail de confirmation.");
        group.MapPost("/login", LoginAsync).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Authentication)
            .WithName("Login").WithSummary("Connexion : renvoie un jeton d'accès (court) et un jeton de renouvellement.");
        group.MapPost("/refresh", RefreshAsync).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Authentication)
            .WithName("RefreshToken").WithSummary("Renouvelle les jetons (refusé après un changement de mot de passe).");
        group.MapPost("/forgot-password", ForgotPasswordAsync).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Authentication)
            .WithName("ForgotPassword").WithSummary("Envoie un code de réinitialisation du mot de passe.");
        group.MapPost("/reset-password", ResetPasswordAsync).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Authentication)
            .WithName("ResetPassword").WithSummary("Réinitialise le mot de passe avec le code reçu par e-mail.");

        var secured = group.MapGroup("").RequireAuthorization();
        secured.MapGet("/", GetAccountAsync).WithName("GetAccount").WithSummary("Compte, offre en cours et nombre de profils enfants.");
        secured.MapPost("/change-password", ChangePasswordAsync).RequireRateLimiting(RateLimitPolicies.Authentication)
            .WithName("ChangePassword").WithSummary("Change le mot de passe (invalide les jetons de renouvellement).");
        secured.MapGet("/consents", (ClaimsPrincipal user, FamilyService family, CancellationToken ct) => family.GetConsentsAsync(user.ParentId(), ct))
            .WithName("GetConsents").WithSummary("Historique des consentements.");
        secured.MapPost("/consents/child-data", async (ClaimsPrincipal user, ChildDataConsentRequest request, FamilyService family, CancellationToken ct) =>
            {
                await family.GiveChildDataConsentAsync(user.ParentId(), request.DocumentsVersion, ct);
                return Results.NoContent();
            })
            .WithName("GiveChildDataConsent").WithSummary("Donne à nouveau le consentement au traitement des données des enfants.");
        secured.MapDelete("/consents/child-data", async (ClaimsPrincipal user, FamilyService family, CancellationToken ct) =>
                Results.Ok(new { DeletedChildProfiles = await family.WithdrawChildDataConsentAsync(user.ParentId(), ct) }))
            .WithName("WithdrawChildDataConsent").WithSummary("Retire le consentement : supprime tous les profils enfants et leur progression.");
        secured.MapGet("/export", ExportAsync).WithName("ExportAccountData").WithSummary("Export JSON de toutes les données du compte (RGPD).");
        secured.MapPost("/delete", DeleteAccountAsync).RequireRateLimiting(RateLimitPolicies.Authentication)
            .WithName("DeleteAccount").WithSummary("Supprime définitivement le compte, les profils enfants et leur progression.");

        return api;
    }

    private static async Task<IResult> RegisterAsync(
        RegisterRequest request,
        UserManager<ParentAccount> users,
        FamilyService family,
        IAccountEmailSender emails,
        IOptions<EmailOptions> emailOptions,
        TimeProvider timeProvider,
        CancellationToken ct)
    {
        family.ValidateRegistrationConsents(request);
        var email = (request.Email ?? string.Empty).Trim();
        if (email.Length is 0 or > 256 || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["email"] = ["Adresse e-mail invalide."] });
        }

        // Adresse déjà utilisée : même réponse qu'en cas de succès, pour ne pas révéler l'existence du compte.
        if (await users.FindByEmailAsync(email) is not null) return Results.Accepted(value: new { Message = AcceptedMessage });

        var account = new ParentAccount { UserName = email, Email = email, CreatedAtUtc = timeProvider.GetUtcNow().UtcDateTime };
        var result = await users.CreateAsync(account, request.Password ?? string.Empty);
        if (!result.Succeeded) return IdentityProblem(result);

        await family.RecordRegistrationConsentsAsync(account.Id, ct);
        await SendConfirmationAsync(account, users, emails, emailOptions.Value, ct);
        return Results.Accepted(value: new { Message = AcceptedMessage });
    }

    private static async Task<IResult> ConfirmEmailAsync(string? userId, string? code, UserManager<ParentAccount> users)
    {
        const string invalid = "Lien de confirmation invalide ou expiré. Demandez un nouvel e-mail depuis l'application.";
        if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(code) || await users.FindByIdAsync(userId) is not { } account)
        {
            return Results.Text(invalid, "text/plain; charset=utf-8", statusCode: StatusCodes.Status400BadRequest);
        }

        string token;
        try
        {
            token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(code));
        }
        catch (FormatException)
        {
            return Results.Text(invalid, "text/plain; charset=utf-8", statusCode: StatusCodes.Status400BadRequest);
        }

        var result = await users.ConfirmEmailAsync(account, token);
        return result.Succeeded
            ? Results.Text("Adresse e-mail confirmée. Vous pouvez revenir dans l'application MathQuest et vous connecter.", "text/plain; charset=utf-8")
            : Results.Text(invalid, "text/plain; charset=utf-8", statusCode: StatusCodes.Status400BadRequest);
    }

    private static async Task<IResult> ResendConfirmationAsync(
        EmailRequest request, UserManager<ParentAccount> users, IAccountEmailSender emails, IOptions<EmailOptions> emailOptions, CancellationToken ct)
    {
        if (await users.FindByEmailAsync(request.Email ?? string.Empty) is { EmailConfirmed: false } account)
        {
            await SendConfirmationAsync(account, users, emails, emailOptions.Value, ct);
        }

        return Results.Accepted(value: new { Message = AcceptedMessage });
    }

    private static async Task<IResult> LoginAsync(LoginRequest request, SignInManager<ParentAccount> signIn)
    {
        signIn.AuthenticationScheme = IdentityConstants.BearerScheme;
        var result = await signIn.PasswordSignInAsync(request.Email ?? string.Empty, request.Password ?? string.Empty, isPersistent: false, lockoutOnFailure: true);
        if (result.Succeeded) return Results.Empty; // Le gestionnaire « bearer » a déjà écrit les jetons dans la réponse.

        if (result.IsNotAllowed)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Adresse e-mail non confirmée.",
                detail: "Ouvrez le lien reçu par e-mail pour activer le compte.",
                extensions: new Dictionary<string, object?> { ["code"] = "email-not-confirmed" });
        }

        // Même réponse pour « inconnu », « mauvais mot de passe » et « verrouillé » (5 échecs → 15 minutes).
        return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Identifiants invalides ou compte temporairement verrouillé.");
    }

    private static async Task<IResult> RefreshAsync(
        RefreshRequest request,
        SignInManager<ParentAccount> signIn,
        IOptionsMonitor<BearerTokenOptions> bearerOptions,
        TimeProvider timeProvider)
    {
        var protector = bearerOptions.Get(IdentityConstants.BearerScheme).RefreshTokenProtector;
        var ticket = string.IsNullOrEmpty(request.RefreshToken) ? null : protector.Unprotect(request.RefreshToken);
        if (ticket?.Properties.ExpiresUtc is not { } expires
            || timeProvider.GetUtcNow() >= expires
            || await signIn.ValidateSecurityStampAsync(ticket.Principal) is not { } account)
        {
            return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Jeton de renouvellement invalide ou expiré.");
        }

        var principal = await signIn.CreateUserPrincipalAsync(account);
        return Results.SignIn(principal, authenticationScheme: IdentityConstants.BearerScheme);
    }

    private static async Task<IResult> ForgotPasswordAsync(EmailRequest request, UserManager<ParentAccount> users, IAccountEmailSender emails, CancellationToken ct)
    {
        if (await users.FindByEmailAsync(request.Email ?? string.Empty) is { EmailConfirmed: true } account)
        {
            var token = await users.GeneratePasswordResetTokenAsync(account);
            await emails.SendPasswordResetCodeAsync(account.Email!, WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token)), ct);
        }

        return Results.Accepted(value: new { Message = AcceptedMessage });
    }

    private static async Task<IResult> ResetPasswordAsync(ResetPasswordRequest request, UserManager<ParentAccount> users)
    {
        var invalid = Results.ValidationProblem(new Dictionary<string, string[]> { ["resetCode"] = ["Code invalide ou expiré."] });
        if (await users.FindByEmailAsync(request.Email ?? string.Empty) is not { } account || string.IsNullOrEmpty(request.ResetCode)) return invalid;

        string token;
        try
        {
            token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(request.ResetCode));
        }
        catch (FormatException)
        {
            return invalid;
        }

        var result = await users.ResetPasswordAsync(account, token, request.NewPassword ?? string.Empty);
        if (!result.Succeeded)
        {
            return result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken)) ? invalid : IdentityProblem(result);
        }

        // Un code reçu par e-mail prouve aussi la possession de l'adresse.
        if (!account.EmailConfirmed)
        {
            account.EmailConfirmed = true;
            await users.UpdateAsync(account);
        }

        return Results.NoContent();
    }

    private static async Task<IResult> GetAccountAsync(
        ClaimsPrincipal user, UserManager<ParentAccount> users, SubscriptionService subscriptions, CancellationToken ct)
    {
        var account = await users.FindByIdAsync(user.ParentId().ToString());
        if (account is null) return Results.Unauthorized();
        var overview = await subscriptions.GetOverviewAsync(account.Id, ct);
        return Results.Ok(new AccountDto(
            account.Email!, account.EmailConfirmed, account.CreatedAtUtc, overview.Access.PlanName,
            overview.MaxChildProfiles, overview.ChildProfileCount, overview.Subscription));
    }

    private static async Task<IResult> ChangePasswordAsync(ClaimsPrincipal user, ChangePasswordRequest request, UserManager<ParentAccount> users)
    {
        var account = await users.FindByIdAsync(user.ParentId().ToString());
        if (account is null) return Results.Unauthorized();
        var result = await users.ChangePasswordAsync(account, request.CurrentPassword ?? string.Empty, request.NewPassword ?? string.Empty);
        return result.Succeeded ? Results.NoContent() : IdentityProblem(result);
    }

    private static async Task<IResult> ExportAsync(
        ClaimsPrincipal user, UserManager<ParentAccount> users, FamilyService family, TimeProvider timeProvider, HttpContext http, CancellationToken ct)
    {
        var account = await users.FindByIdAsync(user.ParentId().ToString());
        if (account is null) return Results.Unauthorized();
        http.Response.Headers.ContentDisposition = "attachment; filename=\"mathquest-export.json\"";
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new AccountExportDto(account.Email!, account.CreatedAtUtc, timeProvider.GetUtcNow().UtcDateTime, await family.ExportAsync(account.Id, ct)));
    }

    /// <summary>
    /// Suppression définitive (droit à l'effacement) : le compte, les consentements, les profils enfants, leur progression
    /// et l'historique d'abonnement sont supprimés (cascade en base). L'abonnement doit être résilié dans la boutique.
    /// </summary>
    private static async Task<IResult> DeleteAccountAsync(ClaimsPrincipal user, DeleteAccountRequest request, UserManager<ParentAccount> users)
    {
        var account = await users.FindByIdAsync(user.ParentId().ToString());
        if (account is null) return Results.Unauthorized();
        if (!await users.CheckPasswordAsync(account, request.Password ?? string.Empty))
        {
            return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Mot de passe incorrect.");
        }

        var result = await users.DeleteAsync(account);
        return result.Succeeded ? Results.NoContent() : IdentityProblem(result);
    }

    private static async Task SendConfirmationAsync(
        ParentAccount account, UserManager<ParentAccount> users, IAccountEmailSender emails, EmailOptions options, CancellationToken ct)
    {
        var token = await users.GenerateEmailConfirmationTokenAsync(account);
        var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        var link = $"{options.PublicBaseUrl.TrimEnd('/')}/api/v1/account/confirm-email?userId={account.Id}&code={code}";
        await emails.SendEmailConfirmationAsync(account.Email!, link, ct);
    }

    private static IResult IdentityProblem(IdentityResult result) =>
        Results.ValidationProblem(result.Errors
            .GroupBy(e => e.Code.StartsWith("Password", StringComparison.Ordinal) ? "password" : "account")
            .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray()));
}

/// <summary>Nouveau consentement au traitement des données des enfants.</summary>
internal sealed record ChildDataConsentRequest(string DocumentsVersion);

/// <summary>Profils enfants et progression (toujours limités aux enfants du compte connecté).</summary>
internal static class ChildEndpoints
{
    public static RouteGroupBuilder MapChildEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/children").WithTags("Profils enfants").RequireAuthorization();

        group.MapGet("/", (ClaimsPrincipal user, FamilyService family, CancellationToken ct) => family.ListChildrenAsync(user.ParentId(), ct))
            .WithName("ListChildren").WithSummary("Profils enfants du compte.");
        group.MapPost("/", async (ClaimsPrincipal user, ChildProfileRequest request, FamilyService family, CancellationToken ct) =>
            {
                var child = await family.CreateChildAsync(user.ParentId(), request, ct);
                return Results.Created($"/api/v1/children/{child.Id}", child);
            })
            .WithName("CreateChild").WithSummary("Crée un profil enfant (pseudonyme, niveau, avatar) dans la limite de l'offre.");
        group.MapGet("/{childId:guid}", (Guid childId, ClaimsPrincipal user, FamilyService family, CancellationToken ct) =>
                family.GetChildAsync(user.ParentId(), childId, ct))
            .WithName("GetChild");
        group.MapPut("/{childId:guid}", (Guid childId, ClaimsPrincipal user, ChildProfileRequest request, FamilyService family, CancellationToken ct) =>
                family.UpdateChildAsync(user.ParentId(), childId, request, ct))
            .WithName("UpdateChild");
        group.MapDelete("/{childId:guid}", async (Guid childId, ClaimsPrincipal user, FamilyService family, CancellationToken ct) =>
            {
                await family.DeleteChildAsync(user.ParentId(), childId, ct);
                return Results.NoContent();
            })
            .WithName("DeleteChild").WithSummary("Supprime définitivement le profil et toute sa progression.");
        group.MapPost("/{childId:guid}/guest-progress", (Guid childId, GuestProgressImportRequest request, ClaimsPrincipal user,
                GuestTransferService transfer, GuestSaveProtector saves, CancellationToken ct) =>
                transfer.ImportAsync(user.ParentId(), childId, saves.TryUnprotect(request.Save), ct))
            .WithName("ImportGuestProgress").WithSummary("Reprend une partie invité (sauvegarde du navigateur) dans un profil enfant qui n'a pas encore joué (ADR-0020).");
        group.MapGet("/{childId:guid}/progress", (Guid childId, ClaimsPrincipal user, ProgressService progress, CancellationToken ct) =>
                progress.GetProgressAsync(user.ParentId(), childId, ct))
            .WithName("GetChildProgress").WithSummary("Progression par compétence.");
        group.MapPost("/{childId:guid}/answers", (Guid childId, ClaimsPrincipal user, ValidateAnswerRequest request, ProgressService progress, CancellationToken ct) =>
                progress.SubmitAnswerAsync(user.ParentId(), childId, request, ct))
            .RequireRateLimiting(RateLimitPolicies.Exercises)
            .WithName("SubmitChildAnswer").WithSummary("Corrige la réponse côté serveur et l'enregistre dans la progression de l'enfant.");

        group.MapGet("/{childId:guid}/worlds", (Guid childId, ClaimsPrincipal user, StageService stages, CancellationToken ct) =>
                stages.GetWorldsAsync(user.ParentId(), childId, ct))
            .WithTags("Mondes et stages")
            .WithName("GetChildWorlds").WithSummary("Carte de la classe du profil avec ses étapes, étoiles et conditions d’accès.");
        group.MapPost("/{childId:guid}/stages/{stageCode}/runs", async (Guid childId, string stageCode, ClaimsPrincipal user, StageService stages, CancellationToken ct) =>
            {
                var run = await stages.StartRunAsync(user.ParentId(), childId, stageCode, ct);
                return Results.Created($"/api/v1/children/{childId}/stage-runs/{run.RunId}", run);
            })
            .RequireRateLimiting(RateLimitPolicies.Exercises)
            .WithTags("Mondes et stages")
            .WithName("StartStageRun").WithSummary("Lance une partie : le serveur tire les questions du stage.");
        group.MapPost("/{childId:guid}/stage-runs/{runId:guid}/answers", (Guid childId, Guid runId, ClaimsPrincipal user, StageAnswerRequest request, StageService stages, CancellationToken ct) =>
                stages.AnswerAsync(user.ParentId(), childId, runId, request, ct))
            .RequireRateLimiting(RateLimitPolicies.Exercises)
            .WithTags("Mondes et stages")
            .WithName("AnswerStageQuestion").WithSummary("Répond à une question de la partie ; la dernière réponse donne les étoiles.");

        return api;
    }
}

/// <summary>Abonnement Premium acheté dans l'application mobile.</summary>
internal static class SubscriptionEndpoints
{
    public static RouteGroupBuilder MapSubscriptionEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/subscription").WithTags("Abonnement").RequireAuthorization();

        group.MapGet("/", async (ClaimsPrincipal user, SubscriptionService subscriptions, CancellationToken ct) =>
            {
                var overview = await subscriptions.GetOverviewAsync(user.ParentId(), ct);
                return Results.Ok(new { Plan = overview.Access.PlanName, overview.MaxChildProfiles, overview.Subscription });
            })
            .WithName("GetSubscription").WithSummary("Offre en cours.");
        group.MapPost("/purchases", (ClaimsPrincipal user, SubmitPurchaseRequest request, SubscriptionService subscriptions, CancellationToken ct) =>
                subscriptions.SubmitPurchaseAsync(user.ParentId(), request, ct))
            .RequireRateLimiting(RateLimitPolicies.Authentication)
            .WithName("SubmitPurchase").WithSummary("Rattache un achat in-app au compte après vérification auprès de la boutique.");

        return api;
    }
}
