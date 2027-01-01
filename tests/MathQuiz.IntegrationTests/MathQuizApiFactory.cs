using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;

namespace MathQuiz.IntegrationTests;

/// <summary>
/// Hôte de test : API complète sur une base SQLite en mémoire, schéma créé par EF Core et contenus importés
/// depuis le dossier content/ du dépôt. Les tests SQL Server (DACPAC + Testcontainers) sont prévus au lot suivant.
/// </summary>
public class MathQuizApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _keepAlive;
    private readonly string _connectionString;

    public MathQuizApiFactory()
    {
        // La base en mémoire partagée vit tant qu'une connexion reste ouverte.
        _connectionString = $"Data Source=file:mq-{Guid.NewGuid():N}?mode=memory&cache=shared";
        _keepAlive = new SqliteConnection(_connectionString);
        _keepAlive.Open();
    }

    protected virtual bool IncludeUnpublished => true;

    protected virtual int PermitPerMinute => 100_000;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:MathQuiz", _connectionString);
        builder.UseSetting("Database:Provider", "Sqlite");
        builder.UseSetting("Ads:Enabled", "true");
        builder.UseSetting("Ads:Items:0:Advertiser", "Annonceur A");
        builder.UseSetting("Ads:Items:0:Title", "Annonce A");
        builder.UseSetting("Ads:Items:0:ImageUrl", "img/school.jpg");
        builder.UseSetting("Ads:Items:1:Advertiser", "Annonceur B");
        builder.UseSetting("Ads:Items:1:Title", "Annonce B");
        builder.UseSetting("Ads:Items:1:ImageUrl", "img/ocean.jpg");
        builder.UseSetting("Database:EnsureCreated", "true");
        builder.UseSetting("Content:ImportOnStartup", "true");
        builder.UseSetting("Content:RootPath", TestPaths.ContentRoot);
        builder.UseSetting("Content:IncludeUnpublished", IncludeUnpublished ? "true" : "false");
        builder.UseSetting("RateLimiting:PermitPerMinute", PermitPerMinute.ToString(System.Globalization.CultureInfo.InvariantCulture));
        builder.UseSetting("RateLimiting:AuthenticationPermitPerMinute", PermitPerMinute.ToString(System.Globalization.CultureInfo.InvariantCulture));
        ConfigureSettings(builder);
    }

    /// <summary>Réglages supplémentaires propres à une fabrique dérivée.</summary>
    protected virtual void ConfigureSettings(IWebHostBuilder builder)
    {
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _keepAlive.Dispose();
    }
}

/// <summary>Outils de développement activés (comme en environnement Development) : banc d'essai servi (ADR-0024).</summary>
public sealed class DevToolsApiFactory : MathQuizApiFactory
{
    protected override void ConfigureSettings(IWebHostBuilder builder) => builder.UseSetting("DevTools:Enabled", "true");
}

/// <summary>Configuration « production » : seuls les contenus publiés sont visibles.</summary>
public sealed class PublishedOnlyApiFactory : MathQuizApiFactory
{
    protected override bool IncludeUnpublished => false;
}

/// <summary>Limite de débit très basse pour tester la protection anti-abus.</summary>
public sealed class RateLimitedApiFactory : MathQuizApiFactory
{
    protected override int PermitPerMinute => 3;
}
