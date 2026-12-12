using System.Reflection;

namespace MathQuest.IntegrationTests;

internal static class TestPaths
{
    public static string RepositoryRoot { get; } =
        typeof(TestPaths).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "RepositoryRoot").Value!;

    public static string ContentRoot => Path.Combine(RepositoryRoot, "content");
}
