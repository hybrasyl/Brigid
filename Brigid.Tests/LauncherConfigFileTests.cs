using Brigid.Data;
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
        LauncherConfig.ClearNotSavedForTest();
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
        Assert.NotNull(LauncherConfig.NotSaved);
    }

    [Fact]
    public void AReadThatSucceedsAllowsTheSaveAgain()
    {
        LauncherConfig.Load(FilePath, _ => throw new UnauthorizedAccessException());
        LauncherConfig.Load(FilePath);

        Assert.False(LauncherConfig.IsUnreadable);
        Assert.True(LauncherConfig.Save(FilePath));
        Assert.Null(LauncherConfig.NotSaved);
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
        Directory.CreateDirectory(ThroughTemp.TempPathOf(FilePath));

        LauncherConfig.AssetPath = "other";

        Assert.False(LauncherConfig.Save(FilePath));
        Assert.Equal("""{ "AssetPath": "games" }""", File.ReadAllText(FilePath));
        Assert.NotNull(LauncherConfig.NotSaved);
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

        Assert.Equal(["qa.hybrasyl.com.:2610"], LauncherConfig.Servers.Select(server => server.Key));
    }

    //the load changes the host of a hand edit (outer spaces), and the selection of the old form moved to the first server
    [Fact]
    public void TheSelectionFollowsAServerThatTheRulesChange()
    {
        Write("""{ "Servers": [ { "Host": "a.example", "Port": 2610 }, { "Host": " qa.hybrasyl.com ", "Port": 2610 } ], "SelectedServer": " qa.hybrasyl.com :2610" }""");

        LauncherConfig.Load(FilePath);

        Assert.Equal("qa.hybrasyl.com:2610", LauncherConfig.SelectedServer);
    }

    //the server of the old single-server file takes the same rules
    [Fact]
    public void TheLegacyServerTakesTheRulesOfATypedOne()
    {
        Write("""{ "Host": " qa.hybrasyl.com. ", "Port": 2610 }""");
        LauncherConfig.Load(FilePath);

        Assert.Equal("qa.hybrasyl.com.:2610", LauncherConfig.SelectedServer);
        Assert.Equal(["qa.hybrasyl.com.:2610"], LauncherConfig.Servers.Select(server => server.Key));

        Write("""{ "Host": "::1", "Port": 2610 }""");
        LauncherConfig.Load(FilePath);

        Assert.DoesNotContain(LauncherConfig.Servers, server => server.Host == "::1");
    }

    //a damaged data file ended each start: the folder check sees only that the files are there
    [Fact]
    public void ALoadThatThrowsMarksTheFolderAndALoadOfThatFolderThatSucceedsClearsIt()
    {
        LauncherConfig.Load(FilePath);

        Assert.Throws<InvalidDataException>(() => LauncherConfig.LoadDataFolder("games", () => throw new InvalidDataException("empty legend.dat")));
        LauncherConfig.Load(FilePath);
        Assert.Equal(["games"], LauncherConfig.LoadFailedFolders.Select(marked => marked.Folder));

        LauncherConfig.LoadDataFolder("games/", () => { });
        LauncherConfig.Load(FilePath);
        Assert.Empty(LauncherConfig.LoadFailedFolders);
    }

    //a good load of the saved folder, in place of a marked DA_ASSET_PATH, cleared the mark, so the next start went back to
    //the damaged folder
    [Fact]
    public void ALoadOfAnotherFolderKeepsTheMark()
    {
        Write("""{ "LoadFailedFolders": [ { "Folder": "env" } ] }""");
        LauncherConfig.Load(FilePath);

        LauncherConfig.LoadDataFolder("saved", () => { });
        LauncherConfig.Load(FilePath);

        Assert.Equal(["env"], LauncherConfig.LoadFailedFolders.Select(marked => marked.Folder));
    }

    //the start calls the data load through the mark: a load that went around it brought the lockout back
    [Fact]
    public void TheAssetLoadOfTheStartMarksTheFolder()
    {
        var dataPath = GlobalSettings.DataPath;
        LauncherConfig.Load(FilePath);

        try
        {
            GlobalSettings.DataPath = "games";

            Assert.Throws<InvalidDataException>(() => GlobalSettings.InitializeAssetData(() => throw new InvalidDataException("empty legend.dat")));
        } finally
        {
            GlobalSettings.DataPath = dataPath;
        }

        LauncherConfig.Load(FilePath);
        Assert.Equal(["games"], LauncherConfig.LoadFailedFolders.Select(marked => marked.Folder));
    }

    //a marked DA_ASSET_PATH that the player repaired was never tried again while a valid saved folder was there
    [Fact]
    public void ARepairOfAMarkedFolderEndsTheMark()
    {
        var folder = Path.Combine(Path.GetDirectoryName(FilePath)!, "data");
        var legend = Path.Combine(folder, "legend.dat");

        Directory.CreateDirectory(folder);
        File.WriteAllBytes(legend, [1, 2, 3]);
        LauncherConfig.Load(FilePath);

        Assert.Throws<InvalidDataException>(() => LauncherConfig.LoadDataFolder(folder, () => throw new InvalidDataException("legend.dat is cut short")));
        LauncherConfig.Load(FilePath);
        Assert.True(LauncherConfig.IsLoadFailed(folder));

        //a copy can keep the write time of the file that it replaces, so the size alone changes the stamp
        var written = File.GetLastWriteTimeUtc(legend);
        File.WriteAllBytes(legend, [1, 2, 3, 4, 5]);
        File.SetLastWriteTimeUtc(legend, written);

        Assert.False(LauncherConfig.IsLoadFailed(folder));
        Assert.Equal([folder], LauncherConfig.LoadFailedFolders.Select(marked => marked.Folder));
    }

    //the launcher did not name the archive that ended the start
    [Fact]
    public void AFailedLoadKeepsTheNameOfTheDamagedArchive()
    {
        LauncherConfig.Load(FilePath);

        Assert.Throws<TypeInitializationException>(() => LauncherConfig.LoadDataFolder(
            "games",
            () => throw new TypeInitializationException("DatArchives", new ArchiveReadException("khanpal.dat", "cut short"))));
        Assert.Throws<InvalidDataException>(() => LauncherConfig.LoadDataFolder("other", () => throw new InvalidDataException("empty legend.dat")));
        LauncherConfig.Load(FilePath);

        Assert.Equal("khanpal.dat", LauncherConfig.LoadFailureOf("games")?.Archive);
        Assert.Null(LauncherConfig.LoadFailureOf("other")?.Archive);
        Assert.NotNull(LauncherConfig.LoadFailureOf("other"));
        Assert.Null(LauncherConfig.LoadFailureOf("unmarked"));
    }

    //a second failed load of the same folder kept the first stamp, so the repair before it ended the mark at once
    [Fact]
    public void ASecondFailedLoadTakesTheNewStamp()
    {
        var folder = Path.Combine(Path.GetDirectoryName(FilePath)!, "data");
        var legend = Path.Combine(folder, "legend.dat");

        Directory.CreateDirectory(folder);
        File.WriteAllBytes(legend, [1, 2, 3]);
        LauncherConfig.Load(FilePath);
        Assert.Throws<InvalidDataException>(() => LauncherConfig.LoadDataFolder(folder, () => throw new InvalidDataException("cut short")));

        File.WriteAllBytes(legend, [1, 2, 3, 4, 5]);
        Assert.Throws<InvalidDataException>(() => LauncherConfig.LoadDataFolder(folder + "/", () => throw new InvalidDataException("cut short")));
        LauncherConfig.Load(FilePath);

        Assert.True(LauncherConfig.IsLoadFailed(folder));
        Assert.Single(LauncherConfig.LoadFailedFolders);
    }

    //the same host twice in another letter case: the load merged the rows, the selection kept the key of the row that went,
    //and the start connected to the first server
    [Fact]
    public void TheSelectionOfAMergedRowIsTheServerThatStays()
    {
        Write(
            """
            { "Servers": [ { "Host": "da0.kru.com", "Port": 2610 }, { "Host": "localhost", "Port": 21001 }, { "Host": "LocalHost", "Port": 21001 } ],
              "SelectedServer": "LocalHost:21001" }
            """);

        LauncherConfig.Load(FilePath);

        Assert.Equal("localhost:21001", LauncherConfig.GetSelectedServer()!.Key);
        Assert.Equal("localhost:21001", LauncherConfig.SelectedServer);
        Assert.Null(LauncherConfig.LoadNotice);
    }

    //a hand-edited selection that names a row in another letter case, or with a trailing dot, was dropped
    [Theory]
    [InlineData("LOCALHOST:21001")]
    [InlineData("localhost.:21001")]
    public void ASelectionThatNamesARowSelectsIt(string selection)
    {
        Write($$"""{ "Servers": [ { "Host": "da0.kru.com", "Port": 2610 }, { "Host": "localhost", "Port": 21001 } ], "SelectedServer": "{{selection}}" }""");

        LauncherConfig.Load(FilePath);

        Assert.Equal("localhost:21001", LauncherConfig.SelectedServer);
        Assert.Null(LauncherConfig.LoadNotice);
    }

    //the load took the trailing dot off a saved host, so the login read another profile folder, and a certificate saved
    //under the dotted host no longer applied
    [Fact]
    public void ASavedHostKeepsItsTrailingDot()
    {
        Write("""{ "Servers": [ { "Host": "da0.kru.com.", "Port": 2610 } ], "SelectedServer": "da0.kru.com.:2610" }""");

        LauncherConfig.Load(FilePath);

        Assert.Equal(["da0.kru.com."], LauncherConfig.Servers.Select(server => server.Host));
        Assert.Equal("da0.kru.com.:2610", LauncherConfig.SelectedServer);
        Assert.Null(LauncherConfig.LoadNotice);
    }

    //the connect parses an address with no trailing dot, so a saved address with one did not connect
    [Fact]
    public void ASavedAddressLosesItsTrailingDot()
    {
        Write("""{ "Servers": [ { "Host": "127.0.0.1.", "Port": 2610 } ], "SelectedServer": "127.0.0.1.:2610" }""");

        LauncherConfig.Load(FilePath);

        Assert.Equal(["127.0.0.1"], LauncherConfig.Servers.Select(server => server.Host));
        Assert.Equal("127.0.0.1:2610", LauncherConfig.SelectedServer);
    }

    [Fact]
    public void ARowWithATrailingDotAndARowWithNoneAreOneServer()
    {
        Write("""{ "Servers": [ { "Host": "localhost.", "Port": 21001 }, { "Host": "localhost", "Port": 21001 } ], "SelectedServer": "localhost:21001" }""");

        LauncherConfig.Load(FilePath);

        Assert.Equal(["localhost."], LauncherConfig.Servers.Select(server => server.Host));
        Assert.Equal("localhost.:21001", LauncherConfig.SelectedServer);
    }

    //a selected server that the load drops (an IPv6 address) went to the first server, with no launcher
    [Fact]
    public void ADroppedSelectionShowsTheLauncher()
    {
        Write("""{ "Servers": [ { "Host": "da0.kru.com", "Port": 2610 }, { "Host": "::1", "Port": 2610 } ], "SelectedServer": "::1:2610", "AssetPath": "saved" }""");

        LauncherConfig.Load(FilePath);
        var start = ResolveWith();

        Assert.NotNull(LauncherConfig.LoadNotice);
        Assert.True(start.Decision.ShowLauncher);
        Assert.Null(start.LobbyHost);
    }

    //a file with no selection is not a lost choice
    [Fact]
    public void AFileWithNoSelectionSelectsTheFirstServer()
    {
        Write("""{ "Servers": [ { "Host": "da0.kru.com", "Port": 2610 } ] }""");

        LauncherConfig.Load(FilePath);

        Assert.Equal("da0.kru.com:2610", LauncherConfig.SelectedServer);
        Assert.Null(LauncherConfig.LoadNotice);
    }

    //a file that did not parse was replaced with no word, and a valid DA_ASSET_PATH went to the default server
    [Fact]
    public void ACorruptFileSaysSoAndShowsTheLauncher()
    {
        Write("{ not json");

        LauncherConfig.Load(FilePath);
        var start = ResolveWith(assetPath: "env");

        Assert.Contains("config.json.bad", LauncherConfig.LoadNotice);
        Assert.True(start.Decision.ShowLauncher);
    }

    //the start with an unreadable file, or a marked folder, must show the launcher: a Resolve that did not pass them went to
    //the lobby of the default server, or ended in the damaged folder again
    [Fact]
    public void AnUnreadableFileShowsTheLauncherAtTheStart()
    {
        LauncherConfig.Load(FilePath, _ => throw new IOException("another program holds the file"));

        Assert.True(ResolveWith(assetPath: "env").Decision.ShowLauncher);
    }

    [Fact]
    public void AMarkedFolderShowsTheLauncherAtTheStart()
    {
        Write("""{ "AssetPath": "saved", "LoadFailedFolders": [ { "Folder": "saved" } ] }""");
        LauncherConfig.Load(FilePath);

        Assert.True(ResolveWith().Decision.ShowLauncher);
    }

    //a good save did not clear "Not Saved", so the world told of a loss that did not happen, and a later failure in the
    //lobby showed nothing
    [Fact]
    public void AGoodSaveClearsTheNoticeAndALaterFailureIsANewOne()
    {
        LauncherConfig.Load(FilePath);
        var blocker = ThroughTemp.TempPathOf(FilePath);

        Directory.CreateDirectory(blocker);
        Assert.False(LauncherConfig.Save(FilePath));
        var first = Assert.NotNull(LauncherConfig.NotSaved).Id;
        Assert.False(LauncherConfig.Save(FilePath));
        Assert.Equal(first, LauncherConfig.NotSaved?.Id);

        Directory.Delete(blocker);
        Assert.True(LauncherConfig.Save(FilePath));
        Assert.Null(LauncherConfig.NotSaved);

        Directory.CreateDirectory(blocker);
        Assert.False(LauncherConfig.Save(FilePath));
        Assert.NotEqual(first, LauncherConfig.NotSaved?.Id);
    }

    //a save replaced a config.json that is a link with a plain file
    [Fact]
    public void ASaveWritesThroughALink()
    {
        var real = Path.Combine(Folder, "real.json");
        File.WriteAllText(real, """{ "AssetPath": "games" }""");

        //a link needs Developer Mode or an administrator on Windows; with no link there is nothing to test
        if (!DataDiagnostics.Try(() => File.CreateSymbolicLink(FilePath, real), "create a link"))
            return;

        LauncherConfig.Load(FilePath);
        LauncherConfig.AssetPath = "other";

        Assert.True(LauncherConfig.Save(FilePath));
        Assert.NotNull(new FileInfo(FilePath).LinkTarget);
        Assert.Contains("other", File.ReadAllText(real));
    }

    //the legacy config is copied only over a config file that is missing or empty (a first save that stopped)
    [Fact]
    public void TheMigrationWritesOnlyOverAMissingOrEmptyFile()
    {
        Assert.True(LauncherConfig.MayMigrateOver(FilePath));

        File.WriteAllText(FilePath, "");
        Assert.True(LauncherConfig.MayMigrateOver(FilePath));

        File.WriteAllText(FilePath, """{ "AssetPath": "games" }""");
        Assert.False(LauncherConfig.MayMigrateOver(FilePath));
    }

    //the size of a link is 0 on Windows, so a linked config file read as empty, and the legacy config was copied over it
    [Fact]
    public void TheMigrationDoesNotWriteOverALinkedFile()
    {
        var real = Path.Combine(Folder, "real.json");
        File.WriteAllText(real, """{ "AssetPath": "games" }""");

        if (!DataDiagnostics.Try(() => File.CreateSymbolicLink(FilePath, real), "create a link"))
            return;

        Assert.False(LauncherConfig.MayMigrateOver(FilePath));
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
