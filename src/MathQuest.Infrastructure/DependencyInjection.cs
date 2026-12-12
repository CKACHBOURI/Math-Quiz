using MathQuest.Application.Common;
using MathQuest.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MathQuest.Infrastructure;

/// <summary>Options de base de données.</summary>
public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    /// <summary>« SqlServer » (cible de production) ou « Sqlite » (développement sans serveur, tests).</summary>
    public string Provider { get; set; } = "SqlServer";

    /// <summary>
    /// Autorise la création du schéma par EF Core (EnsureCreated). Réservé au développement et aux tests :
    /// en environnement SQL Server partagé, le schéma est déployé exclusivement par le DACPAC.
    /// </summary>
    public bool EnsureCreated { get; set; }
}

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>() ?? new DatabaseOptions();
        services.Configure<DatabaseOptions>(configuration.GetSection(DatabaseOptions.SectionName));
        var connectionString = configuration.GetConnectionString("MathQuest")
            ?? throw new InvalidOperationException("Chaîne de connexion 'ConnectionStrings:MathQuest' absente (voir .env.example).");

        services.AddSingleton(TimeProvider.System);
        services.AddDbContext<MathQuestDbContext>(db =>
        {
            switch (options.Provider)
            {
                case "SqlServer":
                    db.UseSqlServer(connectionString, sql =>
                    {
                        sql.EnableRetryOnFailure(maxRetryCount: 5, maxRetryDelay: TimeSpan.FromSeconds(10), errorNumbersToAdd: null);
                        sql.CommandTimeout(30);
                    });
                    break;
                case "Sqlite":
                    db.UseSqlite(connectionString);
                    break;
                default:
                    throw new InvalidOperationException($"Fournisseur de base de données non supporté : {options.Provider}.");
            }

            db.UseQueryTrackingBehavior(QueryTrackingBehavior.TrackAll);
        });
        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<MathQuestDbContext>());
        services.AddScoped<DatabaseInitializer>();
        services.AddHealthChecks().AddDbContextCheck<MathQuestDbContext>("database", tags: ["ready"]);
        return services;
    }
}
