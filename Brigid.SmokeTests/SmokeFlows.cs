namespace Brigid.SmokeTests;

/// <summary>A character that a spec made: its name and password.</summary>
public sealed record SmokeCharacter(string Name, string Password);

/// <summary>
///     The player flows that the specs share (BRIG-184): the main menu, character creation, login, a map, a step. Each
///     flow clicks and types as a player does, and waits for a state, never for a fixed time. Control paths are full
///     paths: some short names find another control first (<c>create</c> is the menu button, not the creator's).
/// </summary>
public static class SmokeFlows
{
    private static readonly TimeSpan ServerWait = TimeSpan.FromSeconds(30);

    /// <summary>The text box of the profile text editor.</summary>
    public const string PROFILE_TEXT = "profiletext/editor/text";

    /// <summary>The environment of a client that shows the retail layouts on the smoke server.</summary>
    public static readonly IReadOnlyDictionary<string, string> RetailLayouts = new Dictionary<string, string> { ["BRIGID_RETAIL_LAYOUTS"] = "1" };

    /// <summary>
    ///     A new character for this run: a name of 4 to 12 letters and a password of 8 letters and digits, the server's
    ///     rules. A smoke server starts with no characters, so a random name does not collide.
    /// </summary>
    public static SmokeCharacter NewCharacter()
    {
        const string LETTERS = "abcdefghijklmnopqrstuvwxyz";
        const string DIGITS = "0123456789";
        var name = "Smk" + new string(Random.Shared.GetItems(LETTERS.AsSpan(), 8));
        var password = new string(Random.Shared.GetItems(LETTERS.AsSpan(), 4)) + new string(Random.Shared.GetItems(DIGITS.AsSpan(), 4));

        return new SmokeCharacter(char.ToUpperInvariant(name[0]) + name[1..], password);
    }

    /// <summary>
    ///     Waits until the main menu can create a character or log in. A new client first shows the server greeting, which
    ///     this answers with OK; its Cancel would close the client.
    /// </summary>
    /// <param name="app">The client.</param>
    /// <param name="ready">The control that shows that the menu is ready. With no server, Create stays disabled.</param>
    public static async Task WaitForMenuAsync(this BrigidApp app, string ready = "mainmenu/buttons/create")
    {
        var (greeting, _) = await app.WaitForAsync(
            async () => (await app.FindAsync("servergreeting"), await app.FindAsync(ready)),
            found => found.Item1 is { Shown: true } || found.Item2 is { Shown: true, Enabled: true },
            "the server greeting or a ready main menu",
            ServerWait);

        if (greeting is { Shown: true })
            await app.ClickAsync("servergreeting/ok");

        await app.WaitForAsync(() => app.FindAsync(ready), control => control is { Shown: true, Enabled: true }, "a ready main menu", ServerWait);
    }

    /// <summary>Creates <paramref name="character" /> from the main menu and comes back to it.</summary>
    public static async Task CreateCharacterAsync(this BrigidApp app, SmokeCharacter character)
    {
        await app.ClickAsync("mainmenu/buttons/create");
        await app.FillAsync("charcreate/account/name", character.Name);
        await app.FillAsync("charcreate/account/password", character.Password);
        await app.FillAsync("charcreate/account/confirm", character.Password);
        await app.ClickAsync("charcreate/create");

        //the result is the popup, or an error in the creator's status line
        var (popup, status) = await app.WaitForAsync(
            async () => (await app.FindAsync("LobbyLoginPopupMessage/message"), await app.FindAsync("charcreate/status")),
            found => found.Item1 is { Shown: true },
            "the character to be created",
            ServerWait);

        if (popup?.Text?.Contains("created", StringComparison.OrdinalIgnoreCase) != true)
            throw new InvalidOperationException($"the character was not created: \"{popup?.Text}\" (creator status: \"{status?.Text}\")");

        await app.ClickAsync("LobbyLoginPopupMessage/ok");
    }

    /// <summary>Opens the login form from the main menu, logs in, and waits for the world.</summary>
    public static async Task<ClientState> LogInFromMenuAsync(this BrigidApp app, SmokeCharacter character, int mapId)
    {
        await app.ClickAsync("mainmenu/buttons/continue");

        return await app.LogInAsync(character, mapId);
    }

    /// <summary>Fills the open login form, logs in, and waits until the world shows map <paramref name="mapId" />.</summary>
    public static async Task<ClientState> LogInAsync(this BrigidApp app, SmokeCharacter character, int mapId)
    {
        await app.FillAsync("login/account/name", character.Name);
        await app.FillAsync("login/account/password", character.Password);
        await app.ClickAsync("login/log_in");

        return await app.WaitForMapAsync(mapId);
    }

    /// <summary>Makes a new character and takes it into the world at the start room.</summary>
    public static async Task<SmokeCharacter> EnterWorldAsNewCharacterAsync(this BrigidApp app)
    {
        var character = NewCharacter();
        await app.WaitForMenuAsync();
        await app.CreateCharacterAsync(character);
        await app.LogInFromMenuAsync(character, SmokeServer.START_MAP_ID);

        return character;
    }

    /// <summary>
    ///     Makes a new character and walks it into the test realm (<see cref="SmokeServer.REALM_MAP_ID" />), through the
    ///     tile above the start tile.
    /// </summary>
    public static async Task<SmokeCharacter> EnterRealmAsNewCharacterAsync(this BrigidApp app)
    {
        var character = await app.EnterWorldAsNewCharacterAsync();
        await app.PressUntilAsync("Up", state => state.MapId == SmokeServer.REALM_MAP_ID, "the test realm");
        await app.WaitForMapAsync(SmokeServer.REALM_MAP_ID);

        return character;
    }

    /// <summary>Waits until the player has what <paramref name="condition" /> asks for.</summary>
    public static Task<PlayerInfo> WaitForPlayerAsync(this BrigidApp app, Func<PlayerInfo, bool> condition, string what)
        => app.WaitForAsync(app.PlayerAsync, condition, what);

    /// <summary>Steps from the arrival tile to the tile that gives boots, five sausages and 10,000 gold, and back.</summary>
    public static Task<PlayerInfo> TakeItemsAsync(this BrigidApp app)
        => app.TakeAsync(
            ("Up", 0, -1),
            "Down",
            player => (player.CountOf(TestWorld.SAUSAGES) == 5) && (player.CountOf(TestWorld.BOOTS) == 1) && (player.Gold >= 10_000),
            "the items and the gold");

    /// <summary>Steps from the arrival tile to the tile that gives the skill and the spells, and back.</summary>
    public static Task<PlayerInfo> TakeAbilitiesAsync(this BrigidApp app)
        => app.TakeAsync(
            ("Left", -1, 0),
            "Right",
            player => player.Skills.Any(skill => skill.Name == TestWorld.STRIKE)
                      && new[] { TestWorld.BOLT, TestWorld.CHANT, TestWorld.SHOD, TestWorld.BAREFOOT }.All(name => player.Spells.Any(spell => spell.Name == name)),
            "the skill and the spells");

    /// <summary>Steps from the arrival tile to the tile that gives a level or more, and back.</summary>
    public static Task<PlayerInfo> TakeExperienceAsync(this BrigidApp app)
        => app.TakeAsync(("Down", 0, 1), "Up", player => (player.Level > 1) && (player.Points > 0), "a level and its points");

    private static async Task<PlayerInfo> TakeAsync(this BrigidApp app, (string Key, int X, int Y) step, string back, Func<PlayerInfo, bool> condition, string what)
    {
        await app.StepAsync(step.Key, step.X, step.Y);
        var player = await app.WaitForPlayerAsync(condition, what);
        await app.StepAsync(back, -step.X, -step.Y);

        return player;
    }

    /// <summary>
    ///     Waits until the world screen shows map <paramref name="mapId" /> with its tiles: the map id, a player, and the
    ///     map loading bar hidden. A map that is not cached streams in after its id arrives, and the loading bar hides when
    ///     the last row is in.
    /// </summary>
    public static async Task<ClientState> WaitForMapAsync(this BrigidApp app, int mapId)
    {
        //the loading bar must be found and hidden: a renamed bar must fail the wait, not pass it
        var (state, _) = await app.WaitForAsync(
            async () => (await app.StateAsync(), await app.FindAsync("MapLoading")),
            found => found.Item1 is { Screen: "WorldScreen", Connection: "World", MapLoaded: true, PlayerX: not null } world
                     && (world.MapId == mapId)
                     && found.Item2 is { Shown: false },
            $"map {mapId} to load in the world",
            ServerWait);

        return state;
    }

    /// <summary>
    ///     Walks one tile with <paramref name="key" /> and returns the new state. A first press can only turn the
    ///     character, so the key is pressed again until the tile changes.
    /// </summary>
    public static async Task<ClientState> StepAsync(this BrigidApp app, string key, int dx, int dy)
    {
        var start = await app.StateAsync();
        var (x, y) = (start.PlayerX!.Value + dx, start.PlayerY!.Value + dy);

        return await app.PressUntilAsync(key, state => (state.PlayerX == x) && (state.PlayerY == y), $"the player at {x}, {y}");
    }

    /// <summary>
    ///     Presses <paramref name="key" /> until <paramref name="condition" /> is true, at most three times, and returns the
    ///     state. A first arrow key can only turn the character, so a walk can take a second press, which goes at once
    ///     after a turn.
    /// </summary>
    public static async Task<ClientState> PressUntilAsync(this BrigidApp app, string key, Func<ClientState, bool> condition, string what)
    {
        for (var press = 0; press < 3; press++)
        {
            var before = await app.StateAsync();
            await app.PressAsync(key);

            if ((await app.TryWaitForAsync(app.StateAsync, now => condition(now) || OnlyTurned(before, now), TimeSpan.FromSeconds(2)) is { } state) && condition(state))
                return state;
        }

        throw new TimeoutException($"three presses of {key} did not give {what}; the last value was {await app.StateAsync()}");

        static bool OnlyTurned(ClientState before, ClientState now)
            => (now.PlayerDirection != before.PlayerDirection) && (now with { PlayerDirection = before.PlayerDirection } == before);
    }

    /// <summary>Presses Shift+/, which shows the next layout of the HUD: New, Regular, Mini, and New again.</summary>
    public static Task NextLayoutAsync(this BrigidApp app) => app.PressAsync("OemQuestion", "shift");

    /// <summary>Waits until the client saved <paramref name="layout" /> as the layout of a retail server.</summary>
    public static Task WaitForSavedLayoutAsync(this BrigidApp app, string layout)
        => app.WaitForAsync(
            () => Task.FromResult(ReadOrEmpty(Path.Combine(app.Root, "brigid.cfg"))),
            text => text.Contains($"RetailHudLayout: {layout}"),
            $"brigid.cfg to hold {layout}");

    /// <summary>The text of a file of the client, which can hold it for a moment while it writes; then the text is empty.</summary>
    public static string ReadOrEmpty(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : string.Empty;
        } catch (IOException)
        {
            return string.Empty;
        }
    }

    /// <summary>
    ///     Opens the profile text editor: G opens the Details window of the new HUD, and a click on its profile text opens
    ///     the editor, which has the focus in its text box. A server other than retail shows only the new HUD (BRIG-156).
    /// </summary>
    public static async Task OpenProfileEditorAsync(this BrigidApp app)
    {
        var details = await app.FindAsync("details_window");

        if (details is not { Shown: true })
        {
            await app.PressAsync("G");
            details = await app.WaitForShownAsync("details_window");
        }

        await app.ClickAsync(details.Path + "/profile_text");
        await app.WaitForShownAsync(PROFILE_TEXT);
    }

    /// <summary>Clicks Save in the profile text editor, which saves the text, and waits for the editor to close.</summary>
    public static async Task SaveProfileTextAsync(this BrigidApp app)
    {
        await app.ClickAsync("profiletext/save");
        await app.WaitForHiddenAsync("profiletext");
    }

    /// <summary>Clicks Exit to Menu in the pause menu and OK, and waits for the login form.</summary>
    public static async Task ExitToMenuAsync(this BrigidApp app)
    {
        await app.PressAsync("Q");
        await app.ClickAsync("pausemenu/exit_menu");
        await app.ClickAsync("ExitConfirmPopup/ok");
        await app.WaitForScreenAsync("LobbyLoginScreen", ServerWait);
        await app.WaitForShownAsync("login/account/name");
    }

    /// <summary>Clicks Keybinds in the open Options, the third category off retail.</summary>
    public static async Task OpenKeybindsAsync(this BrigidApp app)
    {
        await app.ClickAsync("options/categories/tab_2");
        await app.WaitForShownAsync("options/keybinds");
    }

    /// <summary>Folds the key section whose header is in <paramref name="row" /> of the list, so the next header comes into the next row.</summary>
    public static async Task FoldKeySectionAsync(this BrigidApp app, int row)
    {
        var header = await app.WaitForShownAsync($"options/keybinds/list/KeybindRow{row}/header");
        await app.ClickAtAsync(header.X + 40, header.Y + header.Height / 2);
        await app.WaitForShownAsync($"options/keybinds/list/KeybindRow{row + 1}/header");
    }

    /// <summary>Clicks a text box and types <paramref name="text" /> in place of its text (a refused login keeps the name).</summary>
    public static async Task FillAsync(this BrigidApp app, string path, string text)
    {
        await app.ClickAsync(path);
        await app.PressAsync("A", "meta");
        await app.TypeAsync(text);
    }
}
