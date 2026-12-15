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

    //the open of the archive of WriteArchive(keepBytes), through its key
    private DataArchive OpenWritten(int keepBytes) => DatArchiveFiles.Open(Folder, Path.GetFileNameWithoutExtension(WriteArchive(keepBytes)));

    private static string? EntryPastEnd(string path)
    {
        using var archive = DataArchive.FromFile(path, memoryMapped: false);

        return DatArchiveFiles.FirstEntryPastEnd(archive, new FileInfo(path).Length)?.EntryName;
    }

    [Fact]
    public void AWholeArchivePasses() => Assert.Null(EntryPastEnd(WriteArchive(35)));

    [Fact]
    public void AnArchiveThatIsCutShortNamesTheLostEntry() => Assert.Equal("a.txt", EntryPastEnd(WriteArchive(30)));

    [Fact]
    public void TheOpenOfAWholeArchivePasses()
    {
        using var archive = OpenWritten(35);

        Assert.Single(archive);
    }

    //the launcher did not name the archive that ended the start
    [Fact]
    public void TheOpenOfAnArchiveThatIsCutShortNamesTheArchive()
        => Assert.Equal("test30.dat", Assert.Throws<ArchiveReadException>(() => OpenWritten(30)).FileName);

    [Fact]
    public void TheOpenOfAnArchiveThatCannotBeReadNamesTheArchive()
    {
        Assert.Equal("test0.dat", Assert.Throws<ArchiveReadException>(() => OpenWritten(0)).FileName);

        //DataArchive.FromFile does not close the file when the memory map fails, and the folder cannot be deleted while it is open
        GC.Collect();
        GC.WaitForPendingFinalizers();
    }

    //a link whose file is gone passes the folder check, and the launcher did not name it
    [Fact]
    public void TheOpenOfAnArchiveThatIsNotThereNamesTheArchive()
        => Assert.Equal("absent.dat", Assert.Throws<ArchiveReadException>(() => DatArchiveFiles.Open(Folder, "absent")).FileName);

    //the launcher named npcbase.dat, and the player looked for it at the top of the data folder
    [Fact]
    public void TheNameOfAnArchiveInAFolderHasItsFolder()
    {
        var npc = Path.Combine(Folder, "npc");
        Directory.CreateDirectory(npc);
        File.Move(WriteArchive(30), Path.Combine(npc, "npcbase.dat"));

        Assert.Equal("npc/npcbase.dat", Assert.Throws<ArchiveReadException>(() => DatArchiveFiles.Open(Folder, "npcbase")).FileName);
    }

    //a loop of links ended the read of the stamp in the catch of the load, so the folder was never marked
    [Fact]
    public void ALoopOfLinksIsAnArchiveThatCannotBeRead()
    {
        var first = Path.Combine(Folder, "cious.dat");
        var second = Path.Combine(Folder, "other.dat");

        if (!DataDiagnostics.Try(() => File.CreateSymbolicLink(first, second), "create a link")
            || !DataDiagnostics.Try(() => File.CreateSymbolicLink(second, first), "create a link"))
            return;

        Assert.NotEqual(string.Empty, DatArchiveFiles.StampOf(Folder));
        Assert.Equal("cious.dat", Assert.Throws<ArchiveReadException>(() => DatArchiveFiles.Open(Folder, "cious")).FileName);
    }

    [Fact]
    public void TheNameOfTheDamagedArchiveIsFoundInsideOtherExceptions()
    {
        Assert.Equal("cious.dat", ArchiveReadException.FileNameIn(new TypeInitializationException("DatArchives", new ArchiveReadException("cious.dat", "cut short"))));
        Assert.Null(ArchiveReadException.FileNameIn(new InvalidDataException("empty legend.dat")));
        Assert.Null(ArchiveReadException.FileNameIn(null));
    }

    //on Linux and macOS the size of a link is the size of the link, so a data folder of links could never start again
    [Fact]
    public void AWholeArchiveThroughALinkPasses()
    {
        var real = WriteArchive(35);
        var link = Path.Combine(Folder, "link.dat");

        if (!DataDiagnostics.Try(() => File.CreateSymbolicLink(link, real), "create a link"))
            return;

        using var archive = DatArchiveFiles.Open(Folder, "link");

        Assert.Single(archive);
    }

    //the stamp read the link, so a repair of the file behind it did not end the mark of the folder
    [Fact]
    public void TheStampChangesWhenTheFileBehindALinkChanges()
    {
        var real = WriteArchive(35);
        var root = Path.Combine(Folder, "data");
        Directory.CreateDirectory(root);

        if (!DataDiagnostics.Try(() => File.CreateSymbolicLink(Path.Combine(root, "cious.dat"), real), "create a link"))
            return;

        var before = DatArchiveFiles.StampOf(root);
        var written = File.GetLastWriteTimeUtc(real);
        File.WriteAllBytes(real, new byte[40]);
        File.SetLastWriteTimeUtc(real, written);

        Assert.NotEqual(before, DatArchiveFiles.StampOf(root));
    }
}
