using MathQuest.Application.Accounts;
using MathQuest.Application.Common;
using MathQuest.Infrastructure.Billing;
using MathQuest.Infrastructure.Identity;
using MathQuest.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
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

    /// <summary>
    /// Développement uniquement, SQLite uniquement : supprime et recrée la base si son schéma ne correspond plus au modèle
    /// (EnsureCreated n'ajoute ni tables ni colonnes). Sans effet sur SQL Server, dont le schéma vient du DACPAC.
    /// </summary>
    public bool RecreateOutdatedSqlite { get; set; }
}

/// <summary>Options des comptes parents.</summary>
public sealed class AccountOptions
{
    public const string SectionName = "Accounts";

    /// <summary>Exiger la confirmation de l'adresse e-mail avant la première connexion (toujours vrai en production).</summary>
    public bool RequireConfirmedEmail { get; set; } = true;

    /// <summary>Durée de validité du jeton d'accès (court : il n'est pas révocable avant son expiration).</summary>
    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Durée de validité du jeton de renouvellement (invalidé par un changement de mot de passe).</summary>
    public TimeSpan RefreshTokenLifetime { get; set; } = TimeSpan.FromDays(30);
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
        AddAccounts(services, configuration);
        AddBilling(services, configuration);
        return services;
    }

    /// <summary>Comptes parents : ASP.NET Core Identity (stockage EF Core) et e-mails transactionnels.</summary>
    private static void AddAccounts(IServiceCollection services, IConfiguration configuration)
    {
        var accounts = configuration.GetSection(AccountOptions.SectionName).Get<AccountOptions>() ?? new AccountOptions();
        services.Configure<AccountOptions>(configuration.GetSection(AccountOptions.SectionName));
        services.AddIdentityCore<ParentAccount>(o =>
            {
                o.User.RequireUniqueEmail = true;
                o.Password.RequiredLength = 10;
                o.Password.RequireDigit = true;
                o.Password.RequireLowercase = true;
                o.Password.RequireUppercase = false;
                o.Password.RequireNonAlphanumeric = false;
                o.Lockout.AllowedForNewUsers = true;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                o.SignIn.RequireConfirmedEmail = accounts.RequireConfirmedEmail;
            })
            .AddEntityFrameworkStores<MathQuestDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();
        services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(2));

        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));
        var mode = configuration.GetSection(EmailOptions.SectionName).Get<EmailOptions>()?.Mode ?? "Smtp";
        switch (mode)
        {
            case "PickupDirectory":
                services.AddSingleton<IAccountEmailSender, PickupDirectoryEmailSender>();
                break;
            case "Smtp":
                services.AddSingleton<IAccountEmailSender, SmtpEmailSender>();
                break;
            default:
                throw new InvalidOperationException($"Email:Mode non supporté : {mode} (PickupDirectory ou Smtp).");
        }
    }

    /// <summary>Vérification des achats in-app.</summary>
    private static void AddBilling(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<BillingOptions>(configuration.GetSection(BillingOptions.SectionName));
        var verifier = configuration.GetSection(BillingOptions.SectionName).Get<BillingOptions>()?.Verifier ?? "None";
        switch (verifier)
        {
            case "None":
                break;
            case "Simulated":
                services.AddSingleton<IStorePurchaseVerifier, SimulatedStorePurchaseVerifier>();
                break;
            default:
                throw new InvalidOperationException($"Billing:Verifier non supporté : {verifier} (None ou Simulated).");
        }

        // Paiement sur le site web (ADR-0023).
        services.Configure<WebBillingOptions>(configuration.GetSection(WebBillingOptions.SectionName));
        var webProvider = configuration.GetSection(WebBillingOptions.SectionName).Get<WebBillingOptions>()?.Provider ?? "None";
        switch (webProvider)
        {
            case "None":
                break;
            case "Simulated":
                services.AddSingleton<SimulatedWebPaymentProvider>();
                services.AddSingleton<IWebPaymentProvider>(sp => sp.GetRequiredService<SimulatedWebPaymentProvider>());
                break;
            default:
                throw new InvalidOperationException($"Billing:Web:Provider non supporté : {webProvider} (None ou Simulated).");
        }
    }
}
