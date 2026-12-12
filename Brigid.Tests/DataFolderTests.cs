using System.Reflection;
using Brigid.Data;
using Xunit;

namespace Brigid.Tests;

/// <summary>
///     BRIG-218: a data folder is valid only when it has each archive that the asset load opens. A folder with only some
///     of them stopped the load at each start, because the start rule then skipped the launcher.
///     The check writes to <see cref="DataDiagnostics.Log" />, so the tests join its collection.
/// </summary>
[Collection("DataDiagnostics")]
public sealed class DataFolderTests : IDisposable
{
    private readonly string Root = Path.Combine(Path.GetTempPath(), $"brigid-data-folder-{Guid.NewGuid():N}");

    public DataFolderTests()
    {
        Directory.CreateDirectory(Root);

        foreach (var key in DatArchiveFiles.Keys)
            Touch(key == "npcbase" ? Path.Combine("npc", "npcbase.dat") : $"{key}.dat");
    }

    public void Dispose() => Directory.Delete(Root, recursive: true);

    private void Touch(string relative)
    {
        var path = Path.Combine(Root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, []);
    }

    [Fact]
    public void AFolderWithEachArchiveIsValid() => Assert.True(DataContext.IsValidDataDirectory(Root));

    [Theory]
    [InlineData("setoa.dat")]
    [InlineData("khanwtz.dat")]
    [InlineData("npc/npcbase.dat")]
    public void AFolderWithAMissingArchiveIsNotValid(string missing)
    {
        File.Delete(Path.Combine(Root, missing));

        Assert.False(DataContext.IsValidDataDirectory(Root));
        Assert.Contains(Path.GetFileNameWithoutExtension(missing) + ".dat", DataContext.DataDirectoryProblem(Root));
    }

    //the installer writes Legend.dat, and an unpacker can write legend.dat
    [Fact]
    public void TheCaseOfANameOnDiskDoesNotMatter()
    {
        File.Move(Path.Combine(Root, "legend.dat"), Path.Combine(Root, "Legend.tmp"));
        File.Move(Path.Combine(Root, "Legend.tmp"), Path.Combine(Root, "Legend.dat"));

        Assert.True(DataContext.IsValidDataDirectory(Root));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ABlankPathIsNotValid(string? path) => Assert.False(DataContext.IsValidDataDirectory(path));

    //a folder with no npc folder names the archive that it does not have, not a failed listing
    [Fact]
    public void AFolderWithNoNpcFolderLogsTheMissingArchive()
    {
        Directory.Delete(Path.Combine(Root, "npc"), recursive: true);
        var lines = new List<string>();
        var log = DataDiagnostics.Log;
        DataDiagnostics.Log = lines.Add;

        try
        {
            Assert.False(DataContext.IsValidDataDirectory(Root));
        } finally
        {
            DataDiagnostics.Log = log;
        }

        Assert.Equal([$"[data] {Root} is not a data folder: it has no npcbase.dat"], lines);
    }

    [Fact]
    public void AFolderThatDoesNotExistIsNotValid() => Assert.False(DataContext.IsValidDataDirectory(Path.Combine(Root, "absent")));

    //the check and the load must name the same archives; reflection reads the names and opens no archive
    [Fact]
    public void TheKeysAreTheArchivesThatTheLoadOpens()
    {
        var archives = typeof(DatArchives)
                       .GetProperties(BindingFlags.Public | BindingFlags.Static)
                       .Where(property => property.PropertyType.Name == "DataArchive")
                       .Select(property => property.Name.ToLowerInvariant())
                       .Order();

        Assert.Equal(archives, DatArchiveFiles.Keys.Order());
    }
}
