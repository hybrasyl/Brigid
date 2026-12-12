using Brigid.Screens;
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

    //a config file that could not be read gave the default server, and the client connected to it in place of the
    //player's server
    [Fact]
    public void AConfigFileThatCannotBeReadShowsTheLauncher()
    {
        var start = GlobalSettings.DecideStart(false, null, false, SAVED_FOLDER, showAtStart: false, configUnreadable: true);

        Assert.True(start.ShowLauncher);
        Assert.Equal(SAVED_FOLDER, start.DataFolder);
    }

    //a damaged data file ended each start, and the launcher did not show to choose another folder
    [Fact]
    public void AFolderWhoseLoadFailedShowsTheLauncher()
    {
        Assert.True(GlobalSettings.DecideStart(false, null, false, SAVED_FOLDER, false, loadFailedFolder: SAVED_FOLDER).ShowLauncher);
        Assert.False(GlobalSettings.DecideStart(false, null, false, SAVED_FOLDER, false, loadFailedFolder: "another-folder").ShowLauncher);
    }

    //Epona is the launcher, and a scripted run names its server and folder
    [Fact]
    public void TheEnvironmentRulesGoToTheLobbyAlsoAfterAFailure()
    {
        Assert.False(GlobalSettings.DecideStart(false, null, envNoLauncher: true, SAVED_FOLDER, false, true, SAVED_FOLDER).ShowLauncher);
        Assert.False(GlobalSettings.DecideStart(envHostSet: true, ENV_FOLDER, false, null, false, true, ENV_FOLDER).ShowLauncher);
    }

    [Theory]
    [InlineData("games", "games", true)]
    [InlineData("games", " games ", true)]
    [InlineData("games", "games/", true)]
    [InlineData("games", "other", false)]
    [InlineData("games", null, false)]
    public void TheSameFolderIgnoresSpacesAndAnEndSeparator(string folder, string? other, bool same)
        => Assert.Equal(same, GlobalSettings.IsSameFolder(folder, other));

    //the launcher showed with no word of why, so the player did not know that the folder was the problem
    [Fact]
    public void TheLauncherSaysWhyItShows()
    {
        Assert.Equal(
            [LauncherScreen.CONFIG_UNREADABLE_NOTICE, LauncherScreen.LOAD_FAILED_NOTICE],
            LauncherScreen.StartNotices(configUnreadable: true, "games", "games/"));
        Assert.Empty(LauncherScreen.StartNotices(configUnreadable: false, "games", "other"));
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
