using Brigid.Screens;
using Brigid.Systems;
using Xunit;

namespace Brigid.Tests;

/// <summary>
///     BRIG-218: the launcher config file. A missing or corrupt file, or an empty list, gives the default servers with
///     Hybrasyl selected; a list that the player has stays. The old <c>SuppressLauncher</c> field is not read. The tests
///     use a file in a temporary folder and put the static state back after each test.
/// </summary>
[Collection("SettingsFiles")]
public sealed class LauncherConfigFileTests : IDisposable
{
    private readonly string Folder = Path.Combine(Path.GetTempPath(), $"brigid-launcher-config-{Guid.NewGuid():N}");
    private readonly string Snapshot;
    private readonly string FilePath;

    public LauncherConfigFileTests()
    {
        Directory.CreateDirectory(Folder);
        Snapshot = Path.Combine(Folder, "snapshot.json");
        FilePath = Path.Combine(Folder, "config.json");
        LauncherConfig.Save(Snapshot);
        LauncherConfig.FilePathForTests = FilePath;
    }

    public void Dispose()
    {
        LauncherConfig.FilePathForTests = null;
        LauncherConfig.Load(Snapshot);
        LauncherConfig.ClearNotSavedNoticeForTest();
        Directory.Delete(Folder, recursive: true);
    }

    private void Write(string json) => File.WriteAllText(FilePath, json);

    private static void AssertDefaults()
    {
        Assert.Equal(["production.hybrasyl.com:2610", "da0.kru.com:2610"], LauncherConfig.Servers.Select(server => server.Key));
        Assert.Equal("production.hybrasyl.com:2610", LauncherConfig.GetSelectedServer()!.Key);
        Assert.False(LauncherConfig.ShowLauncherAtStart);
    }

    [Fact]
    public void AMissingFileGivesTheDefaultServers()
    {
        LauncherConfig.Load(FilePath);

        AssertDefaults();
        Assert.Null(LauncherConfig.AssetPath);
    }

    [Fact]
    public void ACorruptFileGivesTheDefaultServers()
    {
        Write("{ not json");

        LauncherConfig.Load(FilePath);

        AssertDefaults();
    }

    [Fact]
    public void AnEmptyListGivesTheDefaultServers()
    {
        Write("""{ "Servers": [] }""");

        LauncherConfig.Load(FilePath);

        AssertDefaults();
    }

    [Fact]
    public void AListThatThePlayerHasStays()
    {
        Write("""{ "Servers": [ { "Name": "QA", "Host": "qa.hybrasyl.com", "Port": 2610 } ], "SelectedServer": "qa.hybrasyl.com:2610" }""");

        LauncherConfig.Load(FilePath);

        Assert.Equal(["qa.hybrasyl.com:2610"], LauncherConfig.Servers.Select(server => server.Key));
        Assert.Equal("qa.hybrasyl.com:2610", LauncherConfig.SelectedServer);
    }

    //a saved false meant "show", which was the default and not a choice of the player
    [Theory]
    [InlineData("true")]
    [InlineData("false")]
    public void TheOldSuppressLauncherFieldIsNotRead(string suppress)
    {
        Write($$"""{ "SuppressLauncher": {{suppress}}, "AssetPath": "games" }""");

        LauncherConfig.Load(FilePath);

        Assert.False(LauncherConfig.ShowLauncherAtStart);
        Assert.Equal("games", LauncherConfig.AssetPath);
    }

    [Fact]
    public void TheOptionAndTheFolderGoThroughASaveAndALoad()
    {
        LauncherConfig.Load(FilePath);
        LauncherConfig.ShowLauncherAtStart = true;
        LauncherConfig.AssetPath = "games";
        LauncherConfig.Save(FilePath);

        LauncherConfig.ShowLauncherAtStart = false;
        LauncherConfig.AssetPath = null;
        LauncherConfig.Load(FilePath);

        Assert.True(LauncherConfig.ShowLauncherAtStart);
        Assert.Equal("games", LauncherConfig.AssetPath);
    }

    //a file that could not be read at the start gave the defaults, and the next small save (Alt+Enter) wrote them over
    //the player's servers and data folder
    [Fact]
    public void AFileThatCannotBeReadIsNotSavedOver()
    {
        const string PLAYER_FILE = """{ "Servers": [ { "Host": "qa.hybrasyl.com", "Port": 2610 } ], "AssetPath": "games" }""";
        Write(PLAYER_FILE);

        LauncherConfig.Load(FilePath, _ => throw new IOException("another program holds the file"));

        Assert.True(LauncherConfig.IsUnreadable);
        AssertDefaults();
        Assert.False(LauncherConfig.Save(FilePath));
        Assert.Equal(PLAYER_FILE, File.ReadAllText(FilePath));
        Assert.NotNull(LauncherConfig.NotSavedNotice);
    }

    [Fact]
    public void AReadThatSucceedsAllowsTheSaveAgain()
    {
        LauncherConfig.Load(FilePath, _ => throw new UnauthorizedAccessException());
        LauncherConfig.Load(FilePath);

        Assert.False(LauncherConfig.IsUnreadable);
        Assert.True(LauncherConfig.Save(FilePath));
        Assert.Null(LauncherConfig.NotSavedNotice);
    }

    //a corrupt file has no settings to keep, so the saves go on, and a copy keeps what the player had
    [Fact]
    public void ACorruptFileIsCopiedAndTheSavesGoOn()
    {
        Write("{ not json");

        LauncherConfig.Load(FilePath);

        Assert.False(LauncherConfig.IsUnreadable);
        Assert.Equal("{ not json", File.ReadAllText(FilePath + ".bad"));
        Assert.True(LauncherConfig.Save(FilePath));
    }

    //a write that failed part way (a full disk) cut the file to JSON that does not parse, and a failed save was silent
    [Fact]
    public void AWriteThatFailsKeepsTheOldFileAndTellsThePlayer()
    {
        Write("""{ "AssetPath": "games" }""");
        LauncherConfig.Load(FilePath);
        Directory.CreateDirectory(FilePath + ".tmp");

        LauncherConfig.AssetPath = "other";

        Assert.False(LauncherConfig.Save(FilePath));
        Assert.Equal("""{ "AssetPath": "games" }""", File.ReadAllText(FilePath));
        Assert.NotNull(LauncherConfig.NotSavedNotice);
    }

    //the Servers window ended the client on a saved server with no host, which only a hand edit makes
    [Fact]
    public void AServerThatTheServersWindowRefusesIsDropped()
    {
        Write(
            """
            { "Servers": [ { "Name": "empty" }, { "Host": "bad.example", "Port": 0 }, { "Host": "not a host", "Port": 2610 },
              { "Host": "::1", "Port": 2610 }, { "Host": " qa.hybrasyl.com. ", "Port": 2610 } ] }
            """);

        LauncherConfig.Load(FilePath);

        Assert.Equal(["qa.hybrasyl.com:2610"], LauncherConfig.Servers.Select(server => server.Key));
    }

    //the rules change the host of a hand edit, and the selection of the old form moved to the first server
    [Fact]
    public void TheSelectionFollowsAServerThatTheRulesChange()
    {
        Write("""{ "Servers": [ { "Host": "a.example", "Port": 2610 }, { "Host": "qa.hybrasyl.com.", "Port": 2610 } ], "SelectedServer": "qa.hybrasyl.com.:2610" }""");

        LauncherConfig.Load(FilePath);

        Assert.Equal("qa.hybrasyl.com:2610", LauncherConfig.SelectedServer);
    }

    //the server of the old single-server file takes the same rules
    [Fact]
    public void TheLegacyServerTakesTheRulesOfATypedOne()
    {
        Write("""{ "Host": " qa.hybrasyl.com. ", "Port": 2610 }""");
        LauncherConfig.Load(FilePath);

        Assert.Equal("qa.hybrasyl.com:2610", LauncherConfig.SelectedServer);
        Assert.Equal(["qa.hybrasyl.com:2610"], LauncherConfig.Servers.Select(server => server.Key));

        Write("""{ "Host": "::1", "Port": 2610 }""");
        LauncherConfig.Load(FilePath);

        Assert.DoesNotContain(LauncherConfig.Servers, server => server.Host == "::1");
    }

    //a damaged data file ended each start: the folder check sees only that the files are there
    [Fact]
    public void ALoadThatThrowsMarksTheFolderAndALoadThatSucceedsClearsIt()
    {
        LauncherConfig.Load(FilePath);

        Assert.Throws<InvalidDataException>(() => LauncherConfig.LoadDataFolder("games", () => throw new InvalidDataException("empty legend.dat")));
        LauncherConfig.Load(FilePath);
        Assert.Equal("games", LauncherConfig.LoadFailedFolder);

        LauncherConfig.LoadDataFolder("other", () => { });
        LauncherConfig.Load(FilePath);
        Assert.Null(LauncherConfig.LoadFailedFolder);
    }

    //the start with its environment variables: a change to which variable the start reads left the suite green
    private static bool IsValidFolder(string? folder) => folder is "env" or "saved";

    private static GlobalSettings.ResolvedStart ResolveWith(string? host = null, string? port = null, string? assetPath = null, string? noLauncher = null)
        => GlobalSettings.Resolve(new GlobalSettings.StartEnvironment(host, port, assetPath, noLauncher), IsValidFolder);

    [Fact]
    public void DaHostAndItsPortGiveTheLobbyServer()
    {
        LauncherConfig.Load(FilePath);

        var start = ResolveWith("qa.example", "2611", " env ");

        Assert.False(start.Decision.ShowLauncher);
        Assert.Equal("env", start.DataPath);
        Assert.Equal(("qa.example", 2611), (start.LobbyHost, start.LobbyPort));
        Assert.Equal(LauncherConfig.DEFAULT_PORT, ResolveWith("qa.example", "port", "env").LobbyPort);
    }

    [Fact]
    public void WithNoDaHostTheSavedServerIsTheLobbyServerAndTheSavedFolderTheData()
    {
        Write("""{ "Servers": [ { "Host": "da0.kru.com", "Port": 2612 } ], "AssetPath": "saved" }""");
        LauncherConfig.Load(FilePath);

        var start = ResolveWith(assetPath: "not-valid");

        Assert.Equal("saved", start.DataPath);
        Assert.Equal(("da0.kru.com", 2612), (start.LobbyHost, start.LobbyPort));
    }

    [Theory]
    [InlineData("1", false)]
    [InlineData(" yes ", false)]
    [InlineData("TRUE", false)]
    [InlineData("0", true)]
    [InlineData(null, true)]
    public void DaNoLauncherIsReadAsYesOrNo(string? value, bool launcher)
    {
        Write("""{ "AssetPath": "saved", "ShowLauncherAtStart": true }""");
        LauncherConfig.Load(FilePath);

        var start = ResolveWith(noLauncher: value);

        Assert.Equal(launcher, start.Decision.ShowLauncher);
        Assert.Equal(launcher, start.LobbyHost is null);
    }

    //the Config panel's box and the Servers window's pick save the config file
    [Fact]
    public void TheStartBoxOfTheConfigPanelIsSaved()
    {
        LauncherConfig.Load(FilePath);

        ClientChoices.SetShowLauncherAtStart(true);
        LauncherConfig.Load(FilePath);

        Assert.True(LauncherConfig.ShowLauncherAtStart);
    }

    [Fact]
    public void AServerSwitchSavesTheChoiceAndChangesTheLobbyServer()
    {
        LauncherConfig.Load(FilePath);
        var kru = LauncherConfig.Servers[1];
        (string, int)? used = null;

        Assert.True(LobbyLoginScreen.SwitchToServer(kru, (host, port) => (used = (host, port)) is not null));
        LauncherConfig.Load(FilePath);

        Assert.Equal((kru.Host, kru.Port), used);
        Assert.Equal(kru.Key, LauncherConfig.GetSelectedServer()!.Key);
    }

    //a pick in the launcher's server list is for Connect only: a save before Connect (the start box, the window size)
    //keeps the saved server
    [Fact]
    public void ALauncherPickIsNotSavedBeforeConnect()
    {
        LauncherConfig.Load(FilePath);
        var launcher = new LauncherScreen();

        launcher.Pick(LauncherConfig.Servers[1]);
        LauncherConfig.ShowLauncherAtStart = true;
        LauncherConfig.Save(FilePath);
        LauncherConfig.Load(FilePath);

        Assert.Equal("da0.kru.com:2610", launcher.PickedServer!.Key);
        Assert.Equal("production.hybrasyl.com:2610", LauncherConfig.GetSelectedServer()!.Key);
    }
}
