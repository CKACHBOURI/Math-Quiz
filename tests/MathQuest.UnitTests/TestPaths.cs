using System.Reflection;

namespace MathQuest.UnitTests;

internal static class TestPaths
{
    public static string RepositoryRoot { get; } =
        typeof(TestPaths).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "RepositoryRoot").Value!;

    public static string ContentRoot => Path.Combine(RepositoryRoot, "content");
}
