#region
using System.Text;
using Brigid.Data;
using DALib.Data;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     An archive that is cut short passed the load, and the client ended when a screen read the lost entry (the creator
///     reads the khan archives). The load now checks that each entry is inside the file.
/// </summary>
public sealed class DatArchiveBoundsTests : IDisposable
{
    private readonly string Folder = Path.Combine(Path.GetTempPath(), $"brigid-dat-bounds-{Guid.NewGuid():N}");

    public DatArchiveBoundsTests() => Directory.CreateDirectory(Folder);

    public void Dispose() => Directory.Delete(Folder, recursive: true);

    //one entry of 10 bytes: the count word (entries + 1), the entry's address and 13-byte name, the end address, the data
    private string WriteArchive(int keepBytes)
    {
        var bytes = new List<byte>();
        bytes.AddRange(BitConverter.GetBytes(2));
        bytes.AddRange(BitConverter.GetBytes(25));
        bytes.AddRange(Encoding.ASCII.GetBytes("a.txt".PadRight(13, '\0')));
        bytes.AddRange(BitConverter.GetBytes(35));
        bytes.AddRange(new byte[10]);

        var path = Path.Combine(Folder, $"test{keepBytes}.dat");
        File.WriteAllBytes(path, bytes.Take(keepBytes).ToArray());

        return path;
    }

    private static string? EntryPastEnd(string path)
    {
        using var archive = DataArchive.FromFile(path, memoryMapped: false);

        return DatArchiveFiles.FirstEntryPastEnd(archive, new FileInfo(path).Length)?.EntryName;
    }

    [Fact]
    public void AWholeArchivePasses() => Assert.Null(EntryPastEnd(WriteArchive(35)));

    [Fact]
    public void AnArchiveThatIsCutShortNamesTheLostEntry() => Assert.Equal("a.txt", EntryPastEnd(WriteArchive(30)));
}
