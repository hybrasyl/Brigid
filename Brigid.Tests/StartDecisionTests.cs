using Xunit;

namespace Brigid.Tests;

/// <summary>
///     BRIG-218: the start rule. The launcher shows when the client has no valid data folder, or when the player set
///     "Show the launcher at start". DA_NO_LAUNCHER, and DA_HOST with a valid DA_ASSET_PATH, go to the lobby also when
///     the option is set.
/// </summary>
public sealed class StartDecisionTests
{
    private const string ENV_FOLDER = "env-folder";
    private const string SAVED_FOLDER = "saved-folder";

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, true, true)]
    public void WithNoValidFolderTheLauncherShows(bool envHostSet, bool envNoLauncher, bool showAtStart)
    {
        var start = GlobalSettings.DecideStart(envHostSet, null, envNoLauncher, null, showAtStart);

        Assert.True(start.ShowLauncher);
        Assert.Null(start.DataFolder);
    }

    [Fact]
    public void AClientThatIsSetUpGoesToTheLobby()
    {
        var start = GlobalSettings.DecideStart(false, null, false, SAVED_FOLDER, showAtStart: false);

        Assert.False(start.ShowLauncher);
        Assert.Equal(SAVED_FOLDER, start.DataFolder);
    }

    //the launcher shows the valid folder first, so the player does not browse to a folder that is saved
    [Fact]
    public void TheOptionShowsTheLauncherOnTheValidFolder()
    {
        var start = GlobalSettings.DecideStart(false, null, false, SAVED_FOLDER, showAtStart: true);

        Assert.True(start.ShowLauncher);
        Assert.Equal(SAVED_FOLDER, start.DataFolder);
    }

    //DA_ASSET_PATH alone chooses the folder, not the screen
    [Fact]
    public void AValidDaAssetPathAloneKeepsTheOption()
    {
        var start = GlobalSettings.DecideStart(false, ENV_FOLDER, false, SAVED_FOLDER, showAtStart: true);

        Assert.True(start.ShowLauncher);
        Assert.Equal(ENV_FOLDER, start.DataFolder);
    }

    [Fact]
    public void DaNoLauncherGoesToTheLobbyAlsoWithTheOption()
    {
        var start = GlobalSettings.DecideStart(false, null, envNoLauncher: true, SAVED_FOLDER, showAtStart: true);

        Assert.False(start.ShowLauncher);
        Assert.Equal(SAVED_FOLDER, start.DataFolder);
    }

    [Fact]
    public void DaHostWithAValidDaAssetPathGoesToTheLobbyAlsoWithTheOption()
    {
        var start = GlobalSettings.DecideStart(envHostSet: true, ENV_FOLDER, false, SAVED_FOLDER, showAtStart: true);

        Assert.False(start.ShowLauncher);
        Assert.Equal(ENV_FOLDER, start.DataFolder);
    }

    //DA_HOST alone does not choose the data folder, so the option still applies
    [Fact]
    public void DaHostWithNoValidDaAssetPathKeepsTheOption()
    {
        var start = GlobalSettings.DecideStart(envHostSet: true, null, false, SAVED_FOLDER, showAtStart: true);

        Assert.True(start.ShowLauncher);
    }

    [Fact]
    public void AValidDaAssetPathComesBeforeTheSavedFolder()
    {
        var start = GlobalSettings.DecideStart(false, ENV_FOLDER, false, SAVED_FOLDER, showAtStart: false);

        Assert.Equal(ENV_FOLDER, start.DataFolder);
    }
}
