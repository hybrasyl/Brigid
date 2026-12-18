using Xunit;

namespace Brigid.Tests;

/// <summary>
///     BRIG-88: the logs go beside the executable when it can take them, else to the app folder, so an installed build
///     keeps its log; <c>--debug-log</c> and <c>BRIGID_APP_ROOT</c> always take the app folder.
/// </summary>
public sealed class LogFolderTests
{
    private const string BASE = "/home/player/brigid";
    private const string APP_ROOT = "/home/player/.config/Erisco/Brigid";
    private const string TEMP = "/tmp/";
    private const string BUNDLE = "/Applications/Brigid.app/Contents/MacOS/";

    private static readonly LogFolderPlaces Places = new(BASE, APP_ROOT, TEMP, AppRootOverridden: false);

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
    public void Choose_TakesTheTemporaryFolder_AndNamesTheProblem_WhenTheAppFolderCannotTakeTheLog()
    {
        var choice = LogFolder.Choose(Places with { BaseDirectory = BUNDLE }, [], Writable(BUNDLE, TEMP));

        Assert.Equal(TEMP, choice.Folder);
        Assert.Contains(APP_ROOT, choice.Problem);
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
    public void Choose_KeepsTheTemporaryFolder_AndNamesEachFolder_WhenNoFolderCanTakeTheLog()
    {
        var choice = LogFolder.Choose(Places, [], Writable());

        Assert.Equal(TEMP, choice.Folder);
        Assert.Contains(BASE, choice.Problem);
        Assert.Contains(APP_ROOT, choice.Problem);
        Assert.Contains(TEMP, choice.Problem);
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
