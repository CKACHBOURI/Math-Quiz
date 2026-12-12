using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;

namespace MathQuest.IntegrationTests;

/// <summary>
/// Hôte de test : API complète sur une base SQLite en mémoire, schéma créé par EF Core et contenus importés
/// depuis le dossier content/ du dépôt. Les tests SQL Server (DACPAC + Testcontainers) sont prévus au lot suivant.
/// </summary>
public class MathQuestApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _keepAlive;
    private readonly string _connectionString;

    public MathQuestApiFactory()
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
        builder.UseSetting("ConnectionStrings:MathQuest", _connectionString);
        builder.UseSetting("Database:Provider", "Sqlite");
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

/// <summary>Configuration « production » : seuls les contenus publiés sont visibles.</summary>
public sealed class PublishedOnlyApiFactory : MathQuestApiFactory
{
    protected override bool IncludeUnpublished => false;
}

/// <summary>Limite de débit très basse pour tester la protection anti-abus.</summary>
public sealed class RateLimitedApiFactory : MathQuestApiFactory
{
    protected override int PermitPerMinute => 3;
}
