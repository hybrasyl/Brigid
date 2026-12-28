using Xunit;

namespace Brigid.SmokeTests;

/// <summary>Spec 1 of BRIG-184: the client starts with the environment set and shows the main menu.</summary>
[Collection("Smoke")]
public sealed class StartupSpecs
{
    [SmokeFact]
    public Task TheClientStartsToTheMainMenu()
        => BrigidApp.RunAsync(
            async app =>
            {
                await app.WaitForScreenAsync("LobbyLoginScreen");
                //the title, not the buttons: with a server, the buttons stay hidden while its greeting shows
                await app.WaitForShownAsync("mainmenu");
                await app.WaitForShownAsync("mainmenu/title");

                //the client uses the test's temporary app folder, not the developer's
                Assert.Equal(Path.GetFullPath(app.Root), await app.AppRootAsync());

                //the temporary assets folder exists and is readable, so the menu has no "No Packs" alert
                Assert.DoesNotContain("No Packs", await app.AlertsAsync());

                //a test client does not call GitHub for the release check
                Assert.Contains(app.OutputLines, line => line.Contains("[update] BRIGID_APP_ROOT is set, so the release check does not run"));
            });

    /// <summary>BRIG-223: the keyboard alone answers a greeting, opens About from the main menu, and leaves it.</summary>
    [SmokeFact]
    public Task TheKeyboardWorksTheMainMenu()
        => BrigidApp.RunAsync(
            async app =>
            {
                //the server of another spec can still run, and its greeting then covers the menu
                var greeted = await app.WaitForAsync(
                    async () => (Greeting: await app.FindAsync("servergreeting"), About: await app.FindAsync("mainmenu/icons/about")),
                    found => found.Greeting is { Shown: true } || found.About is { Shown: true },
                    "the server greeting or the main menu");

                if (greeted.Greeting is { Shown: true })
                    await app.PressAsync("Enter");

                //About is the last button with or without a connection, so the first key back takes it
                await app.WaitForShownAsync("mainmenu/icons/about");
                await app.PressAsync("Up");
                await app.PressAsync("Enter");
                await app.WaitForShownAsync("mainmenu/aboutview");

                await app.PressAsync("Escape");
                await app.WaitForHiddenAsync("mainmenu/aboutview");
            });
}
