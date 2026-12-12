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
        var options = databaseOptions.Value;
        if (options.EnsureCreated)
        {
            if (options.RecreateOutdatedSqlite && db.Database.IsSqlite() && await IsOutdatedSqliteSchemaAsync(cancellationToken))
            {
                LogRecreating(logger);
                await db.Database.EnsureDeletedAsync(cancellationToken);
            }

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

    /// <summary>
    /// Vrai si une base SQLite existante ne contient pas toutes les tables et colonnes du modèle EF Core
    /// (EnsureCreated ne fait évoluer aucun schéma existant). Une base absente ou vide n'est pas « périmée ».
    /// </summary>
    private async Task<bool> IsOutdatedSqliteSchemaAsync(CancellationToken cancellationToken)
    {
        if (!await db.Database.CanConnectAsync(cancellationToken)) return false;

        var columnsByTable = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var connection = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText =
                "SELECT m.name, p.name FROM sqlite_master AS m JOIN pragma_table_info(m.name) AS p " +
                "WHERE m.type = 'table' AND m.name NOT LIKE 'sqlite_%'";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var table = reader.GetString(0);
                if (!columnsByTable.TryGetValue(table, out var columns))
                {
                    columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    columnsByTable[table] = columns;
                }

                columns.Add(reader.GetString(1));
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }

        if (columnsByTable.Count == 0) return false;

        foreach (var entity in db.Model.GetEntityTypes())
        {
            var table = entity.GetTableName();
            if (table is null) continue;
            if (!columnsByTable.TryGetValue(table, out var columns)) return true;
            var tableId = Microsoft.EntityFrameworkCore.Metadata.StoreObjectIdentifier.Table(table, entity.GetSchema());
            if (entity.GetProperties().Select(p => p.GetColumnName(tableId)).Any(c => c is not null && !columns.Contains(c))) return true;
        }

        return false;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Base SQLite de développement périmée (tables ou colonnes manquantes) : elle est supprimée puis recréée. Les comptes et progressions de test sont perdus.")]
    private static partial void LogRecreating(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Schéma EF Core vérifié (créé : {Created}). Mode développement/test uniquement.")]
    private static partial void LogSchema(ILogger logger, bool created);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Import de contenu : {Error}")]
    private static partial void LogImportError(ILogger logger, string error);
}
