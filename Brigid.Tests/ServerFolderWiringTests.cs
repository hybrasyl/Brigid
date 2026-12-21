using Brigid.Data;
using Brigid.Screens;
using Xunit;

namespace Brigid.Tests;

// BRIG-58: the folders that the client uses come from the lobby server that the player picked, its host and its port.
[Collection("AppRoot")]
public sealed class ServerFolderWiringTests : IDisposable
{
    private readonly string Root = Directory.CreateTempSubdirectory("brigid-wiring-").FullName;
    private readonly string SavedHost = GlobalSettings.LobbyHost;
    private readonly int SavedPort = GlobalSettings.LobbyPort;

    public ServerFolderWiringTests()
    {
        AppPaths.SetAppRootOverrideForTests(Root);
        GlobalSettings.SetLobbyServer("play-test.example.org", 2611);
    }

    public void Dispose()
    {
        GlobalSettings.SetLobbyServer(SavedHost, SavedPort);
        AppPaths.ResetServerScopeForTests();
        AppPaths.ResetAppRootOverrideForTests();
        Directory.Delete(Root, true);
    }

    [Fact]
    public void ScopeServerCaches_MakesTheCacheFolderOfTheLobbyHostAndPort()
    {
        ChaosGame.ScopeServerCaches();

        var expected = Path.Combine(Root, "servers", "2611-play-test.example.org", "metafile");
        Assert.Equal(expected, AppPaths.MetaFileDir);
        Assert.True(Directory.Exists(expected));
    }

    [Fact]
    public void LocalFilesPlace_IsTheCharacterFolderOfTheHost_AndTheWorldFolderOfTheEndpoint()
        => Assert.Equal(("play-test_example_org", "2611-play-test.example.org~temuair"), WorldScreen.LocalFilesPlace("Temuair"));
}
