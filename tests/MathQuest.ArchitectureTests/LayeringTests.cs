using System.Reflection;

namespace MathQuest.ArchitectureTests;

/// <summary>Vérifie les règles de dépendance de la Clean Architecture à partir des références d'assemblies.</summary>
public class LayeringTests
{
    private static readonly Assembly Domain = typeof(MathQuest.Domain.Common.Entity).Assembly;
    private static readonly Assembly Engine = typeof(MathQuest.ExerciseEngine.Numerics.Rational).Assembly;
    private static readonly Assembly Contracts = typeof(MathQuest.Contracts.SkillDto).Assembly;
    private static readonly Assembly Application = typeof(MathQuest.Application.DependencyInjection).Assembly;
    private static readonly Assembly Infrastructure = typeof(MathQuest.Infrastructure.DependencyInjection).Assembly;

    private static string[] References(Assembly assembly) =>
        [.. assembly.GetReferencedAssemblies().Select(a => a.Name!)];

    [Fact]
    public void Domain_DependsOnNothingTechnical()
    {
        var refs = References(Domain);
        Assert.DoesNotContain(refs, r => r.StartsWith("MathQuest.", StringComparison.Ordinal));
        Assert.DoesNotContain(refs, r => r.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
        Assert.DoesNotContain(refs, r => r.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }

    [Fact]
    public void ExerciseEngine_IsStandaloneAndUnityCompatible()
    {
        Assert.DoesNotContain(References(Engine), r => r.StartsWith("MathQuest.", StringComparison.Ordinal) || r.StartsWith("Microsoft.", StringComparison.Ordinal));
        var framework = Engine.GetCustomAttribute<System.Runtime.Versioning.TargetFrameworkAttribute>()!.FrameworkName;
        Assert.Equal(".NETStandard,Version=v2.1", framework);
    }

    [Fact]
    public void Contracts_DependOnNothing() =>
        Assert.DoesNotContain(References(Contracts), r => r.StartsWith("MathQuest.", StringComparison.Ordinal));

    [Fact]
    public void Application_DoesNotDependOnInfrastructureOrProviders()
    {
        var refs = References(Application);
        Assert.DoesNotContain("MathQuest.Infrastructure", refs);
        Assert.DoesNotContain("MathQuest.WebApi", refs);
        Assert.DoesNotContain(refs, r => r.Contains("SqlServer", StringComparison.Ordinal) || r.Contains("Sqlite", StringComparison.Ordinal));
        Assert.DoesNotContain(refs, r => r.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }

    [Fact]
    public void Infrastructure_DoesNotDependOnWebApi() =>
        Assert.DoesNotContain("MathQuest.WebApi", References(Infrastructure));

    [Fact]
    public void Contracts_DoNotExposeDomainEntities()
    {
        var domainTypes = Domain.GetTypes().ToHashSet();
        foreach (var type in Contracts.GetExportedTypes())
        {
            foreach (var property in type.GetProperties())
            {
                Assert.DoesNotContain(property.PropertyType, domainTypes);
            }
        }
    }
}
