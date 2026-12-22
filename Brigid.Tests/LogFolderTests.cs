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
    private const string TEMP_PATH = "/tmp/";
    private const string TEMP = "/tmp/brigid-1";
    private const string BUNDLE = "/Applications/Brigid.app/Contents/MacOS/";

    private static readonly LogFolderPlaces Places = new(BASE, APP_ROOT, TEMP_PATH, () => TEMP, AppRootOverridden: false);

    private static Func<string, bool> Writable(params string[] folders) => folder => folders.Contains(folder);

    private static void InNewFolder(Action<string> test)
    {
        var folder = Directory.CreateTempSubdirectory("brigid-logfolder-test-").FullName;

        try
        {
            test(folder);
        } finally
        {
            Directory.Delete(folder, true);
        }
    }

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
    public void Choose_WritesNothingInTheBundle()
    {
        //a write in a bundle breaks its signature: no folder there starts a log, and TMPDIR can be there too
        var tempPath = BUNDLE + "tmp/";
        var made = 0;

        var places = new LogFolderPlaces(BUNDLE, BUNDLE + "Erisco/Brigid", tempPath, () => { made++; return tempPath + "brigid-1"; }, AppRootOverridden: false);
        var started = new List<string>();

        var choice = LogFolder.Choose(places, [], folder =>
        {
            started.Add(folder);

            return true;
        });

        Assert.Equal(0, made);
        Assert.Empty(started);
        Assert.Null(choice.Folder);
        Assert.Contains(tempPath, choice.Problem);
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
        Assert.Contains(TEMP_PATH, choice.Problem);
    }

    [Fact]
    public void TryStartLog_MakesTheFolder_AndLeavesOnlyTheLog()
        => InNewFolder(root =>
        {
            var folder = Path.Combine(root, "logs");

            Assert.True(LogFolder.TryStartLog(folder));
            Assert.Equal([NoticeDebugLog.FILE_NAME], Directory.GetFiles(folder).Select(Path.GetFileName));
        });

    [Fact]
    public void TheOldLogBesideTheExecutableIsNamed_UntilAStartEmptiesIt()
        => InNewFolder(folder =>
        {
            Assert.Null(LogFolder.OldLogBesideTheExecutable(folder, APP_ROOT));

            var log = Path.Combine(folder, NoticeDebugLog.FILE_NAME);
            File.WriteAllText(log, "old lines");

            Assert.Equal(log, LogFolder.OldLogBesideTheExecutable(folder, APP_ROOT));
            Assert.Equal(log, LogFolder.OldLogBesideTheExecutable(folder, null));
            Assert.Null(LogFolder.OldLogBesideTheExecutable(folder, folder));

            //one folder under two names
            Assert.True(LogFolder.TryStartLog(folder));
            Assert.Null(LogFolder.OldLogBesideTheExecutable(folder, folder + Path.DirectorySeparatorChar));
        });

    [Fact]
    public void TryStartLog_EmptiesTheLogOfTheLastStart()
        => InNewFolder(folder =>
        {
            var log = Path.Combine(folder, NoticeDebugLog.FILE_NAME);
            File.WriteAllText(log, "old lines");

            Assert.True(LogFolder.TryStartLog(folder));
            Assert.Equal(0, new FileInfo(log).Length);
        });

    [Fact]
    public void TryStartLog_IsFalse_WhenTheOldLogCannotBeEmptied()
        => InNewFolder(folder =>
        {
            var log = Path.Combine(folder, NoticeDebugLog.FILE_NAME);
            File.WriteAllText(log, "old lines");
            File.SetAttributes(log, FileAttributes.ReadOnly);

            try
            {
                Assert.False(LogFolder.TryStartLog(folder));
            } finally
            {
                File.SetAttributes(log, FileAttributes.Normal);
            }
        });

    [Fact]
    public void TryStartLog_LeavesNoFileInTheCrashLogs()
        => InNewFolder(folder =>
        {
            var crashLogs = Directory.CreateDirectory(Path.Combine(folder, CrashLogger.LOG_DIR)).FullName;

            Assert.True(LogFolder.TryStartLog(folder));
            Assert.Empty(Directory.GetFiles(crashLogs));
        });

    //the probe goes in crashLogs/ when it is there: a folder with the name of the probe file refuses the file
    [Fact]
    public void TryStartLog_IsFalse_WhenTheCrashLogsCannotBeWritten()
        => InNewFolder(folder =>
        {
            var crashLogs = Path.Combine(folder, CrashLogger.LOG_DIR);
            Directory.CreateDirectory(Path.Combine(crashLogs, $"{NoticeDebugLog.FILE_NAME}.{Environment.ProcessId}.probe"));

            var log = Path.Combine(folder, NoticeDebugLog.FILE_NAME);
            File.WriteAllText(log, "old lines");

            Assert.False(LogFolder.TryStartLog(folder));

            //the log is empty also then: an old log can be what fills the disk
            Assert.Equal(0, new FileInfo(log).Length);
        });

    [Fact]
    public void TryStartLog_IsFalse_WhileAnotherProgramHoldsTheLogForAWrite()
    {
        //FileShare is enforced on Windows only; on Unix a second writer is not refused
        if (!OperatingSystem.IsWindows())
            return;

        InNewFolder(folder =>
        {
            using (new FileStream(Path.Combine(folder, NoticeDebugLog.FILE_NAME), FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
                Assert.False(LogFolder.TryStartLog(folder));

            Assert.True(LogFolder.TryStartLog(folder));
        });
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
