using System.Threading.RateLimiting;
using MathQuiz.Application;
using MathQuiz.Application.Accounts;
using MathQuiz.Application.Common;
using MathQuiz.Infrastructure;
using MathQuiz.Infrastructure.Identity;
using MathQuiz.Infrastructure.Persistence;
using MathQuiz.WebApi.Endpoints;
using MathQuiz.WebApi.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<ContentOptions>(builder.Configuration.GetSection(ContentOptions.SectionName));
builder.Services.Configure<PlanOptions>(builder.Configuration.GetSection(PlanOptions.SectionName));
builder.Services.Configure<MathQuiz.Application.Gaming.AdOptions>(
    builder.Configuration.GetSection(MathQuiz.Application.Gaming.AdOptions.SectionName));
builder.Services.Configure<LegalOptions>(builder.Configuration.GetSection(LegalOptions.SectionName));
builder.Services.Configure<MathQuiz.Application.Gaming.GuestSessionOptions>(
    builder.Configuration.GetSection(MathQuiz.Application.Gaming.GuestSessionOptions.SectionName));
builder.Services.AddSingleton<MathQuiz.WebApi.Infrastructure.GuestSaveProtector>();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddMemoryCache(o => o.SizeLimit = 10_000);

// Jetons « bearer » d'ASP.NET Core Identity : jeton d'accès court + jeton de renouvellement, protégés par Data Protection.
var accountOptions = builder.Configuration.GetSection(AccountOptions.SectionName).Get<AccountOptions>() ?? new AccountOptions();
builder.Services.AddAuthentication(IdentityConstants.BearerScheme)
    .AddBearerToken(IdentityConstants.BearerScheme, o =>
    {
        o.BearerTokenExpiration = accountOptions.AccessTokenLifetime;
        o.RefreshTokenExpiration = accountOptions.RefreshTokenLifetime;
    });
builder.Services.AddAuthorization();

// Clés Data Protection persistées hors du conteneur : sans elles, un redémarrage invaliderait tous les jetons.
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("MathQuiz");
var keysPath = builder.Configuration["DataProtection:KeysPath"];
if (!string.IsNullOrWhiteSpace(keysPath))
{
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddOpenApi("v1");
builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
});

// Limitation de débit par adresse IP : protège la génération, la correction et l'authentification contre l'abus.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    var permitLimit = builder.Configuration.GetValue("RateLimiting:PermitPerMinute", 120);
    var authPermitLimit = builder.Configuration.GetValue("RateLimiting:AuthenticationPermitPerMinute", 10);
    options.AddPolicy(RateLimitPolicies.Exercises, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    options.AddPolicy(RateLimitPolicies.Authentication, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = authPermitLimit, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

// CORS restrictif : seules les origines explicitement configurées sont autorisées.
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
{
    if (allowedOrigins.Length > 0)
    {
        policy.WithOrigins(allowedOrigins).WithMethods("GET", "POST", "PUT", "DELETE").WithHeaders("Content-Type", "Authorization", GuestEndpoints.SessionHeader);
    }
}));

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    // Derrière Nginx (réseau Docker privé) : le proxy est la seule source de confiance des en-têtes X-Forwarded-*.
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

if (app.Environment.IsProduction())
{
    ProductionGuards.Check(app.Configuration);
}

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseMiddleware<SecurityHeadersMiddleware>();

// Outils de développement (banc d'essai des exercices, achats simulés…) : jamais en production (ADR-0024).
var devTools = app.Configuration.GetValue<bool>(ClientConfigEndpoints.DevToolsSetting);
if (!devTools) app.Use(ClientConfigEndpoints.HideDevOnlyFiles);

// Page d'accueil du site : le jeu (le banc d'essai reste accessible en développement sur /index.html).
var defaultFiles = new DefaultFilesOptions();
defaultFiles.DefaultFileNames.Clear();
defaultFiles.DefaultFileNames.Add("jeu.html");
app.UseDefaultFiles(defaultFiles);
// Les pages HTML sont revérifiées à chaque visite : sans cette consigne, un navigateur peut garder une ancienne page (et donc
// l'ancien jeu) après une mise à jour. Le script et le style, eux, portent un numéro de version dans leur adresse.
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = context =>
    {
        if (context.File.Name.EndsWith(".html", StringComparison.OrdinalIgnoreCase)) context.Context.Response.Headers.CacheControl = "no-cache";
    },
});
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("OpenApi:Enabled"))
{
    app.MapOpenApi();
}

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") });

var api = app.MapGroup("/api/v1");
api.MapCurriculumEndpoints();
api.MapExerciseEndpoints();
api.MapAccountEndpoints();
api.MapChildEndpoints();
api.MapSubscriptionEndpoints();
api.MapWebBillingEndpoints();
if (app.Configuration["Billing:Web:Provider"] == "Simulated") api.MapSimulatedCheckoutEndpoints();
api.MapGuestEndpoints();
api.MapClientConfigEndpoints(devTools);

using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync(app.Lifetime.ApplicationStopping);
}

await app.RunAsync();

/// <summary>Point d'entrée (exposé pour WebApplicationFactory dans les tests d'intégration).</summary>
public partial class Program;

/// <summary>Refuse de démarrer en production avec une configuration réservée au développement.</summary>
internal static class ProductionGuards
{
    public static void Check(IConfiguration configuration)
    {
        var errors = new List<string>();
        if (configuration["Email:Mode"] is not (null or "Smtp")) errors.Add("Email:Mode doit valoir Smtp en production.");
        if (configuration["Billing:Verifier"] == "Simulated") errors.Add("Billing:Verifier=Simulated est interdit en production.");
        if (configuration["Billing:Web:Provider"] == "Simulated") errors.Add("Billing:Web:Provider=Simulated est interdit en production.");
        if (configuration.GetValue<bool>(ClientConfigEndpoints.DevToolsSetting)) errors.Add("DevTools:Enabled est interdit en production.");
        if (!configuration.GetValue("Accounts:RequireConfirmedEmail", true)) errors.Add("Accounts:RequireConfirmedEmail doit rester activé en production.");
        if (string.IsNullOrWhiteSpace(configuration["DataProtection:KeysPath"])) errors.Add("DataProtection:KeysPath est obligatoire en production.");
        if (configuration.GetValue<bool>("Content:IncludeUnpublished")) errors.Add("Content:IncludeUnpublished est interdit en production.");
        if (errors.Count > 0) throw new InvalidOperationException("Configuration de production invalide : " + string.Join(" ", errors));
    }
}
