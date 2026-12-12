using System.Reflection;
using System.Text.RegularExpressions;
using MathQuest.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace MathQuest.ArchitectureTests;

/// <summary>
/// Le DACPAC est la source de vérité du schéma (ADR-0003) et EF Core n'utilise pas de migrations :
/// ce test garantit que chaque table/colonne du modèle EF Core (fournisseur SQL Server) existe dans les
/// scripts du projet MathQuest.Database avec le même type et la même nullabilité, et inversement.
/// </summary>
public sealed partial class SchemaAlignmentTests
{
    private static readonly string DatabaseProject = Path.Combine(
        typeof(SchemaAlignmentTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "RepositoryRoot").Value!,
        "src", "MathQuest.Database");

    private sealed record Column(string Type, bool Nullable);

    private static Dictionary<string, Dictionary<string, Column>> ReadDacpacTables()
    {
        var tables = new Dictionary<string, Dictionary<string, Column>>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(DatabaseProject, "*.sql", SearchOption.AllDirectories))
        {
            var sql = File.ReadAllText(file);
            foreach (Match table in CreateTableRegex().Matches(sql))
            {
                var columns = new Dictionary<string, Column>(StringComparer.OrdinalIgnoreCase);
                foreach (Match column in ColumnRegex().Matches(table.Groups["body"].Value))
                {
                    columns[column.Groups["name"].Value] = new Column(
                        Normalize(column.Groups["type"].Value),
                        !column.Groups["null"].Value.StartsWith("NOT", StringComparison.OrdinalIgnoreCase));
                }

                tables[$"{table.Groups["schema"].Value}.{table.Groups["table"].Value}"] = columns;
            }
        }

        return tables;
    }

    private static IModel SqlServerModel()
    {
        var options = new DbContextOptionsBuilder<MathQuestDbContext>()
            .UseSqlServer("Server=localhost;Database=SchemaCheck;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;
        using var context = new MathQuestDbContext(options, TimeProvider.System);
        return context.GetService<IDesignTimeModel>().Model;
    }

    private static string Normalize(string type)
    {
        var t = WhitespaceRegex().Replace(type, string.Empty).ToLowerInvariant();
        return t.StartsWith("datetime2", StringComparison.Ordinal) ? "datetime2" : t;
    }

    [Fact]
    public void EfModel_MatchesDacpacScripts()
    {
        var dacpac = ReadDacpacTables();
        var errors = new List<string>();
        var mappedTables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entity in SqlServerModel().GetEntityTypes())
        {
            var tableName = entity.GetTableName()!;
            var schema = entity.GetSchema() ?? "dbo";
            var key = $"{schema}.{tableName}";
            mappedTables.Add(key);
            if (!dacpac.TryGetValue(key, out var columns))
            {
                errors.Add($"Table {key} absente du DACPAC.");
                continue;
            }

            var store = StoreObjectIdentifier.Table(tableName, schema);
            var efColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in entity.GetProperties())
            {
                var name = property.GetColumnName(store)!;
                efColumns.Add(name);
                if (!columns.TryGetValue(name, out var column))
                {
                    errors.Add($"Colonne {key}.{name} absente du DACPAC.");
                    continue;
                }

                var efType = Normalize(property.GetColumnType(store));
                if (efType != column.Type) errors.Add($"Type différent pour {key}.{name} : EF={efType}, DACPAC={column.Type}.");
                if (property.IsColumnNullable(store) != column.Nullable) errors.Add($"Nullabilité différente pour {key}.{name}.");
            }

            errors.AddRange(columns.Keys.Where(c => !efColumns.Contains(c)).Select(c => $"Colonne {key}.{c} du DACPAC non mappée par EF Core."));
        }

        errors.AddRange(dacpac.Keys.Where(t => !mappedTables.Contains(t)).Select(t => $"Table {t} du DACPAC non mappée par EF Core."));
        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors));
    }

    [GeneratedRegex(@"CREATE\s+TABLE\s+\[(?<schema>\w+)\]\.\[(?<table>\w+)\]\s*\((?<body>.*?)\n\);", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex CreateTableRegex();

    [GeneratedRegex(@"^\s*\[(?<name>\w+)\]\s+(?<type>[A-Za-z0-9]+\s*(\([^)]*\))?)\s+(?<null>NOT\s+NULL|NULL)", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex ColumnRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
