#region
using Brigid.Screens;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-218: the Homepage icon opens the URL that the server sent for its homepage request (0x68), else the Hybrasyl
///     homepage, so the icon works offline and on a server that does not answer the request.
/// </summary>
public class LobbyHomepageTests
{
    [Theory]
    [InlineData("http://www.hybrasyl.com", "http://www.hybrasyl.com/")]
    [InlineData(" https://example.org/news ", "https://example.org/news")]
    [InlineData(null, LobbyLoginScreen.DEFAULT_HOMEPAGE)]
    [InlineData("", LobbyLoginScreen.DEFAULT_HOMEPAGE)]
    //a URL that is not a web page does not open; the Hybrasyl homepage opens in its place
    [InlineData("file:///C:/Windows/notepad.exe", LobbyLoginScreen.DEFAULT_HOMEPAGE)]
    [InlineData("not a url", LobbyLoginScreen.DEFAULT_HOMEPAGE)]
    public void HomepageOpensTheServerUrl_ElseTheHybrasylHomepage(string? serverUrl, string expected)
        => Assert.Equal(expected, LobbyLoginScreen.HomepageFor(serverUrl));

    //the kept homepage could belong to another world, when a lobby has two and the second never answers
    [Theory]
    [InlineData("Temuair", "Temuair", true)]
    [InlineData("Temuair", "Medenia", false)]
    [InlineData("", "Temuair", false)]
    [InlineData("Temuair", null, false)]
    public void APickOfAnotherWorldForgetsTheHomepage(string currentWorld, string? pickedWorld, bool keeps)
        => Assert.Equal(keeps, LobbyLoginScreen.KeepsHomepage(currentWorld, pickedWorld));
}
