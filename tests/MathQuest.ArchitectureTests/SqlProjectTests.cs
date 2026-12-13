using System.Reflection;
using System.Xml.Linq;

namespace MathQuest.ArchitectureTests;

/// <summary>
/// Visual Studio ouvre MathQuest.Database avec le système SSDT classique, qui n'affiche et ne compile que les scripts
/// listés dans le .sqlproj (l'inclusion automatique du SDK est désactivée). Ce test garantit que chaque script .sql du
/// dossier est bien déclaré dans le projet, et qu'aucun fichier déclaré n'a disparu : sinon une table manquerait au
/// DACPAC tout en restant visible des tests d'alignement, qui lisent les fichiers sur le disque.
/// </summary>
public sealed class SqlProjectTests
{
    private static readonly string DatabaseProject = Path.Combine(
        typeof(SqlProjectTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "RepositoryRoot").Value!,
        "src", "MathQuest.Database");

    [Fact]
    public void EverySqlScript_IsDeclaredInTheProject_AndEveryDeclaredScriptExists()
    {
        var project = XDocument.Load(Path.Combine(DatabaseProject, "MathQuest.Database.sqlproj"));
        Assert.Equal("false", project.Descendants("EnableDefaultSqlItems").Single().Value);

        var declared = project.Descendants("Build")
            .Select(b => b.Attribute("Include")!.Value.Replace('\\', '/'))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var onDisk = Directory.EnumerateFiles(DatabaseProject, "*.sql", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(DatabaseProject, f).Replace('\\', '/'))
            .Where(f => !f.StartsWith("bin/", StringComparison.OrdinalIgnoreCase) && !f.StartsWith("obj/", StringComparison.OrdinalIgnoreCase))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.Empty(onDisk.Except(declared));  // script présent mais absent du projet (invisible dans Visual Studio)
        Assert.Empty(declared.Except(onDisk));  // script déclaré mais supprimé du disque
        Assert.Contains("Progress/Tables/StageRun.sql", declared);
    }
}
