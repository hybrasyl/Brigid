using Xunit;
using static Brigid.SmokeTests.TestWorld;

namespace Brigid.SmokeTests;

/// <summary>
///     The specs of the test realm (BRIG-248): items, abilities, NPCs and stats, against the local server and the
///     pinned ceridwen commit. Each spec makes its own character and takes what it needs from the setup tiles.
/// </summary>
[Collection("Smoke")]
public sealed class RealmSpecs(SmokeServer server)
{
    private const string INVENTORY = "inventory_window";
    private const string EQUIPMENT = "equipment_window";
    private const string ABILITIES = "abilities_window";
    private const string HOTBAR = "hotbar";
    private const string MERCHANT = "merchant_window";
    private const string VAULT = "vault_window";
    private const string NPC_LIST = "npc_list_window";
    private const string DIALOGUE = "dialogue";
    private const string DIALOGUE_TEXT = DIALOGUE + "/text/flow/beside";
    private const string RETAIL_DIALOGUE = "npc_dialogue";
    private const string NPC_GOLD = "npcgoldamount";
    private const string EFFECT_BAR = "main_hud/new_layout/effect_bar";
    private const string PLAYER_MENU = "aislingmenu";
    private const string GROUP_FRAMES = "main_hud/new_layout/group_frames";

    //the box of the Settings tab that lets other players ask for a group
    private const string GROUP_OPEN = "setting_12";

    //the pursuits of the Smokehexer
    private const string CONDITIONS = "Conditions";
    private const string PROHIBITIONS = "Prohibitions";

    //the server refuses a packet of a player whose condition does not permit it
    private const string STATE_REFUSAL = "It cannot be done in your current state.";

    private const byte CAST_OPCODE = 0x0F;
    private const byte BEGIN_CHANT_OPCODE = 0x4D;

    //the tiles of the realm's map file
    private static readonly (int X, int Y) Arrival = (20, 20);
    private static readonly (int X, int Y) Dummy = (17, 20);
    private static readonly (int X, int Y) Vendor = (18, 17);
    private static readonly (int X, int Y) Banker = (20, 16);
    private static readonly (int X, int Y) Trainer = (16, 18);
    private static readonly (int X, int Y) Talker = (22, 17);
    private static readonly (int X, int Y) Hexer = (23, 20);

    //more than the three lines of Smoke Chant take, for the check that a stopped chant casts nothing
    private static readonly TimeSpan ChantTime = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan CastInterval = TimeSpan.FromMilliseconds(600);

    /// <summary>A drag puts boots on, takes them off, and drops them on the ground, and B picks them up again.</summary>
    [ServerSmokeFact]
    public Task ADragEquipsUnequipsAndDropsAnItem()
        => InRealmAsync(
            async app =>
            {
                var player = await app.TakeItemsAsync();
                await app.PressAsync("A");
                await app.PressAsync("G", "shift");
                var inventory = await app.WaitForShownAsync(INVENTORY);
                var equipment = await app.WaitForShownAsync(EQUIPMENT);

                await app.DragAsync($"{inventory.Path}/slot_{SlotOf(player, BOOTS)}", $"{equipment.Path}/slot_boots");
                await app.WaitForPlayerAsync(now => (now.Equipment.GetValueOrDefault("Boots") == BOOTS) && (now.CountOf(BOOTS) == 0), "the boots on");

                await app.DragAsync($"{equipment.Path}/slot_boots", $"{inventory.Path}/slot_20");
                player = await app.WaitForPlayerAsync(now => !now.Equipment.ContainsKey("Boots") && (now.CountOf(BOOTS) == 1), "the boots off");

                await app.PressAsync("G", "shift");
                await app.WaitForHiddenAsync(EQUIPMENT);
                await app.DragToTileAsync($"{inventory.Path}/slot_{SlotOf(player, BOOTS)}", Arrival.X, Arrival.Y);
                await app.WaitForPlayerAsync(now => now.CountOf(BOOTS) == 0, "the boots on the ground");

                await app.PressAsync("B");
                await app.WaitForPlayerAsync(now => now.CountOf(BOOTS) == 1, "the boots again");
            });

    /// <summary>
    ///     A row of the list view of the inventory takes each action of the grid: a drag equips, swaps and drops, and a
    ///     double click uses. The movable window shows the list too.
    /// </summary>
    [ServerSmokeFact]
    public Task TheInventoryListTakesTheActionsOfTheGrid()
        => InRealmAsync(
            async app =>
            {
                var player = await app.TakeItemsAsync();
                await app.PressAsync("A");
                await app.PressAsync("G", "shift");
                var inventory = (await app.WaitForShownAsync(INVENTORY)).Path;
                var panel = (await app.WaitForShownAsync("inventory_panel")).Path;
                var equipment = (await app.WaitForShownAsync(EQUIPMENT)).Path;
                await app.ClickAsync($"{panel}/view");
                await app.WaitForHiddenAsync($"{inventory}/slot_30");

                var bootsRow = $"{inventory}/slot_{SlotOf(player, BOOTS)}";
                await app.DragAsync(bootsRow, $"{equipment}/slot_boots");
                await app.WaitForPlayerAsync(now => (now.Equipment.GetValueOrDefault("Boots") == BOOTS) && (now.CountOf(BOOTS) == 0), "the boots on");
                await app.WaitForHiddenAsync(bootsRow);

                await app.DragAsync($"{equipment}/slot_boots", inventory);
                player = await app.WaitForPlayerAsync(now => !now.Equipment.ContainsKey("Boots") && (now.CountOf(BOOTS) == 1), "the boots off");

                var food = SlotOf(player, SAUSAGES);
                await app.DragAsync($"{inventory}/slot_{SlotOf(player, BOOTS)}", $"{inventory}/slot_{food}");
                player = await app.WaitForPlayerAsync(
                    now => (now.CountOf(BOOTS) == 1) && (now.CountOf(SAUSAGES) == 5) && (SlotOf(now, BOOTS) == food),
                    "the swap");

                await app.DoubleClickAsync($"{inventory}/slot_{SlotOf(player, SAUSAGES)}");
                await app.WaitForPlayerAsync(now => now.CountOf(SAUSAGES) == 4, "a sausage used");

                await app.PressAsync("G", "shift");
                await app.WaitForHiddenAsync(EQUIPMENT);
                await app.ClickAsync($"{panel}/float");
                var movable = (await app.WaitForShownAsync("movable_inventory")).Path;
                await app.WaitForShownAsync($"{movable}/slot_{SlotOf(player, SAUSAGES)}");
                await app.WaitForHiddenAsync($"{movable}/slot_30");
                await app.ClickAsync($"{(await app.WaitForShownAsync("movable_inventory_window")).Path}/dock");
                await app.WaitForShownAsync(INVENTORY);

                await app.DragToTileAsync($"{inventory}/slot_{SlotOf(player, BOOTS)}", Arrival.X, Arrival.Y);
                await app.WaitForPlayerAsync(now => now.CountOf(BOOTS) == 0, "the boots on the ground");
            });

    /// <summary>A skill dragged to the hotbar is used by its number key, and its cooldown starts.</summary>
    [ServerSmokeFact]
    public Task AHotbarKeyUsesASkillAndStartsItsCooldown()
        => InRealmAsync(
            async app =>
            {
                await app.TakeAbilitiesAsync();
                await PutOnHotbarAsync(app, STRIKE, 0);
                await app.PressAsync("D1");
                await app.WaitForPlayerAsync(now => now.Skills.Single(skill => skill.Name == STRIKE).CooldownMs > 0, "the cooldown");
            });

    /// <summary>
    ///     A spell waits for a target and goes at the click. A spell with lines goes after its lines, and a step stops it.
    /// </summary>
    [ServerSmokeFact]
    public Task ASpellGoesAtItsTargetAndAStepStopsAChant()
        => InRealmAsync(
            async app =>
            {
                await app.TakeAbilitiesAsync();
                await PutOnHotbarAsync(app, BOLT, 0);
                await PutOnHotbarAsync(app, CHANT, 1);
                await app.PressAsync("S");
                await app.WaitForHiddenAsync(ABILITIES);

                await app.PressAsync("D1");
                Assert.Empty(app.SentTimes(CAST_OPCODE));
                await app.ClickTileAsync(Dummy.X, Dummy.Y);
                await SendsAsync(CAST_OPCODE, 1);

                await app.PressAsync("D2");
                await app.ClickTileAsync(Dummy.X, Dummy.Y);
                await SendsAsync(CAST_OPCODE, 2);

                await app.PressAsync("D2");
                await app.ClickTileAsync(Dummy.X, Dummy.Y);
                await SendsAsync(BEGIN_CHANT_OPCODE, 2);
                await app.StepAsync("Right", 1, 0);
                await Task.Delay(ChantTime);
                Assert.Equal(2, app.SentTimes(CAST_OPCODE).Count);

                Task SendsAsync(byte opcode, int count)
                    => app.WaitForAsync(() => Task.FromResult(app.SentTimes(opcode)), times => times.Count == count, $"packet 0x{opcode:X2} number {count}");
            });

    /// <summary>A double click in the shop buys. A double click in the inventory sells, and so does a drop on the Sell tab.</summary>
    [ServerSmokeFact]
    public Task TheMerchantBuysAndSells()
        => InRealmAsync(
            async app =>
            {
                var player = await app.TakeItemsAsync();
                await ClickNpcAsync(app, Vendor, DIALOGUE);
                await PickAsync(app, "Buy");
                var shop = await app.WaitForShownAsync(MERCHANT);
                await app.ClickAsync($"{shop.Path}/browser/category_1");
                await app.DoubleClickAsync(await RowAsync(app, $"{shop.Path}/browser", "stock", BOOTS));
                var bought = await app.WaitForPlayerAsync(now => (now.CountOf(BOOTS) == 2) && (now.Gold < player.Gold), "the second boots");

                await app.ClickAsync($"{shop.Path}/tabs/tab_1");

                //before the Sell list of the server comes, a double click on an item uses it
                await app.WaitForShownAsync($"{shop.Path}/sold_header");
                var inventory = await app.WaitForShownAsync(INVENTORY);
                await app.DoubleClickAsync($"{inventory.Path}/slot_{SlotOf(bought, BOOTS)}");
                await PickAsync(app, "Yes");
                var sold = await app.WaitForPlayerAsync(now => (now.CountOf(BOOTS) == 1) && (now.Gold > bought.Gold), "one of the boots sold");

                //the thanks of the merchant cover the window
                await app.ClickAsync($"{DIALOGUE}/close");
                await app.WaitForHiddenAsync(DIALOGUE);
                await app.DragAsync($"{inventory.Path}/slot_{SlotOf(sold, BOOTS)}", shop.Path);
                await PickAsync(app, "Yes");
                await app.WaitForPlayerAsync(now => (now.CountOf(BOOTS) == 0) && (now.Gold > sold.Gold), "the last boots sold");
            });

    /// <summary>A double click in the list of a trainer learns the skill, after the two questions of the server, and pays its price.</summary>
    [ServerSmokeFact]
    public Task ATrainerTeachesASkill()
        => InRealmAsync(
            async app =>
            {
                var player = await app.TakeItemsAsync();
                await ClickNpcAsync(app, Trainer, DIALOGUE);
                await PickAsync(app, "Learn Skill");
                var list = await app.WaitForShownAsync(NPC_LIST);
                await app.DoubleClickAsync(await RowAsync(app, list.Path, "entry", LESSON));
                await PickAsync(app, "Yes");
                await app.WaitForAsync(() => app.FindAsync(DIALOGUE_TEXT), text => text?.Text?.Contains("100 coins") == true, "the price of the skill");
                await PickAsync(app, "Yes");
                await app.WaitForPlayerAsync(now => now.Skills.Any(skill => skill.Name == LESSON) && (now.Gold == player.Gold - 100), "the skill of the trainer");
            });

    /// <summary>The Vault takes an item and gold, and gives them back.</summary>
    [ServerSmokeFact]
    public Task TheVaultKeepsAnItemAndGold()
        => InRealmAsync(
            async app =>
            {
                var player = await app.TakeItemsAsync();
                await ClickNpcAsync(app, Banker, DIALOGUE);
                await PickAsync(app, "Deposit Item");
                var vault = await app.WaitForShownAsync(VAULT);
                var inventory = await app.WaitForShownAsync(INVENTORY);

                await app.DoubleClickAsync($"{inventory.Path}/slot_{SlotOf(player, BOOTS)}");
                await app.WaitForPlayerAsync(now => now.CountOf(BOOTS) == 0, "the boots in the vault");
                await app.DoubleClickAsync(await RowAsync(app, $"{vault.Path}/browser", "items", BOOTS));

                //the bank takes a fee for the item
                player = await app.WaitForPlayerAsync(now => now.CountOf(BOOTS) == 1, "the boots from the vault");

                await GoldAsync("deposit_gold", "400");
                await app.WaitForPlayerAsync(now => now.Gold == player.Gold - 400, "400 gold in the vault");
                await GoldAsync("withdraw_gold", "150");
                await app.WaitForPlayerAsync(now => now.Gold == player.Gold - 250, "150 gold from the vault");

                async Task GoldAsync(string button, string amount)
                {
                    var path = "main_hud/new_layout/vault_panel/" + button;
                    await app.WaitForAsync(() => app.FindAsync(path), found => found is { Shown: true, Enabled: true }, $"{button} to be ready");
                    await app.ClickAsync(path);
                    await app.WaitForShownAsync(NPC_GOLD);
                    await app.FillAsync($"{NPC_GOLD}/field/amount", amount);
                    await app.ClickAsync($"{NPC_GOLD}/ok");
                    await app.WaitForHiddenAsync(NPC_GOLD);
                }
            });

    /// <summary>Pages, options picked with the arrow keys and a text answer go through the Dialogue window, and through the retail dialogue.</summary>
    [ServerSmokeTheory]
    [InlineData("New", 0)]
    [InlineData("Regular", 1)]
    [InlineData("Mini", 2)]
    public Task EachDialogueTypeAnswers(string layout, int steps)
        => InRealmAsync(
            async app =>
            {
                var retail = steps > 0;
                var dialogue = retail ? RETAIL_DIALOGUE : DIALOGUE;
                var frame = retail ? RETAIL_DIALOGUE + "/frame" : DIALOGUE;
                var text = retail ? frame + "/text" : DIALOGUE_TEXT;

                //Shift+/ steps New, Regular, Mini
                for (var step = 0; step < steps; step++)
                    await app.NextLayoutAsync();

                if (retail)
                    await app.WaitForSavedLayoutAsync(layout);

                await OpenAsync("Pages");
                await SaysAsync("The first page.");
                await app.ClickAsync($"{frame}/next");
                await SaysAsync("The second page.");
                await app.ClickAsync($"{frame}/previous");
                await SaysAsync("The first page.");
                await app.ClickAsync($"{frame}/close");
                await app.WaitForHiddenAsync(dialogue);

                await OpenAsync("Choices");
                await RowAsync(app, $"{dialogue}/options", "option", "Blue", retail ? "/text" : "");
                await app.PressAsync("Down");
                await app.PressAsync("Enter");
                await app.WaitForAsync(app.ChatAsync, lines => lines.Any(line => line.Contains("smoke: blue")), "the answer Blue");

                await OpenAsync("Question");
                await SaysAsync("What is your quest?");
                await app.TypeAsync("grail");
                await app.PressAsync("Enter");
                await app.WaitForAsync(app.ChatAsync, lines => lines.Any(line => line.Contains("smoke: grail")), "the typed answer");

                async Task OpenAsync(string pursuit)
                {
                    await ClickNpcAsync(app, Talker, dialogue);
                    await PickAsync(app, pursuit, dialogue);
                }

                Task SaysAsync(string page)
                    => app.WaitForAsync(() => app.FindAsync(text), found => found?.Text?.Contains(page) == true, $"\"{page}\"");
            },
            SmokeFlows.RetailLayouts);

    /// <summary>The Details window sends a stat point at Confirm, and a point that is taken back does not go.</summary>
    [ServerSmokeFact]
    public Task ConfirmRaisesAStat()
        => InRealmAsync(
            async app =>
            {
                var before = await app.TakeExperienceAsync();
                await app.PressAsync("G");
                var details = (await app.WaitForShownAsync("details_window")).Path;
                await app.ClickAsync($"{details}/raise_str");
                await app.ClickAsync($"{details}/raise_dex");
                await app.ClickAsync($"{details}/lower_dex");
                await app.ClickAsync($"{details}/confirm");
                var after = await app.WaitForPlayerAsync(now => now.Str == before.Str + 1, "one more Str");
                Assert.Equal(before.Points - 1, after.Points);
            });

    /// <summary>
    ///     Two clients trade: an item dropped on the other player starts the trade, and the item goes over when both accept.
    ///     The first client has the Trade window. The second is on a retail layout: the classic window shows, and the
    ///     Inventory tab opens at its normal size.
    /// </summary>
    [ServerSmokeFact]
    public Task TwoPlayersTradeAnItem()
        => InRealmAsync(
            async first =>
            {
                var player = await first.TakeItemsAsync();
                await first.StepAsync("Right", 1, 0);

                await InRealmAsync(
                    async second =>
                    {
                        await second.NextLayoutAsync();
                        var area = await second.WaitForShownAsync("tab_area");
                        await second.PressAsync("S");
                        await second.WaitForHiddenAsync("inventory_tab");

                        await first.PressAsync("A");
                        var inventory = await first.WaitForShownAsync(INVENTORY);
                        await first.DragToTileAsync($"{inventory.Path}/slot_{SlotOf(player, BOOTS)}", Arrival.X, Arrival.Y);

                        await first.WaitForShownAsync("trade");
                        await second.WaitForShownAsync("exchange");
                        await second.WaitForShownAsync("inventory_tab");
                        Assert.Equal(area with { Path = "" }, (await second.FindAsync("tab_area"))! with { Path = "" });

                        await second.ClickAsync("exchange/accept");
                        await first.ClickAsync((await first.WaitForShownAsync("trade")).Path + "/accept");

                        await second.WaitForPlayerAsync(now => now.CountOf(BOOTS) == 1, "the boots of the first player");
                        await first.WaitForPlayerAsync(now => now.CountOf(BOOTS) == 0, "the boots gone");
                        await second.WaitForHiddenAsync("exchange");
                        await first.WaitForHiddenAsync("trade");
                    },
                    SmokeFlows.RetailLayouts,
                    nameof(TwoPlayersTradeAnItem) + "-second");
            });

    /// <summary>An item on the hotbar is used by its number key, one of the stack at each press.</summary>
    [ServerSmokeFact]
    public Task AHotbarKeyUsesAnItemOfAStack()
        => InRealmAsync(
            async app =>
            {
                var player = await app.TakeItemsAsync();
                await app.PressAsync("A");
                var inventory = await app.WaitForShownAsync(INVENTORY);
                var hotbar = await app.WaitForShownAsync(HOTBAR);
                await app.DragAsync($"{inventory.Path}/slot_{SlotOf(player, SAUSAGES)}", $"{hotbar.Path}/slot_0");

                await app.PressAsync("D1");
                await app.WaitForPlayerAsync(now => now.CountOf(SAUSAGES) == 4, "four sausages");
                await app.PressAsync("D1");
                await app.WaitForPlayerAsync(now => now.CountOf(SAUSAGES) == 3, "three sausages");
            });

    /// <summary>
    ///     The effect bar shows a status with the part of its time that has gone. A status that ends closes the gap, and a
    ///     status that the player has already gets no second icon.
    /// </summary>
    [ServerSmokeFact]
    public Task TheEffectBarShowsTheStatuses()
        => InRealmAsync(
            async app =>
            {
                await HexAsync(app, CONDITIONS, "Short Root");
                await ShowsAsync("13 5/6", null);
                await HexAsync(app, CONDITIONS, "Mute");
                await ShowsAsync("13 5/6", "7 0/6");
                await ShowsAsync("7 0/6", null);
                await app.StepAsync("Right", 1, 0);

                await HexAsync(app, CONDITIONS, "Mute");
                await HexAsync(app, CONDITIONS, "Blind");
                await app.WaitForAsync(IconsAsync, icons => icons.SequenceEqual(["7", "1"]), "the icons of Mute and Blind");

                Task ShowsAsync(params string?[] slots)
                    => app.WaitForAsync(SlotsAsync, shown => shown.SequenceEqual(slots.OfType<string>()), $"the effects {string.Join(", ", slots.OfType<string>())}");

                async Task<string[]> IconsAsync() => (await SlotsAsync()).Select(slot => slot.Split(' ')[0]).ToArray();

                async Task<IReadOnlyList<string>> SlotsAsync()
                {
                    var shown = new List<string>();

                    for (var slot = 0; slot < 3; slot++)
                        if (await app.FindAsync($"{EFFECT_BAR}/effect_{slot}") is { Shown: true, Text: { } text })
                            shown.Add(text);

                    return shown;
                }
            });

    /// <summary>Mute stops a spell, Root stops a step, Blind reaches the client, and Sleep stops a click. The client says why.</summary>
    [ServerSmokeFact]
    public Task AConditionStopsThePlayer()
        => InRealmAsync(
            async app =>
            {
                await app.TakeAbilitiesAsync();
                await PutOnHotbarAsync(app, BAREFOOT, 0);
                await app.PressAsync("S");
                await app.WaitForHiddenAsync(ABILITIES);

                await HexAsync(app, CONDITIONS, "Mute");
                await RefusesAsync(app, "You try to speak, but cannot.", () => app.PressAsync("D1"));
                Assert.Equal(0, CooldownOf(await app.PlayerAsync(), BAREFOOT));

                await HexAsync(app, CONDITIONS, "Root");
                await RefusesAsync(app, STATE_REFUSAL, () => app.PressUntilAsync("Up", state => state.PlayerY != Arrival.Y, "a step that starts"));
                await app.WaitForAsync(app.StateAsync, state => (state.PlayerX, state.PlayerY) == Arrival, "the player back at the arrival tile");

                Assert.False((await app.PlayerAsync()).Blind);
                await HexAsync(app, CONDITIONS, "Blind");
                await app.WaitForPlayerAsync(now => now.Blind, "a blind player");

                await HexAsync(app, CONDITIONS, "Sleep");
                await RefusesAsync(app, STATE_REFUSAL, () => ClickOccupiedAsync(app, Hexer));
                Assert.NotEqual(true, (await app.FindAsync(DIALOGUE))?.Shown);
            });

    /// <summary>Each prohibition stops its own action only, and the client says why.</summary>
    [ServerSmokeFact]
    public Task AProhibitionStopsItsAction()
        => InRealmAsync(
            async app =>
            {
                var player = await app.TakeItemsAsync();
                var name = (await app.StateAsync()).PlayerName!;

                await SayAsync("a first word");
                await HeardAsync("a first word");
                await HexAsync(app, PROHIBITIONS, "Speech");
                await RefusesAsync(app, "You try to speak, but nothing happens.", () => SayAsync("a lost word"));

                await ShoutAsync("a first shout");
                await HeardAsync("a first shout");
                await HexAsync(app, PROHIBITIONS, "Shout");
                await RefusesAsync(app, "You try to shout, but nothing happens.", () => ShoutAsync("a lost shout"));

                await WhisperAsync("a first whisper");
                await HeardAsync("a first whisper");
                await HexAsync(app, PROHIBITIONS, "Whisper");
                await RefusesAsync(app, "You concentrate, but nothing happens.", () => WhisperAsync("a lost whisper"));
                Assert.DoesNotContain(await app.ChatAsync(), line => line.Contains("a lost"));

                //the inventory covers the Smokehexer
                await HexAsync(app, PROHIBITIONS, "Equipment");
                await app.PressAsync("A");
                var inventory = await app.WaitForShownAsync(INVENTORY);
                await RefusesAsync(app, "A strange force prevents you from wielding it.", () => UseAsync(BOOTS));
                await UseAsync(SAUSAGES);
                await app.WaitForPlayerAsync(now => now.CountOf(SAUSAGES) == 4, "four sausages");

                await app.PressAsync("A");
                await app.WaitForHiddenAsync(INVENTORY);
                await HexAsync(app, PROHIBITIONS, "Items");
                await app.PressAsync("A");
                await app.WaitForShownAsync(INVENTORY);
                await RefusesAsync(app, "A strange force prevents you.", () => UseAsync(SAUSAGES));
                var after = await app.PlayerAsync();
                Assert.Equal((4, 1), (after.CountOf(SAUSAGES), after.CountOf(BOOTS)));

                Task UseAsync(string item) => app.DoubleClickAsync($"{inventory.Path}/slot_{SlotOf(player, item)}");

                Task HeardAsync(string text) => app.WaitForAsync(app.ChatAsync, lines => lines.Any(line => line.Contains(text)), $"\"{text}\" in the chat");

                Task SayAsync(string text) => WriteAsync("Enter", text);

                Task ShoutAsync(string text) => WriteAsync("D1", text, "shift");

                async Task WhisperAsync(string text)
                {
                    await WriteAsync("OemQuotes", name, "shift");
                    await app.TypeAsync(text);
                    await app.PressAsync("Enter");
                }

                async Task WriteAsync(string key, string text, params string[] mods)
                {
                    await app.PressAsync(key, mods);
                    await app.TypeAsync(text);
                    await app.PressAsync("Enter");
                }
            });

    /// <summary>A spell that needs boots on, or off, goes only then. The client shows the reason of the server, and no cooldown starts.</summary>
    [ServerSmokeFact]
    public Task ASpellNeedsItsEquipment()
        => InRealmAsync(
            async app =>
            {
                await app.TakeItemsAsync();
                await app.TakeAbilitiesAsync();
                await PutOnHotbarAsync(app, SHOD, 0);
                await PutOnHotbarAsync(app, BAREFOOT, 1);
                await app.PressAsync("S");
                await app.WaitForHiddenAsync(ABILITIES);
                await app.PressAsync("A");
                await app.PressAsync("G", "shift");
                var inventory = await app.WaitForShownAsync(INVENTORY);
                var equipment = await app.WaitForShownAsync(EQUIPMENT);

                await RefusesAsync(app, "err_require_slot", () => CastAsync(app, "D1"));
                Assert.Equal(0, CooldownOf(await app.PlayerAsync(), SHOD));

                await app.DoubleClickAsync($"{inventory.Path}/slot_{SlotOf(await app.PlayerAsync(), BOOTS)}");
                await app.WaitForPlayerAsync(now => now.Equipment.ContainsKey("Boots"), "the boots on");
                await RefusesAsync(app, "err_forbid_slot", () => CastAsync(app, "D2"));
                Assert.Equal(0, CooldownOf(await app.PlayerAsync(), BAREFOOT));
                await CastAsync(app, "D1");
                await app.WaitForPlayerAsync(now => CooldownOf(now, SHOD) > 0, $"the cooldown of {SHOD}");

                await app.DoubleClickAsync($"{equipment.Path}/slot_boots");
                await app.WaitForPlayerAsync(now => !now.Equipment.ContainsKey("Boots"), "the boots off");
                await CastAsync(app, "D2");
                await app.WaitForPlayerAsync(now => CooldownOf(now, BAREFOOT) > 0, $"the cooldown of {BAREFOOT}");
            });

    /// <summary>
    ///     Two clients: the player menu opens the Inspect window of the other player and asks for a group. Each client then
    ///     shows the frame of its mate, until the leader kicks the other player.
    /// </summary>
    [ServerSmokeFact]
    public Task TwoPlayersInspectAndGroup()
        => InRealmAsync(
            async first =>
            {
                await first.StepAsync("Right", 1, 0);
                var firstName = (await first.StateAsync()).PlayerName!;

                await InRealmAsync(
                    async second =>
                    {
                        var secondName = (await second.StateAsync()).PlayerName!;

                        await PickInMenuAsync("inspect");
                        var inspect = await first.WaitForShownAsync("inspect_window");
                        await first.WaitForAsync(() => first.FindAsync($"{inspect.Path}/name"), found => found?.Text == secondName, "the name of the second player");
                        await first.PressAsync("Escape");
                        await first.WaitForHiddenAsync("inspect_window");

                        //the group of a new character is closed
                        await RefusesAsync(first, "is not accepting group invitations.", () => PickInMenuAsync("group request"));
                        await second.PressAsync("F4");
                        await second.ClickAsync(GROUP_OPEN);
                        await second.PressAsync("Escape");
                        await second.WaitForHiddenAsync("options");

                        await PickInMenuAsync("group request");
                        await second.ClickAsync("GroupInvitePopup/ok");
                        await ShowsMateAsync(first, secondName);
                        await ShowsMateAsync(second, firstName);

                        await PickInMenuAsync("kick");
                        await first.WaitForHiddenAsync($"{GROUP_FRAMES}/frame_0");
                        await second.WaitForHiddenAsync($"{GROUP_FRAMES}/frame_0");
                    },
                    testName: nameof(TwoPlayersInspectAndGroup) + "-second");

                async Task PickInMenuAsync(string entry)
                {
                    var tile = await first.TileAsync(Arrival.X, Arrival.Y);
                    await first.ClickAtAsync(tile.X, tile.Y, "left", "ctrl");
                    await first.WaitForShownAsync(PLAYER_MENU);
                    await first.ClickAsync(await RowAsync(first, PLAYER_MENU, "entry", entry, ""));
                    await first.WaitForHiddenAsync(PLAYER_MENU);
                }

                static async Task ShowsMateAsync(BrigidApp app, string mate)
                {
                    await app.WaitForShownAsync($"{GROUP_FRAMES}/frame_0");
                    await app.WaitForAsync(() => app.FindAsync($"{GROUP_FRAMES}/frame_0/name"), found => found?.Text == mate, $"the frame of {mate}");
                }
            });

    private Task InRealmAsync(Func<BrigidApp, Task> body, IReadOnlyDictionary<string, string>? environment = null, [System.Runtime.CompilerServices.CallerMemberName] string testName = "")
        => BrigidApp.RunAsync(
            server,
            async app =>
            {
                await app.EnterRealmAsNewCharacterAsync();
                await body(app);
            },
            testName,
            environment);

    private static int SlotOf(PlayerInfo player, string item) => player.Inventory.First(found => found.Name == item).Slot;

    private static float CooldownOf(PlayerInfo player, string spell) => player.Spells.Single(found => found.Name == spell).CooldownMs;

    //presses the hotbar key of a spell; the server drops a cast that comes less than 500 ms after the last one
    private static async Task CastAsync(BrigidApp app, string key)
    {
        await Task.Delay(CastInterval);
        await app.PressAsync(key);
    }

    //takes a status from the Smokehexer, whose menu shows again after a pick
    private static async Task HexAsync(BrigidApp app, string pursuit, string status)
    {
        await ClickNpcAsync(app, Hexer, DIALOGUE);
        await PickAsync(app, pursuit);
        await PickAsync(app, status);
        await RowAsync(app, $"{DIALOGUE}/options", "option", pursuit, "");
        await app.ClickAsync($"{DIALOGUE}/close");
        await app.WaitForHiddenAsync(DIALOGUE);
    }

    //does an action that the server refuses, and waits for one more line with its reason
    private static async Task RefusesAsync(BrigidApp app, string reason, Func<Task> action)
    {
        var before = await CountAsync();
        await action();
        await app.WaitForAsync(CountAsync, count => count > before, $"\"{reason}\"");

        async Task<int> CountAsync() => (await app.ChatAsync()).Count(line => line.Contains(reason));
    }

    private static async Task ClickNpcAsync(BrigidApp app, (int X, int Y) tile, string dialogue)
    {
        await ClickOccupiedAsync(app, tile);
        await app.WaitForShownAsync(dialogue);
    }

    //a refresh of the server takes each creature off the map for a moment
    private static async Task ClickOccupiedAsync(BrigidApp app, (int X, int Y) tile)
    {
        await app.WaitForAsync(() => app.TileAsync(tile.X, tile.Y), found => found.Occupied, $"a creature at {tile}");
        await app.ClickTileAsync(tile.X, tile.Y);
    }

    private static async Task PickAsync(BrigidApp app, string option, string dialogue = DIALOGUE)
        => await app.ClickAsync(await RowAsync(app, $"{dialogue}/options", "option", option, dialogue == DIALOGUE ? "" : "/text"));

    private static async Task PutOnHotbarAsync(BrigidApp app, string ability, int slot)
    {
        if (await app.FindAsync(ABILITIES) is not { Shown: true })
            await app.PressAsync("S");

        var window = await app.WaitForShownAsync(ABILITIES);
        var hotbar = await app.WaitForShownAsync(HOTBAR);
        await app.DragAsync(await RowAsync(app, window.Path, "row", ability), $"{hotbar.Path}/slot_{slot}");
    }

    //the path of the row of a list whose name is "name"; the list can still wait for the server
    private static async Task<string> RowAsync(BrigidApp app, string list, string prefix, string name, string label = "/name")
    {
        var row = await app.WaitForAsync(
            async () =>
            {
                for (var index = 0; await app.FindAsync($"{list}/{prefix}_{index}") is { } found; index++)
                    if (found.Shown && (await app.FindAsync($"{list}/{prefix}_{index}{label}"))?.Text == name)
                        return $"{list}/{prefix}_{index}";

                return null;
            },
            found => found is not null,
            $"a row \"{name}\" in {list}");

        return row!;
    }
}
