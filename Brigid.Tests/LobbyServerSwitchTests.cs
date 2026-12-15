using Brigid.Data;
using Brigid.Systems;
using Xunit;

namespace Brigid.Tests;

/// <summary>
///     BRIG-105, BRIG-218: a server picked in the Servers window of the main menu becomes the lobby server with no restart, and the server
///     caches follow it. The tests read the lobby server and change no static state.
/// </summary>
public sealed class LobbyServerSwitchTests
{
    [Theory]
    [InlineData("qa.hybrasyl.com", 2610, "qa.hybrasyl.com", 2610, true)]
    [InlineData("QA.Hybrasyl.com", 2610, "qa.hybrasyl.com", 2610, true)]
    [InlineData(" qa.hybrasyl.com ", 2610, "qa.hybrasyl.com", 2610, true)]
    [InlineData("da0.kru.com.", 2610, "da0.kru.com", 2610, true)]
    [InlineData("da0.kru.com..", 2610, "da0.kru.com", 2610, false)]
    [InlineData("qa.hybrasyl.com", 2611, "qa.hybrasyl.com", 2610, false)]
    [InlineData("da0.kru.com", 2610, "qa.hybrasyl.com", 2610, false)]
    public void IsSameServer_ComparesTheHostWithNoCaseAndThePort(
        string host,
        int port,
        string otherHost,
        int otherPort,
        bool expected)
        => Assert.Equal(expected, GlobalSettings.IsSameServer(host, port, otherHost, otherPort));

    [Fact]
    public void TheMapAndMetafileCachesShareTheServerScope()
    {
        Assert.Equal(Path.GetFileName(AppPaths.MetaFileDir), Path.GetFileName(AppPaths.MapsDir));
        Assert.Equal("maps", Path.GetFileName(Path.GetDirectoryName(AppPaths.MapsDir)));
    }
}
