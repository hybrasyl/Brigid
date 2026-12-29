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
                if ((await SettledAsync()).Greeting is { Shown: true })
                {
                    await app.PressAsync("Enter");
                    await app.WaitForHiddenAsync("servergreeting");
                }

                //the action of the offline alert comes after About, so the keys go back past it
                if ((await SettledAsync()).Offline is { Shown: true })
                    await app.PressAsync("Up");

                //with a second alert (no sound), the next arrow comes between them
                if (await app.FindAsync("mainmenu/alerts/next") is { Shown: true })
                    await app.PressAsync("Up");

                await app.PressAsync("Up");
                await app.PressAsync("Enter");
                await app.WaitForShownAsync("mainmenu/aboutview");

                await app.PressAsync("Escape");
                await app.WaitForHiddenAsync("mainmenu/aboutview");

                //the end of the connect: a greeting, an alert that offers Reconnect, or a menu that can log in
                Task<(ControlInfo? Greeting, ControlInfo? Offline, ControlInfo? Create)> SettledAsync()
                    => app.WaitForAsync(
                        async () => (Greeting: await app.FindAsync("servergreeting"), Offline: await app.FindAsync("mainmenu/alerts/actions/action_0"),
                            Create: await app.FindAsync("mainmenu/buttons/create")),
                        found => found.Greeting is { Shown: true } || found.Offline is { Shown: true } || found.Create is { Shown: true, Enabled: true },
                        "the greeting, the offline alert or the ready main menu");
            });
}
