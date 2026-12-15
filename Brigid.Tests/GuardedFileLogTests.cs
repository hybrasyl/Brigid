using Brigid.Data;
using Xunit;

namespace Brigid.Tests;

// The hotbar saves at each change, also at each wheel notch. A refused save logged at each call, so the world screen kept
// its own block in front of GuardedFile, and that block also kept the notice from the player. A refusal logs once now.
[Collection("DataDiagnostics")]
public sealed class GuardedFileLogTests : IDisposable
{
    private readonly string Folder = Path.Combine(Path.GetTempPath(), "brigid-guarded-log-" + Guid.NewGuid().ToString("N"));
    private readonly Action<string>? SavedLog = DataDiagnostics.Log;
    private readonly List<string> Lines = [];

    public GuardedFileLogTests()
    {
        Directory.CreateDirectory(Folder);
        DataDiagnostics.Log = line => Lines.Add(line);
    }

    public void Dispose()
    {
        DataDiagnostics.Log = SavedLog;
        Directory.Delete(Folder, true);
    }

    private int RefusalLines() => Lines.Count(line => line.Contains("did not save Hotbar.cfg", StringComparison.Ordinal));

    [Fact]
    public void ARefusedSaveLogsOnceUntilTheNextRead()
    {
        var file = new GuardedFile(Path.Combine(Folder, "Hotbar.cfg"), "hotbar");
        File.WriteAllText(file.Path, "version 2\n");

        using (new FileStream(file.Path, FileMode.Open, FileAccess.Read, FileShare.None))
            file.Read(File.ReadAllText, string.Empty);

        for (var i = 0; i < 5; i++)
            Assert.Equal(SaveResult.Unreadable, file.SaveText("page 1"));

        Assert.Equal(1, RefusalLines());

        using (new FileStream(file.Path, FileMode.Open, FileAccess.Read, FileShare.None))
            file.Read(File.ReadAllText, string.Empty);

        file.SaveText("page 1");

        Assert.Equal(2, RefusalLines());
    }
}
