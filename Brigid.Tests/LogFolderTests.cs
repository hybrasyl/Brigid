using Brigid.Networking;
using Xunit;

namespace Brigid.Tests;

/// <summary>
///     BRIG-88: the logs go beside the executable when it can take them, else to the app folder, so an installed build
///     keeps its log; <c>--debug-log</c> and <c>BRIGID_APP_ROOT</c> always take the app folder. The last place is a new
///     folder of this user in the temporary folder, else stdout only.
/// </summary>
public sealed class LogFolderTests
{
    private const string BASE = "/home/player/brigid";
    private const string APP_ROOT = "/home/player/.config/Erisco/Brigid";
    private const string TEMP = "/tmp/";
    private const string BUNDLE = "/Applications/Brigid.app/Contents/MacOS/";

    private static readonly LogFolderPlaces Places = new(BASE, APP_ROOT, () => TEMP, AppRootOverridden: false);

    private static Func<string, bool> Writable(params string[] folders) => folder => folders.Contains(folder);

    [Fact]
    public void Choose_TakesTheFolderOfTheExecutable_WhenItCanTakeTheLog()
        => Assert.Equal(new LogFolderChoice(BASE, null), LogFolder.Choose(Places, [], Writable(BASE, APP_ROOT)));

    [Fact]
    public void Choose_TakesTheAppFolder_WhenTheFolderOfTheExecutableCannotTakeTheLog()
        => Assert.Equal(new LogFolderChoice(APP_ROOT, null), LogFolder.Choose(Places, [], Writable(APP_ROOT)));

    [Theory]
    [InlineData("--debug-log")]
    [InlineData("--DEBUG-LOG")]
    public void Choose_TakesTheAppFolder_WithTheDebugLogArgument(string argument)
    {
        var tried = new List<string>();

        var choice = LogFolder.Choose(Places, ["-psn_0_12345", argument], folder =>
        {
            tried.Add(folder);

            return true;
        });

        Assert.Equal(new LogFolderChoice(APP_ROOT, null), choice);
        Assert.Equal([APP_ROOT], tried);
    }

    [Theory]
    [InlineData("--debug")]
    [InlineData("--debug-log=1")]
    [InlineData("debug-log")]
    public void Choose_TakesTheFolderOfTheExecutable_WithAnotherArgument(string argument)
        => Assert.Equal(BASE, LogFolder.Choose(Places, [argument], Writable(BASE, APP_ROOT)).Folder);

    [Fact]
    public void Choose_TakesTheAppFolder_WhenTheAppRootIsOverridden()
        => Assert.Equal(APP_ROOT, LogFolder.Choose(Places with { AppRootOverridden = true }, [], Writable(BASE, APP_ROOT)).Folder);

    [Fact]
    public void Choose_TakesTheAppFolder_FromAMacAppBundle_ThatCanTakeTheLog()
        => Assert.Equal(APP_ROOT, LogFolder.Choose(Places with { BaseDirectory = BUNDLE }, [], Writable(BUNDLE, APP_ROOT)).Folder);

    [Fact]
    public void Choose_TakesANewTemporaryFolder_AndNamesTheProblem_WhenTheAppFolderCannotTakeTheLog()
    {
        var choice = LogFolder.Choose(Places with { BaseDirectory = BUNDLE }, [], Writable(BUNDLE, TEMP));

        Assert.Equal(TEMP, choice.Folder);
        Assert.Contains(APP_ROOT, choice.Problem);
    }

    [Fact]
    public void Choose_MakesNoTemporaryFolder_WhenAnotherFolderTakesTheLog()
    {
        var made = 0;
        var places = Places with { MakeTempFolder = () => { made++; return TEMP; } };

        LogFolder.Choose(places, [], Writable(APP_ROOT));

        Assert.Equal(0, made);
    }

    [Fact]
    public void Choose_DoesNotTakeAnAppFolderInTheBundle()
    {
        //with HOME unset, the app folder is under the folder of the executable
        var appRootInBundle = BUNDLE + "Erisco/Brigid";
        var places = Places with { BaseDirectory = BUNDLE, AppRoot = appRootInBundle };

        Assert.Equal(TEMP, LogFolder.Choose(places, [], Writable(BUNDLE, appRootInBundle, TEMP)).Folder);
    }

    [Fact]
    public void Choose_NeverProbesAFolderInTheBundle()
    {
        //the probe writes a file, and a write in a bundle breaks its signature
        var tempInBundle = BUNDLE + "tmp/brigid-1";
        var places = Places with { BaseDirectory = BUNDLE, AppRoot = BUNDLE + "Erisco/Brigid", MakeTempFolder = () => tempInBundle };
        var probed = new List<string>();

        var choice = LogFolder.Choose(places, [], folder =>
        {
            probed.Add(folder);

            return true;
        });

        Assert.Empty(probed);
        Assert.Null(choice.Folder);
        Assert.Contains(tempInBundle, choice.Problem);
    }

    [Fact]
    public void Choose_WritesToStdoutOnly_AndNamesEachFolder_WhenNoFolderCanTakeTheLog()
    {
        var choice = LogFolder.Choose(Places, [], Writable());

        Assert.Null(choice.Folder);
        Assert.Contains(BASE, choice.Problem);
        Assert.Contains(APP_ROOT, choice.Problem);
        Assert.Contains(TEMP, choice.Problem);
    }

    [Fact]
    public void Choose_WritesToStdoutOnly_WhenNoTemporaryFolderCanBeMade()
    {
        var choice = LogFolder.Choose(Places with { MakeTempFolder = () => null }, [], Writable(TEMP));

        Assert.Null(choice.Folder);
        Assert.Contains("temporary folder", choice.Problem);
    }

    [Fact]
    public void CanWrite_MakesTheFolder_AndLeavesOnlyTheLog()
    {
        var root = Directory.CreateTempSubdirectory("brigid-logfolder-test-").FullName;

        try
        {
            var folder = Path.Combine(root, "logs");

            Assert.True(LogFolder.CanWrite(folder));
            Assert.Equal([NoticeDebugLog.FILE_NAME], Directory.GetFiles(folder).Select(Path.GetFileName));
        } finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void CanWrite_IsFalse_WhileAnotherProgramHoldsTheLogForAWrite()
    {
        //FileShare is enforced on Windows only; on Unix a second writer is not refused
        if (!OperatingSystem.IsWindows())
            return;

        var folder = Directory.CreateTempSubdirectory("brigid-logfolder-test-").FullName;

        try
        {
            using (new FileStream(Path.Combine(folder, NoticeDebugLog.FILE_NAME), FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
                Assert.False(LogFolder.CanWrite(folder));

            Assert.True(LogFolder.CanWrite(folder));
        } finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void MakeTempFolder_MakesANewFolderEachTime()
    {
        var first = LogFolder.MakeTempFolder();
        var second = LogFolder.MakeTempFolder();

        try
        {
            Assert.NotNull(first);
            Assert.NotNull(second);
            Assert.NotEqual(first, second);
            Assert.True(Directory.Exists(first));

            if (!OperatingSystem.IsWindows())
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(first!));
        } finally
        {
            foreach (var folder in new[] { first, second })
                if (folder is not null)
                    Directory.Delete(folder, true);
        }
    }

    [Theory]
    [InlineData("/Applications/Brigid.app/Contents/MacOS/", true)]
    [InlineData("/Users/player/Games/brigid.APP/contents/MacOS", true)]
    [InlineData("/opt/brigid/", false)]
    [InlineData(@"C:\Program Files\Brigid\", false)]
    [InlineData("/home/player/Contents.app/brigid", false)]
    [InlineData("/home/player/my.app/", false)]
    public void IsInAppBundle_FindsTheContentsFolderOfAnAppBundle(string folder, bool expected)
        => Assert.Equal(expected, LogFolder.IsInAppBundle(folder));
}
