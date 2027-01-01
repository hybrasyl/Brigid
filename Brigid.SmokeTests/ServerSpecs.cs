using System.IO.Compression;
using SkiaSharp;
using Xunit;

namespace Brigid.SmokeTests;

/// <summary>
///     Specs 2 to 10 of BRIG-184, specs 11 and 13 to 15 of BRIG-156 and spec 12 of BRIG-239, against the local server. Each spec makes
///     its own character, which starts at map 137 (Mileth Inn Room 1), tile 4, 3. On that map, tiles 4 to 6 of row 3 are
///     open, and 6, 4 is a warp to map 200 (Mileth Inn Corridor 1).
/// </summary>
[Collection("Smoke")]
public sealed class ServerSpecs(SmokeServer server)
{
    private const int CORRIDOR_MAP_ID = 200;
    private const int WARP_X = 6;
    private const int WARP_Y = 4;
    private const byte WALK_OPCODE = 0x06;
    private const byte EMOTE_OPCODE = 0x1D;

    //a step takes 456 ms; the log writes whole milliseconds at the send
    private const double MIN_STEP_GAP_MS = 450;

    //the stutter spec: the stall, and the time of the step at which it starts
    private const int STALL_MS = 600;
    private const int STALL_AT_MS = 300;
    private const string MAIN_HUD = "main_hud";
    private const string NEW_LAYOUT = "main_hud/new_layout";
    private const string RETAIL_LAYOUT = "main_hud/retail_layout";
    private const string CHAT_BOX = "main_hud/new_layout/chat_box";
    private const string OPTIONS = "options";
    private const string DETAILS_WINDOW = "details_window";
    private const string INVENTORY_PANEL = "inventory_panel";
    private const string INVENTORY_WINDOW = "inventory_window";
    private const string MOVABLE_INVENTORY = "movable_inventory";
    private const string MOVABLE_WINDOW = "movable_inventory_window";
    private const string PAUSE_MENU = "pausemenu";

    //the windows of the retail layouts
    private static readonly string[] RetailWindows = ["status_book", "other_profile", "npc_dialogue", "social_status", "town_map_popup", "hotkey_help"];

    private const string PROFILE_NOT_SAVED = "Brigid did not save your profile text: profile.txt could not be read.";

    //the one colour of the frame of the theme spec
    private static readonly SKColor ThemeFrame = new(120, 30, 30);

    //the wait of a check that a key does not show or hide a control
    private static readonly TimeSpan Moment = TimeSpan.FromSeconds(2);

    /// <summary>Spec 2: create a character with a new name, then log in. The world shows the start map.</summary>
    [ServerSmokeFact]
    public Task CreateACharacterThenLogIn()
        => BrigidApp.RunAsync(
            server,
            async app =>
            {
                await app.EnterWorldAsNewCharacterAsync();

                var state = await app.StateAsync();
                Assert.Equal((SmokeServer.START_X, SmokeServer.START_Y), (state.PlayerX, state.PlayerY));
            });

    /// <summary>
    ///     BRIG-231: Settings of the pause menu opens Options on Gameplay, a category button shows its category, the font button
    ///     shows the next face, a click on a key section folds it, and the modal has the centre of the pause menu, which is the centre of the world.
    /// </summary>
    [ServerSmokeFact]
    public Task ThePauseMenuOpensTheOptionsCategories()
        => BrigidApp.RunAsync(
            server,
            async app =>
            {
                await app.EnterWorldAsNewCharacterAsync();
                await app.PressAsync("Q");
                var menu = await app.WaitForShownAsync(PAUSE_MENU);
                await app.ClickAsync("pausemenu/settings");
                var options = await app.WaitForShownAsync(OPTIONS);
                await app.WaitForShownAsync("options/gameplay");
                Assert.Equal(CentreOf(menu), CentreOf(options));

                await app.ClickAsync("options/categories/tab_1");
                await app.WaitForShownAsync("options/display");
                await app.WaitForHiddenAsync("options/gameplay");

                var face = (await app.WaitForShownAsync("options/display/font")).Text;
                await app.ClickAsync("options/display/font");
                await app.WaitForAsync(() => app.FindAsync("options/display/font"), font => font is { Shown: true, Text: { } text } && (text != face), "the next font face");

                await app.OpenKeybindsAsync();
                await app.FoldKeySectionAsync(0);
                await app.ClickAsync("options/close");
                await app.WaitForHiddenAsync(OPTIONS);
            });

    /// <summary>
    ///     BRIG-42: a slot key and an emote key that the player changes in the Keybinds category. The hotbar shows the new key
    ///     at once, the new key plays the emote, and the old key does not.
    /// </summary>
    [ServerSmokeFact]
    public Task AChangedSlotKeyAndEmoteKeyWorkAtOnce()
        => BrigidApp.RunAsync(
            server,
            async app =>
            {
                const string HOTBAR_KEY = "main_hud/new_layout/hotbar/slot_0/key";

                await app.EnterWorldAsNewCharacterAsync();
                Assert.Equal("1", (await app.WaitForShownAsync(HOTBAR_KEY)).Text);

                await app.PressAsync("F4");
                await app.WaitForShownAsync(OPTIONS);
                await app.OpenKeybindsAsync();

                //the slots are the fourth section: with the three before it folded, slot 1 is under its header
                await FoldAsync(0, 3);
                await ChangeAsync(4, "U");
                Assert.Equal("U", (await app.FindAsync(HOTBAR_KEY))!.Text);

                //the emotes are the seventh section, and Smile is the first of them
                await FoldAsync(3, 6);
                await ChangeAsync(7, "I");
                await app.ClickAsync("options/close");
                await app.WaitForHiddenAsync(OPTIONS);

                //the old key first: after an emote, the emote that plays would also stop it
                await app.PressAsync("D1", "ctrl");
                Assert.Null(await app.TryWaitForAsync(() => Task.FromResult(app.SentTimes(EMOTE_OPCODE)), sent => sent.Count > 0, Moment));
                await app.PressAsync("I");
                await app.WaitForAsync(() => Task.FromResult(app.SentTimes(EMOTE_OPCODE)), sent => sent.Count == 1, "the emote of the new key");

                async Task FoldAsync(int first, int end)
                {
                    for (var row = first; row < end; row++)
                        await app.FoldKeySectionAsync(row);
                }

                async Task ChangeAsync(int row, string key)
                {
                    var button = $"options/keybinds/list/KeybindRow{row}/primary";
                    await app.ClickAsync(button);
                    await app.WaitForShownAsync("keybind_capture");
                    await app.PressAsync(key);
                    await app.WaitForAsync(() => app.FindAsync("keybind_capture/status"), status => status?.Text == "OK", $"{key} to be free");
                    await app.ClickAsync("keybind_capture/set");
                    await app.WaitForHiddenAsync("keybind_capture");
                    await app.WaitForAsync(() => app.FindAsync(button), changed => changed?.Text == key, $"the row to show {key}");
                }
            });

    private static (int X, int Y) CentreOf(ControlInfo control) => (control.X + control.Width / 2, control.Y + control.Height / 2);

    /// <summary>Spec 3: an arrow key moves the player one tile.</summary>
    [ServerSmokeFact]
    public Task AnArrowKeyWalksOneTile()
        => BrigidApp.RunAsync(
            server,
            async app =>
            {
                await app.EnterWorldAsNewCharacterAsync();

                var state = await app.StepAsync("Right", 1, 0);
                Assert.Equal((SmokeServer.START_X + 1, SmokeServer.START_Y), (state.PlayerX, state.PlayerY));
            });

    /// <summary>Spec 4: a warp tile changes the map, and the client stays in the world (BRIG-180).</summary>
    [ServerSmokeFact]
    public Task AWarpChangesTheMap()
        => BrigidApp.RunAsync(
            server,
            async app =>
            {
                await app.EnterWorldAsNewCharacterAsync();
                await app.StepAsync("Right", 1, 0);
                await app.StepAsync("Right", 1, 0);

                //the warp at 6, 4: the step ends on the new map, so the spec waits for the map, not for the tile
                await app.PressUntilAsync("Down", state => state.MapId == CORRIDOR_MAP_ID, $"map {CORRIDOR_MAP_ID}");

                var corridor = await app.WaitForMapAsync(CORRIDOR_MAP_ID);
                Assert.Equal("World", corridor.Connection);
            });

    /// <summary>
    ///     Up and Down in the Dialogue window (BRIG-219), through its test puzzle, because the start room has no NPC: they move
    ///     the option, scroll the list and do not walk the player, and Enter answers.
    /// </summary>
    [ServerSmokeFact]
    public Task TheArrowKeysMoveThroughTheOptionsAndNotThePlayer()
        => BrigidApp.RunAsync(
            server,
            async app =>
            {
                const string DIALOGUE = "dialogue";

                await app.EnterWorldAsNewCharacterAsync();
                await app.PressAsync("F11");
                await app.PressAsync("P", "ctrl");
                await app.WaitForShownAsync(DIALOGUE);
                await app.PressAsync("F11");
                Assert.False((await app.FindAsync("dialogue/ok"))!.Enabled);

                //the list shows five of the eight options, and Up goes to the last one
                await app.PressAsync("Up");
                Assert.Equal("Stone 8", (await app.FindAsync("dialogue/options/option_4"))!.Text);
                Assert.True((await app.FindAsync("dialogue/ok"))!.Enabled);

                await app.PressAsync("Down");
                await app.PressAsync("Down");
                Assert.Equal("Stone 1", (await app.FindAsync("dialogue/options/option_0"))!.Text);

                await app.PressAsync("Enter");
                await app.WaitForHiddenAsync(DIALOGUE);
                await app.WaitForAsync(
                    () => Task.FromResult(app.OutputLines),
                    lines => lines.Any(line => line.EndsWith("[puzzle] option 2", StringComparison.Ordinal)),
                    "the answer of the puzzle in the log");

                //the same key walks when the window is closed, so it did not walk before
                var state = await app.StepAsync("Down", 0, 1);
                Assert.Equal((SmokeServer.START_X, SmokeServer.START_Y + 1), (state.PlayerX, state.PlayerY));
            });

    /// <summary>
    ///     The prompt of a spell (BRIG-195), through its test key, because the server sends no prompt spell yet. The key does
    ///     not type into the field, a text with the letters of HUD keys opens nothing, a letter that cannot be sent keeps the
    ///     prompt, and Enter closes it.
    /// </summary>
    [ServerSmokeFact]
    public Task TheSpellPromptTakesAText()
        => BrigidApp.RunAsync(
            server,
            async app =>
            {
                const string PROMPT = "spellprompt";
                const string TEXT = "spellprompt/field/text";

                await app.EnterWorldAsNewCharacterAsync();
                await app.PressAsync("F11");
                await app.PressAsync("K", "ctrl");
                await app.WaitForShownAsync(PROMPT);
                await app.PressAsync("F11");

                await app.TypeAsync("sag");
                await app.PressAsync("Q");
                Assert.Equal("sag", (await app.FindAsync(TEXT))!.Text);
                Assert.False((await app.FindAsync(PAUSE_MENU))!.Shown);

                await app.TypeAsync("\u6F22");
                await app.PressAsync("Enter");
                Assert.True((await app.FindAsync(PROMPT))!.Shown);

                await app.PressAsync("Back");
                await app.PressAsync("Enter");
                await app.WaitForHiddenAsync(PROMPT);
                Assert.Equal("World", (await app.StateAsync()).Connection);
            });

    /// <summary>A chat message that is too long on the wire (BRIG-244) stays in the box, and a toast says how much is too long.</summary>
    [ServerSmokeFact]
    public Task AMessageThatIsTooLongShowsAToast()
        => BrigidApp.RunAsync(
            server,
            async app =>
            {
                await app.EnterWorldAsNewCharacterAsync();
                await app.PressAsync("Enter");
                await app.TypeAsync(new string('a', 239) + "\u2026");
                await app.PressAsync("Enter");

                await app.WaitForAsync(
                    async () => await app.FindAsync($"{NEW_LAYOUT}/toasts/toast_1/line_1"),
                    line => line is { Shown: true, Text: { } text } && text.StartsWith("Too long by 2.", StringComparison.Ordinal),
                    "the toast of the message that is too long");
            });

    /// <summary>
    ///     The Report window (BRIG-229) opens from the pause menu and from Help. A title with the letters of HUD keys goes in
    ///     the title and opens nothing, a change of the kind keeps it, and the report goes to a small server of this spec.
    /// </summary>
    [ServerSmokeFact]
    public async Task AReportGoesToTheReportServer()
    {
        await using var reports = new ReportServer();

        await BrigidApp.RunAsync(
            server,
            async app =>
            {
                await app.EnterWorldAsNewCharacterAsync();
                await app.PressAsync("Q");
                await app.ClickAsync("pausemenu/report");
                await app.WaitForShownAsync("report_window");
                await app.WaitForHiddenAsync("pausemenu");

                await app.FillAsync("report_window/fields/report_title", "qswag tests");
                await app.FillAsync("report_window/fields/text", "the steps");

                //FillAsync sends text and no key, so the keys go on their own
                foreach (var key in (string[]) ["Q", "S", "W", "A", "G"])
                    await app.PressAsync(key);

                Assert.True((await app.FindAsync("report_window"))!.Shown);

                foreach (var window in (string[]) ["pausemenu", "abilities_panel", "mail_panel", "inventory_panel", "details_panel"])
                    Assert.False(Assert.IsType<ControlInfo>(await app.FindAsync(window)).Shown, window);

                await app.ChooseAsync("report_window/kind", 1);
                await app.WaitForHiddenAsync("report_window/fields/block");
                Assert.Equal("qswag tests", (await app.FindAsync("report_window/fields/report_title"))?.Text);

                //a close keeps the text, and Help opens the same window
                await app.ClickAsync("report_window/close");
                await app.WaitForHiddenAsync("report_window");
                await app.ClickAsync("main_hud/new_layout/window_buttons/help");
                await app.ClickAsync("report_button");
                await app.WaitForShownAsync("report_window");
                Assert.Equal("the steps", (await app.FindAsync("report_window/fields/text"))?.Text);

                await app.ClickAsync("report_window/send");
                await app.WaitForHiddenAsync("report_window");

                var sent = Assert.Single(reports.Received);
                Assert.Equal("qswag tests", sent["title"]!.GetValue<string>());
                Assert.Equal("the steps", sent["text"]!.GetValue<string>());
                Assert.Equal("feedback", sent["kind"]!.GetValue<string>());
                Assert.Null(sent["details"]);
            },
            environment: new Dictionary<string, string> { ["BRIGID_REPORT_URL"] = reports.Url });
    }

    /// <summary>Spec 5: Exit to Menu shows the login form, and the same character logs in again.</summary>
    [ServerSmokeFact]
    public Task ExitToMenuThenLogInAgain()
        => BrigidApp.RunAsync(
            server,
            async app =>
            {
                var character = await app.EnterWorldAsNewCharacterAsync();

                await app.ExitToMenuAsync();
                await app.LogInAsync(character, SmokeServer.START_MAP_ID);
            });

    /// <summary>
    ///     Spec 6 (BRIG-175): a focused text box keeps the keys across a map change. The focused box takes the arrow keys,
    ///     so the map change is a right-click on the warp tile. The Details window can cover that tile in the start room,
    ///     so the spec clicks first, then focuses the profile text editor and types while the player walks the three tiles
    ///     to the warp.
    /// </summary>
    [ServerSmokeFact]
    public Task AFocusedBoxKeepsTheKeysAcrossAMapChange()
        => BrigidApp.RunAsync(
            server,
            async app =>
            {
                await app.EnterWorldAsNewCharacterAsync();

                await app.ClickTileAsync(WARP_X, WARP_Y, "right");
                await app.OpenProfileEditorAsync();
                await app.FillAsync(SmokeFlows.PROFILE_TEXT, "abc");

                if ((await app.StateAsync()).MapId != SmokeServer.START_MAP_ID)
                    throw new InvalidOperationException("the map changed before the profile text box had the focus, so this run tests nothing; the walk to the warp is too short for this machine");

                await app.WaitForMapAsync(CORRIDOR_MAP_ID);
                await app.WaitForShownAsync(SmokeFlows.PROFILE_TEXT);

                await app.TypeAsync("def");
                await app.WaitForAsync(() => app.FindAsync(SmokeFlows.PROFILE_TEXT), box => box?.Text == "abcdef", "the profile text box to hold \"abcdef\"");
            });

    /// <summary>
    ///     Spec 7 (BRIG-177): a <c>profile.txt</c> that another program holds at world entry. The client enters the world,
    ///     refuses the save of the profile text, and shows one notice. The file keeps its text, and the profile text comes
    ///     back at the next login after the file is free.
    /// </summary>
    [ServerSmokeFact]
    public Task ALockedProfileTextFileAtWorldEntry()
        => BrigidApp.RunAsync(
            server,
            async app =>
            {
                var character = await app.EnterWorldAsNewCharacterAsync();
                await app.OpenProfileEditorAsync();
                await app.FillAsync(SmokeFlows.PROFILE_TEXT, "kept");
                await app.SaveProfileTextAsync();

                var profileFile = await app.ProfileFileAsync() ?? throw new InvalidOperationException("the client has no character folder in the world");
                await app.WaitForAsync(() => Task.FromResult(ReadOrEmpty(profileFile)), text => text.Contains("kept"), $"{profileFile} to hold the profile text");
                await app.ExitToMenuAsync();

                using (File.Open(profileFile, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    await app.LogInAsync(character, SmokeServer.START_MAP_ID);
                    await app.OpenProfileEditorAsync();
                    Assert.Equal(string.Empty, (await app.FindAsync(SmokeFlows.PROFILE_TEXT))?.Text);

                    await app.FillAsync(SmokeFlows.PROFILE_TEXT, "lost");
                    await app.SaveProfileTextAsync();
                    await app.WaitForAsync(app.ChatAsync, lines => lines.Any(IsProfileNotSaved), "the notice that the profile text was not saved");

                    //a second refused save shows no second notice
                    await app.OpenProfileEditorAsync();
                    await app.FillAsync(SmokeFlows.PROFILE_TEXT, "again");
                    await app.SaveProfileTextAsync();
                    Assert.Null(await app.TryWaitForAsync(app.ChatAsync, lines => lines.Count(IsProfileNotSaved) > 1, TimeSpan.FromSeconds(3)));
                }

                var text = File.ReadAllText(profileFile);
                Assert.Contains("kept", text);
                Assert.DoesNotContain("lost", text);

                await app.ExitToMenuAsync();
                await app.LogInAsync(character, SmokeServer.START_MAP_ID);
                await app.OpenProfileEditorAsync();
                await app.WaitForAsync(() => app.FindAsync(SmokeFlows.PROFILE_TEXT), box => box?.Text == "kept", "the profile text from the file after the file is free");
            });

    /// <summary>
    ///     Spec 8 (BRIG-176): the server goes away. The world screen shows "Connection lost." and stays; its OK goes to
    ///     the lobby, which is offline while the server is down. The next spec starts the server again.
    /// </summary>
    [ServerSmokeFact]
    public Task TheServerGoesAway()
        => BrigidApp.RunAsync(
            server,
            async app =>
            {
                await app.EnterWorldAsNewCharacterAsync();
                await server.StopServiceAsync();

                var message = await app.WaitForShownAsync("DisconnectPopup/message", TimeSpan.FromSeconds(30));
                Assert.Equal("Connection lost.", message.Text);

                //the client does not leave the world by itself
                Assert.Null(await app.TryWaitForAsync(app.StateAsync, state => state.Screen != "WorldScreen", TimeSpan.FromSeconds(3)));

                await app.ClickAsync("DisconnectPopup/ok");
                await app.WaitForScreenAsync("LobbyLoginScreen");
                await app.WaitForAsync(app.AlertsAsync, titles => titles.Contains("Offline"), "the Offline alert at the main menu", TimeSpan.FromSeconds(30));
            });

    /// <summary>
    ///     Spec 9 (BRIG-224): a login that the server refuses shows its error in the form, and the right password, at
    ///     once, then logs in. Each login resets the world state, also a refused one.
    /// </summary>
    [ServerSmokeFact]
    public Task AWrongPasswordThenTheRightOne()
        => BrigidApp.RunAsync(
            server,
            async app =>
            {
                var character = await app.EnterWorldAsNewCharacterAsync();
                await app.ExitToMenuAsync();

                await app.FillAsync("login/account/name", character.Name);
                //the field takes 8 characters, so a wrong password changes one of them
                var wrong = character.Password[..^1] + (character.Password[^1] == '0' ? '1' : '0');
                await app.FillAsync("login/account/password", wrong);
                await app.ClickAsync("login/log_in");

                //the form that waits shows a status line too; the refusal shows the server's text and enables Log In again
                await app.WaitForAsync(
                    async () => (await app.FindAsync("login/status"), await app.FindAsync("login/log_in")),
                    found => found.Item1 is { Shown: true, Text: { } text } && text.Contains("Incorrect password") && found.Item2 is { Enabled: true },
                    "the refused login's error",
                    TimeSpan.FromSeconds(30));

                //at once: the server drops a login within 1 s of the last one, so the client holds it (LoginSends)
                await app.LogInAsync(character, SmokeServer.START_MAP_ID);
            });

    /// <summary>
    ///     Spec 10 (BRIG-224): a second character does not show the state of the first. The first character says a line,
    ///     exits to the menu, and a new character logs in; its chat log does not hold the line.
    /// </summary>
    [ServerSmokeFact]
    public Task ASecondCharacterStartsWithNoStateOfTheFirst()
        => BrigidApp.RunAsync(
            server,
            async app =>
            {
                await app.EnterWorldAsNewCharacterAsync();

                var line = "smoke" + Guid.NewGuid().ToString("N")[..8];
                await app.PressAsync("Enter");
                await app.TypeAsync(line);
                await app.PressAsync("Enter");
                await app.WaitForAsync(app.ChatAsync, lines => lines.Any(text => text.Contains(line)), "the line in the chat log");

                await app.ExitToMenuAsync();
                await app.PressAsync("Escape");
                var second = await app.EnterWorldAsNewCharacterAsync();

                await app.WaitForAsync(app.ChatAsync, lines => lines.Count > 0, "a chat line of the second character");
                Assert.DoesNotContain(await app.ChatAsync(), text => text.Contains(line));
                Assert.Equal(second.Name, (await app.StateAsync()).PlayerName);
            });

    /// <summary>
    ///     Spec 12 (BRIG-230): the hidden chat box is a bar with the newest message, and its show button counts the messages
    ///     that the player did not see. The box shows again at the place that the player moved it to.
    /// </summary>
    [ServerSmokeFact]
    public Task AHiddenChatBoxShowsTheNewestMessageAndCountsIt()
        => BrigidApp.RunAsync(
            server,
            async app =>
            {
                await app.EnterWorldAsNewCharacterAsync();
                await app.WaitForShownAsync(CHAT_BOX);

                //the row is free between the + button and the max button
                var max = (await app.FindAsync($"{CHAT_BOX}/max_button"))!;
                var start = (await app.FindAsync(CHAT_BOX))!;
                var grab = (max.X - 4, max.Y + max.Height / 2);
                await app.DragAsync(grab, (grab.Item1 + 60, grab.Item2 - 80));
                var moved = await app.WaitForAsync(() => app.FindAsync(CHAT_BOX), box => box!.X == start.X + 60, "the chat box to move");
                Assert.Equal(start.Y - 80, moved!.Y);

                await app.ClickAsync($"{CHAT_BOX}/hide_button");
                await app.WaitForShownAsync($"{CHAT_BOX}/newest_line");
                var bar = (await app.FindAsync(CHAT_BOX))!;
                Assert.Equal((4, 632, 19), (bar.X, bar.Width, bar.Height));

                var line = "smoke" + Guid.NewGuid().ToString("N")[..8];
                await app.PressAsync("Enter");
                await app.TypeAsync(line);
                await app.PressAsync("Enter");
                await app.WaitForAsync(
                    () => app.FindAsync($"{CHAT_BOX}/newest_line"),
                    newest => newest is { Shown: true, Text: { } text } && text.Contains(line),
                    "the line in the bar");

                await app.HoverAsync($"{CHAT_BOX}/hide_button");
                await app.WaitForAsync(
                    () => app.FindAsync($"{MAIN_HUD}/hud_tooltip"),
                    tooltip => tooltip is { Shown: true, Text: { } text } && text.Contains("Chat: 1 new"),
                    "the count of the Chat tab in the tooltip");

                await app.ClickAsync($"{CHAT_BOX}/hide_button");
                await app.WaitForShownAsync($"{CHAT_BOX}/tab_chat");
                var shown = (await app.FindAsync(CHAT_BOX))!;
                Assert.Equal((moved.X, moved.Y, moved.Width, moved.Height), (shown.X, shown.Y, shown.Width, shown.Height));
            });

    /// <summary>
    ///     Spec 11 (BRIG-156): a server other than retail shows only the new HUD. The world starts on it, Shift+/ does not
    ///     change to a retail layout, F3 opens no Macros tab, / hides the HUD and shows it again, and a window key and Escape
    ///     show a hidden HUD and do no more: they open and close no window.
    /// </summary>
    [ServerSmokeFact]
    public Task AServerOtherThanRetailShowsOnlyTheNewHud()
        => BrigidApp.RunAsync(
            server,
            async app =>
            {
                await app.EnterWorldAsNewCharacterAsync();
                await app.WaitForShownAsync(MAIN_HUD);

                await app.PressAsync("OemQuestion", "shift");
                Assert.False(await app.ShowsWithinAsync(NEW_LAYOUT, shown: false, Moment), "Shift+/ hid the new HUD");
                Assert.False(await app.FindAsync(RETAIL_LAYOUT) is { Shown: true }, "Shift+/ shows a retail layout");

                //F4 opens the Options, so the check of F3 finds them
                await app.PressAsync("F3");
                Assert.False(await app.ShowsWithinAsync(OPTIONS, shown: true, Moment), "F3 opened the Options");
                await app.PressAsync("F4");
                await app.WaitForShownAsync(OPTIONS);
                await app.PressAsync("Escape");
                await app.WaitForHiddenAsync(OPTIONS);

                await app.PressAsync("OemQuestion");
                await app.WaitForHiddenAsync(MAIN_HUD);
                await app.PressAsync("OemQuestion");
                await app.WaitForShownAsync(MAIN_HUD);

                //G on a hidden HUD shows it and opens no window; G again opens the Details window
                await app.PressAsync("OemQuestion");
                await app.WaitForHiddenAsync(MAIN_HUD);
                await app.PressAsync("G");
                await app.WaitForShownAsync(MAIN_HUD);
                Assert.False(await app.ShowsWithinAsync(DETAILS_WINDOW, shown: true, Moment), "G opened the Details window on a hidden HUD");
                await app.PressAsync("G");
                await app.WaitForShownAsync(DETAILS_WINDOW);

                //G and Escape on a hidden HUD show it and close no window
                foreach (var key in new[] { "G", "Escape" })
                {
                    await app.PressAsync("OemQuestion");
                    await app.WaitForHiddenAsync(MAIN_HUD);
                    await app.PressAsync(key);
                    await app.WaitForShownAsync(DETAILS_WINDOW);
                    Assert.False(await app.ShowsWithinAsync(PAUSE_MENU, shown: true, Moment), $"{key} opened the pause menu");
                    Assert.True(await app.FindAsync(DETAILS_WINDOW) is { Shown: true }, $"{key} closed the Details window");
                }
            });

    /// <summary>
    ///     Spec 14 (BRIG-221): the Nation tab of the Community window shows the name of the nation that the server sends.
    /// </summary>
    [ServerSmokeFact]
    public Task TheNationTabShowsTheNationOfTheCharacter()
        => BrigidApp.RunAsync(
            server,
            async app =>
            {
                await app.EnterWorldAsNewCharacterAsync();
                await app.WaitForShownAsync(MAIN_HUD);
                await app.PressAsync("E");
                var window = (await app.WaitForShownAsync("community_window")).Path;
                await app.ClickAsync($"{window}/tabs/tab_2");

                await app.WaitForAsync(
                    () => app.FindAsync($"{window}/nation/nation_name"),
                    name => name is { Shown: true, Text: "Mileth" },
                    "the name of the nation");
                Assert.True(await app.FindAsync($"{window}/nation/emblem_box/emblem") is { Shown: true });
            });

    /// <summary>
    ///     Spec 12 (BRIG-239): a stutter in the middle of a route. The game catches up with a burst of updates, and the
    ///     next step still waits for the time of a step, so the server takes each step and the route goes to its end.
    /// </summary>
    [ServerSmokeFact]
    public Task ARouteGoesOnAfterAStutter()
        => BrigidApp.RunAsync(
            server,
            async app =>
            {
                await app.EnterWorldAsNewCharacterAsync();
                await app.ClickTileAsync(WARP_X, WARP_Y, "right");

                //the stutter starts late in a step, so the burst ends that step and runs most of the next one
                await app.StallAsync(walkMs: STALL_AT_MS, ms: STALL_MS);
                await app.WaitForMapAsync(CORRIDOR_MAP_ID);

                var walks = app.SentTimes(WALK_OPCODE);
                Assert.Equal(3, walks.Count);

                var gaps = walks.Zip(walks.Skip(1), (first, second) => (second - first).TotalMilliseconds).ToArray();
                Assert.All(gaps, gap => Assert.InRange(gap, MIN_STEP_GAP_MS, 5000));

                //a stall in the last step has no step after it, and would test nothing
                Assert.Contains(gaps, gap => gap >= STALL_AT_MS + STALL_MS);
            });

    /// <summary>
    ///     Spec 13 (BRIG-156): on the new HUD the keys and the buttons of the retail windows open the windows of the new HUD,
    ///     and no retail window shows. Another player and an NPC are not in the start room, so the unit tests have the
    ///     routes of the NPC dialogue.
    /// </summary>
    [ServerSmokeFact]
    public Task TheNewHudOpensNoRetailWindow()
        => BrigidApp.RunAsync(
            server,
            async app =>
            {
                await app.EnterWorldAsNewCharacterAsync();
                await app.WaitForShownAsync(MAIN_HUD);

                await OpensAsync("community_window", () => app.PressAsync("R"));
                await OpensAsync("map_window", () => app.PressAsync("T"));
                await OpensAsync("help_window", () => app.ClickAsync(NEW_LAYOUT + "/window_buttons/help"));

                //the large Help window covers the player
                await app.PressAsync("Escape");
                await app.WaitForHiddenAsync("help_window");

                var player = await app.TileAsync(SmokeServer.START_X, SmokeServer.START_Y);
                await OpensAsync(DETAILS_WINDOW, () => app.ClickAtAsync(player.X, player.Y, "left", "alt"));
                await OpensAsync("legend_window", () => app.ClickAsync(NEW_LAYOUT + "/details_panel/link_legend"));

                async Task OpensAsync(string window, Func<Task> open)
                {
                    Assert.False(await app.FindAsync(window) is { Shown: true }, $"{window} shows before its key or button");
                    await open();
                    await app.WaitForShownAsync(window);

                    //the status book opens on a reply of the server, so the check waits for it
                    Assert.False(await app.ShowsWithinAsync(RetailWindows[0], shown: true, Moment), $"{RetailWindows[0]} shows with {window}");

                    foreach (var retail in RetailWindows)
                    {
                        var found = await app.FindAsync(retail);
                        Assert.True(found is not null, $"no control is named {retail}, so this spec tests nothing");
                        Assert.False(found.Shown, $"{retail} shows with {window}");
                    }
                }
            });

    /// <summary>
    ///     Spec 14 (BRIG-156): the Manufacture window. No server opens a list, so the test list of the debug overlay opens it
    ///     and answers its steps. A opens the inventory beside the window, which takes the item, and Escape closes the list.
    /// </summary>
    [ServerSmokeFact]
    public Task TheManufactureWindowShowsAList()
        => BrigidApp.RunAsync(
            server,
            async app =>
            {
                const string WINDOW = "manufacture";

                await app.EnterWorldAsNewCharacterAsync();
                await app.PressAsync("F11");
                await app.PressAsync("N", "ctrl");
                await app.PressAsync("F11");
                await PageShowsAsync("1/3");

                await app.ClickAsync(WINDOW + "/page/next");
                await PageShowsAsync("2/3");
                await app.PressAsync("A");
                await app.WaitForShownAsync("inventory_window");
                Assert.True(await app.FindAsync(WINDOW) is { Shown: true }, "the inventory key closed the Manufacture window");

                await app.PressAsync("Escape");
                await app.WaitForHiddenAsync(WINDOW);
                Assert.True(await app.FindAsync("inventory_window") is { Shown: true }, "Escape closed the inventory too");

                Task PageShowsAsync(string page)
                    => app.WaitForAsync(() => app.FindAsync(WINDOW + "/page/value"), label => label is { Shown: true } && (label.Text == page), $"the page {page}");
            });

    /// <summary>
    ///     Spec 15 (BRIG-156): the retail layouts, which the client shows here only with BRIGID_RETAIL_LAYOUTS. Shift+/
    ///     and the layout button step through New, Regular and Mini, save each one, and close the popups of the retail layouts.
    /// </summary>
    [ServerSmokeFact]
    public Task TheRetailLayoutsStepAndAreSaved()
        => BrigidApp.RunAsync(
            server,
            async app =>
            {
                await app.EnterWorldAsNewCharacterAsync();
                await app.WaitForShownAsync(NEW_LAYOUT);

                await StepAsync("Regular", PressAsync);
                await app.WaitForShownAsync(RETAIL_LAYOUT);
                await app.WaitForHiddenAsync(NEW_LAYOUT);

                await app.PressAsync("R");
                await app.WaitForShownAsync("social_status");

                //the open picker blocks the key, but not the button
                await StepAsync("Mini", () => app.ClickAsync(RETAIL_LAYOUT + "/button_layoutstep"));
                await app.WaitForHiddenAsync("social_status");
                Assert.True(await app.FindAsync(RETAIL_LAYOUT) is { Shown: true }, "Mini does not show");

                await StepAsync("New", PressAsync);
                await app.WaitForShownAsync(NEW_LAYOUT);
                await app.WaitForHiddenAsync(RETAIL_LAYOUT);

                Task PressAsync() => app.PressAsync("OemQuestion", "shift");

                async Task StepAsync(string layout, Func<Task> step)
                {
                    await step();
                    await app.WaitForAsync(
                        () => Task.FromResult(ReadOrEmpty(Path.Combine(app.Root, "brigid.cfg"))),
                        text => text.Contains($"RetailHudLayout: {layout}"),
                        $"brigid.cfg to hold {layout}");
                }
            },
            environment: new Dictionary<string, string> { ["BRIGID_RETAIL_LAYOUTS"] = "1" });

    /// <summary>
    ///     BRIG-244: a chat line that fills the box comes back from the server with the name and all of its text. The server
    ///     puts the name before the text in one field of 255 bytes.
    /// </summary>
    [ServerSmokeFact]
    public Task AFullChatLineComesBackWhole()
        => BrigidApp.RunAsync(
            server,
            async app =>
            {
                var character = await app.EnterWorldAsNewCharacterAsync();
                var prefix = $"{character.Name}: ";
                var typed = string.Concat(Enumerable.Range(100, 100).Select(number => $"{number}-"));

                await app.PressAsync("Enter");
                await app.TypeAsync(typed);
                await app.PressAsync("Enter");

                await app.WaitForAsync(
                    app.ChatAsync,
                    lines => lines.Contains(prefix + typed[..240]),
                    "the whole chat line");
            });

    /// <summary>
    ///     BRIG-226: a theme choice in the world's Options applies at once. The open Options modal takes the frame of the new
    ///     theme, and the connection and the open Inventory window stay. The theme of this spec has a frame of one colour,
    ///     which a pixel of the window shows.
    /// </summary>
    [ServerSmokeFact]
    public Task AThemeChoiceInTheWorldAppliesAtOnce()
        => BrigidApp.RunAsync(
            server,
            async app =>
            {
                await app.EnterWorldAsNewCharacterAsync();
                await app.PressAsync("A");
                var inventory = await app.WaitForShownAsync("inventory_panel");
                await app.PressAsync("F4");
                await app.WaitForShownAsync(OPTIONS);
                await app.ClickAsync("options/categories/tab_1");
                await WaitForThemedFrameAsync(app, true);

                //the entries are Automatic, the theme and None; Automatic is the theme
                await ChooseThemeAsync(app, 2);
                await WaitForThemedFrameAsync(app, false);
                Assert.Equal(inventory, await app.FindAsync("inventory_panel"));

                await ChooseThemeAsync(app, 1);
                await WaitForThemedFrameAsync(app, true);
                Assert.Equal(inventory, await app.FindAsync("inventory_panel"));
                Assert.Equal("World", (await app.StateAsync()).Connection);
            },
            addPacks: WriteTheme);

    /// <summary>
    ///     BRIG-133: a theme file that the player drops on the window in the world installs and applies at once, a file that
    ///     is not a theme gives a message, and the - button of Options removes the theme and its file. The connection stays.
    /// </summary>
    [ServerSmokeFact]
    public Task AThemeInstallsAndGoesInTheWorld()
        => BrigidApp.RunAsync(
            server,
            async app =>
            {
                var folder = Directory.CreateDirectory(Path.Combine(app.Root, "downloads")).FullName;
                WriteTheme(folder);
                var installed = Path.Combine(app.Root, "assets", "themes", "smoke-theme.datf");

                await app.EnterWorldAsNewCharacterAsync();
                await app.PressAsync("F4");
                await app.WaitForShownAsync(OPTIONS);
                await app.ClickAsync("options/categories/tab_1");

                var text = Path.Combine(folder, "notes.txt");
                File.WriteAllText(text, "not a theme");
                await app.DropAsync(text);
                await app.WaitForShownAsync("themenotice");
                await app.ClickAsync("themenotice/ok");
                await app.WaitForHiddenAsync("themenotice");
                await WaitForThemedFrameAsync(app, false);

                await app.DropAsync(Path.Combine(folder, "smoke-theme.datf"));
                await WaitForThemedFrameAsync(app, true);
                Assert.True(File.Exists(installed));

                await app.ClickAsync((await app.WaitForShownAsync("theme")).Path + "/remove");
                await app.WaitForShownAsync("removetheme");
                await app.ClickAsync("removetheme/ok");
                await WaitForThemedFrameAsync(app, false);
                Assert.False(File.Exists(installed));
                Assert.Equal("World", (await app.StateAsync()).Connection);
            });

    private static async Task ChooseThemeAsync(BrigidApp app, int entry)
        => await app.ChooseAsync((await app.WaitForShownAsync("theme")).Path + "/choice", entry);

    private static async Task WaitForThemedFrameAsync(BrigidApp app, bool themed)
    {
        var options = await app.WaitForShownAsync(OPTIONS);

        await app.WaitForAsync(
            async () =>
            {
                using var window = SKBitmap.Decode(await app.ScreenshotAsync());

                return window.GetPixel((options.X + 3) * window.Width / 640, (options.Y + 3) * window.Height / 480);
            },
            pixel => pixel == ThemeFrame == themed,
            themed ? "the frame of the theme" : "the flat frame");
    }

    internal static void WriteTheme(string assets)
    {
        //48 by 48 px of ThemeFrame
        const string FRAME = "iVBORw0KGgoAAAANSUhEUgAAADAAAAAwCAIAAADYYG7QAAAAOUlEQVR42u3OMQ0AAAgDsCmZTuTjgnA0qYBm2lciJCQkJCQkJCQkJCQkJCQkJCQkJCQkJCQkJHQXWjACVFsrgOlYAAAAAElFTkSuQmCC";
        using var pack = ZipFile.Open(Path.Combine(assets, "smoke-theme.datf"), ZipArchiveMode.Create);
        Write("_manifest.json", """{ "schema_version": 1, "pack_id": "smoke-theme", "pack_version": "1.0.0", "content_type": "ui_theme" }"""u8);
        Write("theme.json", """{ "parts": { "frame.panel": { "file": "frame.png", "slice": [11, 11, 11, 11] } } }"""u8);
        Write("frame.png", Convert.FromBase64String(FRAME));

        void Write(string name, ReadOnlySpan<byte> bytes)
        {
            using var stream = pack.CreateEntry(name).Open();
            stream.Write(bytes);
        }
    }

    /// <summary>
    ///     BRIG-220: the view button of the Inventory window changes the slots to the list, and the movable inventory shows
    ///     the same view. A new character has no items, so the list says so.
    /// </summary>
    [ServerSmokeFact]
    public Task TheInventoryShowsAsAListInBothOfItsForms()
        => BrigidApp.RunAsync(
            server,
            async app =>
            {
                await app.EnterWorldAsNewCharacterAsync();
                await app.PressAsync("A");
                var panel = (await app.WaitForShownAsync(INVENTORY_PANEL)).Path;
                var items = (await app.WaitForShownAsync(INVENTORY_WINDOW)).Path;
                await app.WaitForShownAsync($"{items}/slot_1");

                await app.ClickAsync($"{panel}/view");
                await app.WaitForShownAsync($"{items}/empty_hint");
                await app.WaitForHiddenAsync($"{items}/slot_1");

                await app.ClickAsync($"{panel}/float");
                var movable = (await app.WaitForShownAsync(MOVABLE_INVENTORY)).Path;
                await app.WaitForShownAsync($"{movable}/empty_hint");

                await app.ClickAsync($"{movable}/view");
                await app.WaitForShownAsync($"{movable}/slot_1");

                //the panel has the view of the window
                await app.ClickAsync($"{(await app.WaitForShownAsync(MOVABLE_WINDOW)).Path}/dock");
                await app.WaitForHiddenAsync($"{movable}/slot_1");
                await app.WaitForShownAsync($"{items}/slot_1");
            });

    private static bool IsProfileNotSaved(string line) => line.StartsWith(PROFILE_NOT_SAVED, StringComparison.Ordinal);

    //the client can hold the file for a moment while it writes it
    private static string ReadOrEmpty(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : string.Empty;
        } catch (IOException)
        {
            return string.Empty;
        }
    }
}
