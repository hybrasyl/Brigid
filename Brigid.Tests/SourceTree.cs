using System.Runtime.CompilerServices;

namespace Brigid.Tests;

/// <summary>The source of the repo, for a test that reads it.</summary>
internal static class SourceTree
{
    public static string Root { get; } = Path.GetDirectoryName(Path.GetDirectoryName(ThisFile()))!;

    private static string ThisFile([CallerFilePath] string file = "") => file;
}
