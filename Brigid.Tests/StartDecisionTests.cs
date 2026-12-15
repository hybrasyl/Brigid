using Brigid.Screens;
using Brigid.Systems;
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
        Assert.True(GlobalSettings.DecideStart(false, null, false, SAVED_FOLDER, false, loadFailedFolders: [SAVED_FOLDER]).ShowLauncher);
        Assert.False(GlobalSettings.DecideStart(false, null, false, SAVED_FOLDER, false, loadFailedFolders: ["another-folder"]).ShowLauncher);
    }

    //Epona is the launcher, and a scripted run names its server and folder
    [Fact]
    public void TheEnvironmentRulesGoToTheLobbyAlsoAfterAFailure()
    {
        Assert.False(GlobalSettings.DecideStart(false, null, envNoLauncher: true, SAVED_FOLDER, false, true, [SAVED_FOLDER]).ShowLauncher);
        Assert.False(GlobalSettings.DecideStart(envHostSet: true, ENV_FOLDER, false, null, false, true, [ENV_FOLDER]).ShowLauncher);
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
            [LauncherScreen.CONFIG_UNREADABLE_NOTICE, "lost", "The last start could not load this data folder. Repair it, or choose another."],
            LauncherScreen.StartNotices(configUnreadable: true, new FailedFolder { Folder = "games" }, "lost", notSaved: true));
        Assert.Empty(LauncherScreen.StartNotices(configUnreadable: false, loadFailure: null, null, notSaved: false));
    }

    //the launcher did not name the archive that ended the start
    [Fact]
    public void TheLauncherNamesTheDamagedArchive()
        => Assert.Equal(
            ["The last start could not load this data folder: it could not read khanpal.dat. Repair it, or choose another.",
             "The last start could not load this data folder. Repair it, or choose another."],
            [
                ..LauncherScreen.StartNotices(configUnreadable: false, new FailedFolder { Folder = "games", Archive = "khanpal.dat" }, null, notSaved: false),
                ..LauncherScreen.StartNotices(configUnreadable: false, new FailedFolder { Folder = "games", Archive = " " }, null, notSaved: false)
            ]);

    //a save in the launcher that failed (the start box, the window size) was lost with no word
    [Fact]
    public void TheLauncherSaysThatASaveFailed()
        => Assert.Equal([LauncherConfig.NOT_SAVED_LINE], LauncherScreen.StartNotices(configUnreadable: false, loadFailure: null, null, notSaved: true));

    //a config file that did not parse, or a selected server that the load dropped, went to the lobby of another server
    [Fact]
    public void ALostChoiceShowsTheLauncher()
    {
        var start = GlobalSettings.DecideStart(false, ENV_FOLDER, false, SAVED_FOLDER, false, choiceLost: true);

        Assert.True(start.ShowLauncher);
        Assert.False(GlobalSettings.DecideStart(false, ENV_FOLDER, envNoLauncher: true, SAVED_FOLDER, false, choiceLost: true).ShowLauncher);
    }

    //with DA_ASSET_PATH at a damaged folder, a good load of the saved folder cleared the mark, and every second start
    //ended in the damaged folder
    [Fact]
    public void AMarkedDaAssetPathIsSkippedForAValidSavedFolder()
    {
        var start = GlobalSettings.DecideStart(false, ENV_FOLDER, false, SAVED_FOLDER, false, loadFailedFolders: [ENV_FOLDER]);

        Assert.False(start.ShowLauncher);
        Assert.Equal(SAVED_FOLDER, start.DataFolder);
    }

    //with no other folder, the marked DA_ASSET_PATH shows the launcher, as a marked saved folder does
    [Fact]
    public void AMarkedDaAssetPathWithNoSavedFolderShowsTheLauncher()
    {
        var start = GlobalSettings.DecideStart(false, ENV_FOLDER, false, null, false, loadFailedFolders: [ENV_FOLDER]);

        Assert.True(start.ShowLauncher);
        Assert.Equal(ENV_FOLDER, start.DataFolder);
    }

    //with one mark, a damaged DA_ASSET_PATH and a damaged saved folder took the mark in turn, and each start ended
    [Fact]
    public void WhenBothFoldersAreMarkedTheLauncherShows()
        => Assert.True(GlobalSettings.DecideStart(false, ENV_FOLDER, false, SAVED_FOLDER, false, loadFailedFolders: [ENV_FOLDER, SAVED_FOLDER]).ShowLauncher);

    [Fact]
    public void AMarkedSavedFolderIsSkippedForAValidDaAssetPath()
        => Assert.Equal(ENV_FOLDER, GlobalSettings.DecideStart(false, ENV_FOLDER, false, SAVED_FOLDER, false, loadFailedFolders: [SAVED_FOLDER]).DataFolder);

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
