using MathQuest.Application.Common;
using MathQuest.Application.Content;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MathQuest.Infrastructure.Persistence;

/// <summary>
/// Préparation de la base au démarrage : création du schéma uniquement si explicitement autorisée
/// (développement/tests), puis import facultatif des contenus JSON.
/// </summary>
public sealed partial class DatabaseInitializer(
    MathQuestDbContext db,
    ContentImporter importer,
    IOptions<DatabaseOptions> databaseOptions,
    IOptions<ContentOptions> contentOptions,
    ILogger<DatabaseInitializer> logger)
{
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        if (databaseOptions.Value.EnsureCreated)
        {
            var created = await db.Database.EnsureCreatedAsync(cancellationToken);
            LogSchema(logger, created);
        }

        var content = contentOptions.Value;
        if (content.ImportOnStartup)
        {
            if (string.IsNullOrWhiteSpace(content.RootPath))
            {
                throw new InvalidOperationException("Content:ImportOnStartup est activé mais Content:RootPath n'est pas renseigné.");
            }

            var report = await importer.ImportAsync(Path.GetFullPath(content.RootPath), cancellationToken);
            foreach (var error in report.Errors)
            {
                LogImportError(logger, error);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Schéma EF Core vérifié (créé : {Created}). Mode développement/test uniquement.")]
    private static partial void LogSchema(ILogger logger, bool created);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Import de contenu : {Error}")]
    private static partial void LogImportError(ILogger logger, string error);
}
