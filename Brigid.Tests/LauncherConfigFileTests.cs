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
    }

    public void Dispose()
    {
        LauncherConfig.Load(Snapshot);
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
