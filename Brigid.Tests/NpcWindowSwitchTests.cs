#region
using Brigid.Controls.World.Hud.Main;
using Brigid.Rendering;
using Brigid.Systems;
using Chaos.DarkAges.Definitions;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-198 (cluster A phase 5): the rules of the NPC windows of the new HUD, on a real window host and menu state. A
///     shop that is also a bank keeps its menu state when the Vault replaces the Merchant; the X of the last NPC window ends
///     it, and a late list then does not show; a withdraw or a deposit of the Vault asks for the withdraw list again after
///     the close that ends it, also when it waited for its list; a refusal ends that; a deposit list that opens the Vault
///     asks for the withdraw list; a waited deposit goes only while its slot holds the item.
/// </summary>
[Collection("FontEngine")]
public class NpcWindowSwitchTests
{
    private const uint NPC = 7;
    private const uint OTHER_NPC = 8;

    //a Hybrasyl NPC that is a shop and a bank
    private static readonly MerchantMenuOption[] ShopAndBank =
    [
        new("Buy", 0xFF01),
        new("Sell", 0xFF02),
        new("Withdraw Item", 0xFF03),
        new("Withdraw Gold", 0xFF04),
        new("Deposit Item", 0xFF05),
        new("Deposit Gold", 0xFF06)
    ];

    private readonly HudWindowHost Windows;
    private readonly Dictionary<byte, string> Items = new() { [3] = "Apple" };
    private readonly NpcWindowSwitch Switch;
    private bool SessionShows;
    private bool MovableShows;
    private long Now = 1000;

    public NpcWindowSwitchTests()
    {
        FontEngine.Initialize(0);
        Windows = new HudWindowHost(new HudTooltip());
        Switch = new NpcWindowSwitch(
            Windows,
            new MerchantFlow(() => Now),
            () => SessionShows,
            () => MovableShows,
            slot => Items.GetValueOrDefault(slot));

        foreach (var window in HudWindows.NpcWindows)
            Windows.BindPanel(window, new Brigid.Controls.Components.UIPanel(), closed: () => Switch.OnWindowClosed(window));
    }

    private MerchantFlow Flow => Switch.Flow;

    private void MainMenu(uint npc = NPC) => Switch.OnMenu(npc, MenuType.Menu, 0, ShopAndBank);

    private MerchantStep? WithdrawList(uint npc = NPC) => Switch.OnMenu(npc, MenuType.ShowItems, 0xFF21, []);

    private MerchantStep? DepositList(params byte[] slots) => Switch.OnMenu(NPC, MenuType.ShowPlayerItems, 0xFF23, [], slots: slots);

    private void ShowVault()
    {
        MainMenu();
        WithdrawList();
        Switch.Open(HudWindows.Vault);
    }

    // the refresh after a withdraw or a deposit

    [Fact]
    public void AWithdrawThatWaitedForItsListAsksForTheListAgainAfterTheClose()
    {
        ShowVault();

        //a gold withdraw ends with a close, and no list shows after it
        Assert.NotNull(Flow.RequestOption(MerchantOption.WithdrawGold));
        Switch.OnMenu(NPC, MenuType.TextEntry, 0xFF24, []);
        Assert.Null(Switch.OnDialogue(closed: true));

        //the withdraw waits for the list, and the list is a withdraw list again
        Assert.Equal(MerchantStep.Option(0xFF03, null), Switch.Withdraw("Apple"));
        Assert.Equal(MerchantStep.Name(0xFF21, "Apple"), WithdrawList());

        Assert.Equal(MerchantStep.Option(0xFF03, null), Switch.OnDialogue(closed: true));
        Assert.False(Switch.VaultItemSent);
    }

    [Fact]
    public void AWithdrawOnTheListThatShowsAsksForTheListAgainAfterTheClose()
    {
        ShowVault();

        Assert.Equal(MerchantStep.Name(0xFF21, "Apple"), Switch.Withdraw("Apple"));

        Assert.Equal(MerchantStep.Option(0xFF03, null), Switch.OnDialogue(closed: true));
    }

    [Fact]
    public void ARefusalEndsTheRefresh()
    {
        ShowVault();
        Switch.Withdraw("Apple");

        Switch.OnMenu(NPC, MenuType.Menu, 0, []);

        Assert.Null(Switch.OnDialogue(closed: true));
    }

    [Fact]
    public void ADialogueThatDoesNotCloseAsksForNothing()
    {
        ShowVault();
        Switch.Withdraw("Apple");

        Assert.Null(Switch.OnDialogue(closed: false));
        Assert.True(Switch.VaultItemSent);
    }

    [Fact]
    public void AWithdrawGoesOnlyWhileTheVaultShows()
    {
        MainMenu();
        WithdrawList();

        Assert.Null(Switch.Withdraw("Apple"));
        Assert.False(Switch.VaultItemSent);
    }

    // the deposit

    [Fact]
    public void ADepositListThatOpensTheVaultAsksForTheWithdrawList()
    {
        MainMenu();
        DepositList(3);

        Assert.Equal(MerchantStep.Option(0xFF03, null), Switch.VaultStep(opened: true, waitedPick: null));
    }

    [Fact]
    public void ADepositListAsksForNothingWhenAPickWaitsOrTheVaultShowedAlready()
    {
        MainMenu();
        DepositList(3);
        var pick = MerchantStep.ItemSlot(0xFF23, 3);

        Assert.Equal(pick, Switch.VaultStep(opened: true, waitedPick: pick));
        Assert.Null(Switch.VaultStep(opened: false, waitedPick: null));
    }

    [Fact]
    public void AWaitedDepositGoesOnlyWhileItsSlotHoldsTheItem()
    {
        ShowVault();

        Assert.Equal(MerchantStep.Option(0xFF05, null), Switch.Offer(MerchantListKind.Deposit, 3));
        Items[3] = "Sword";

        Assert.Null(DepositList(3));
    }

    [Fact]
    public void AWaitedDepositGoesWhenItsSlotStillHoldsTheItem()
    {
        ShowVault();
        Switch.Offer(MerchantListKind.Deposit, 3);

        Assert.Equal(MerchantStep.ItemSlot(0xFF23, 3), DepositList(3));
        Assert.True(Switch.VaultItemSent);
    }

    [Fact]
    public void TheListThatShowsRefusesASlotThatItDoesNotName()
    {
        MainMenu();
        DepositList(1, 2);

        Assert.True(Switch.Refuses(MerchantListKind.Deposit, 5));
        Assert.False(Switch.Refuses(MerchantListKind.Deposit, 1));
        Assert.False(Switch.Refuses(MerchantListKind.Sell, 5));
    }

    // the windows

    [Fact]
    public void AShopThatIsAlsoABankKeepsTheMenuStateWhenTheVaultReplacesTheMerchant()
    {
        MainMenu();
        Switch.OnMenu(NPC, MenuType.ShowItems, 0xFF11, []);
        Switch.Open(HudWindows.Merchant);

        WithdrawList();
        Switch.Open(HudWindows.Vault);

        Assert.False(Switch.Shows(HudWindows.Merchant));
        Assert.True(Switch.Shows(HudWindows.Vault));
        Assert.True(Windows.PanelFor(HudWindows.Inventory).Visible);
        Assert.Equal(MerchantListKind.Withdraw, Flow.ListShown);
        Assert.True(Flow.HasOption(MerchantOption.DepositGold));
    }

    [Fact]
    public void TheMovableInventoryKeepsTheInventoryPanelClosed()
    {
        MovableShows = true;

        ShowVault();

        Assert.False(Windows.PanelFor(HudWindows.Inventory).Visible);
        Assert.True(Switch.Shows(HudWindows.Vault));
    }

    [Fact]
    public void TheXOfTheLastNpcWindowEndsTheMenuStateAndALateListDoesNotShow()
    {
        ShowVault();
        Flow.Request(MerchantRequest.Show(MerchantListKind.Deposit));

        Windows.Close(HudWindows.Vault);

        Assert.False(Flow.HasOption(MerchantOption.Withdraw));
        DepositList(3);
        Assert.Equal(NpcMenuWindow.None, Switch.WindowFor(newHud: true));
    }

    [Fact]
    public void APickInTheSessionOrAMainMenuShowsTheListsAgain()
    {
        ShowVault();
        Windows.Close(HudWindows.Vault);

        Switch.OnOptionPicked("Deposit Item");
        DepositList(3);
        Assert.Equal(NpcMenuWindow.Vault, Switch.WindowFor(newHud: true));

        Windows.Close(HudWindows.Vault);
        MainMenu();
        WithdrawList();
        Assert.Equal(NpcMenuWindow.Vault, Switch.WindowFor(newHud: true));
    }

    [Fact]
    public void AnotherNpcOrADialogueShowsTheListsAgain()
    {
        ShowVault();
        Windows.Close(HudWindows.Vault);

        Switch.OnMenu(OTHER_NPC, MenuType.ShowPlayerItems, 0x0042, [], slots: [3]);
        Assert.Equal(NpcMenuWindow.NpcList, Switch.WindowFor(newHud: true));

        Switch.Open(HudWindows.NpcList);
        Windows.Close(HudWindows.NpcList);
        Assert.Null(Switch.OnDialogue(closed: false));
        Switch.OnMenu(OTHER_NPC, MenuType.ShowPlayerItems, 0x0042, [], slots: [3]);
        Assert.Equal(NpcMenuWindow.NpcList, Switch.WindowFor(newHud: true));
    }

    //a retail bank (its menus carry no Hybrasyl pursuits, so the text decides)
    private static readonly MerchantMenuOption[] RetailBank =
    [
        new("Withdraw Item", 0x0021),
        new("Deposit Item", 0x0022),
        new("Talk", 0x0023)
    ];

    //retail answers a withdraw or a deposit with the NPC's main menu, not a close: the Vault keeps it and asks for its
    //list again, so the dialogue does not show over the Vault
    [Fact]
    public void ARetailMainMenuAfterAVaultWithdrawIsKeptAndAsksForTheListAgain()
    {
        Switch.OnMenu(NPC, MenuType.Menu, 0, RetailBank);
        Flow.OnOptionPicked("Withdraw Item");
        Switch.OnMenu(NPC, MenuType.ShowItems, 0x0050, []);
        Switch.Open(HudWindows.Vault);
        Assert.NotNull(Switch.Withdraw("Apple"));

        var step = Switch.OnMenu(NPC, MenuType.Menu, 0, RetailBank);

        Assert.Equal(NpcMenuWindow.Kept, Switch.WindowFor(newHud: true));
        Assert.Equal(MerchantStep.Option(0x0021, null), step);
        Assert.True(Switch.Shows(HudWindows.Vault));

        //the next main menu, with no send of the Vault before it, shows in the dialogue
        Switch.OnMenu(NPC, MenuType.Menu, 0, RetailBank);

        Assert.Equal(NpcMenuWindow.Session, Switch.WindowFor(newHud: true));
    }

    [Fact]
    public void AMainMenuWithNoVaultSendShowsTheDialogue()
    {
        Switch.OnMenu(NPC, MenuType.Menu, 0, RetailBank);
        Flow.OnOptionPicked("Withdraw Item");
        Switch.OnMenu(NPC, MenuType.ShowItems, 0x0050, []);
        Switch.Open(HudWindows.Vault);

        Switch.OnMenu(NPC, MenuType.Menu, 0, RetailBank);

        Assert.Equal(NpcMenuWindow.Session, Switch.WindowFor(newHud: true));
    }

    //a retail sell does not go through the Merchant window: its list shows in the NPC list window, as retail shows it in a
    //list like the learn and forget lists
    [Fact]
    public void ARetailSellListShowsInTheNpcList_AHybrasylOneInTheMerchant()
    {
        Switch.OnMenu(NPC, MenuType.Menu, 0, [new("Buy items", 0x0012), new("Sell items", 0x0013)]);
        Flow.OnOptionPicked("Sell items");
        Switch.OnMenu(NPC, MenuType.ShowPlayerItems, 0x0060, [], slots: [3]);

        Assert.Equal(MerchantListKind.Sell, Flow.ListShown);
        Assert.Equal(NpcMenuWindow.NpcList, Switch.WindowFor(newHud: true));
        Assert.Equal(NpcMenuWindow.Session, Switch.WindowFor(newHud: false));

        MainMenu(OTHER_NPC);
        Switch.OnMenu(OTHER_NPC, MenuType.ShowPlayerItems, 0xFF14, [], slots: [3]);

        Assert.Equal(NpcMenuWindow.Merchant, Switch.WindowFor(newHud: true));
    }

    //the windows of one NPC must not send to the next: a pick there would go to the new NPC's menu
    [Fact]
    public void AnotherNpcClosesTheWindowsOfTheLastNpcAndKeepsItsOwnMenu()
    {
        ShowVault();

        Switch.OnMenu(OTHER_NPC, MenuType.Menu, 0, ShopAndBank);

        Assert.False(Switch.Shows(HudWindows.Vault));
        Assert.True(Switch.SourceChanged);

        //the close ran no close rules: the new NPC's menu state stays, and its next list shows
        Assert.True(Flow.HasOption(MerchantOption.Withdraw));
        WithdrawList(OTHER_NPC);
        Assert.Equal(NpcMenuWindow.Vault, Switch.WindowFor(newHud: true));
    }

    //a list that comes first from the next NPC, with no main menu before it, still shows: the close of the last NPC's
    //windows dismisses nothing
    [Fact]
    public void AListThatComesFirstFromAnotherNpcShows()
    {
        ShowVault();

        WithdrawList(OTHER_NPC);

        Assert.False(Switch.Shows(HudWindows.Vault));
        Assert.Equal(NpcMenuWindow.Vault, Switch.WindowFor(newHud: true));
    }

    [Fact]
    public void AMenuOfTheSameNpcKeepsItsWindows()
    {
        ShowVault();

        MainMenu();

        Assert.True(Switch.Shows(HudWindows.Vault));
    }

    //a list that no option opens again (its kind is Other) ends with the server's follow-up dialogue: its window closes
    [Fact]
    public void AListOfNoKnownKindEndsAfterItsDialogue_AKnownListDoesNot()
    {
        MainMenu();
        Switch.OnMenu(NPC, MenuType.ShowItems, 0x0042, []);

        Assert.Equal(MerchantListKind.Other, Flow.ListShown);
        Assert.False(Switch.ListEnded(MerchantListKind.Other));

        Switch.OnDialogue(closed: false);

        Assert.True(Switch.ListEnded(MerchantListKind.Other));

        //the buy list after a dialogue opens again through the main menu
        Assert.False(Switch.ListEnded(MerchantListKind.Buy));
    }

    [Fact]
    public void TheCloseOfTheNpcListWindowEndsItsList()
    {
        MainMenu();
        Switch.OnMenu(NPC, MenuType.ShowPlayerItems, 0xFF40, [], slots: [3]);
        Switch.Open(HudWindows.NpcList);
        SessionShows = true;

        Windows.Close(HudWindows.NpcList);

        Assert.Null(Flow.ListShown);
        Assert.True(Flow.HasOption(MerchantOption.Withdraw));
    }

    [Fact]
    public void AWindowThatClosesWhileTheSessionShowsEndsOnlyItsList()
    {
        ShowVault();
        Switch.Withdraw("Apple");
        SessionShows = true;

        Windows.Close(HudWindows.Vault);

        Assert.Null(Flow.ListShown);
        Assert.True(Flow.HasOption(MerchantOption.Withdraw));
        Assert.False(Switch.VaultItemSent);
        Assert.Equal(NpcMenuWindow.Session, Switch.WindowFor(newHud: true));
    }

    [Fact]
    public void TheSessionCloseEndsTheMenuStateOnlyWhenNoNpcWindowShows()
    {
        ShowVault();

        Switch.OnSessionClosed();
        Assert.True(Flow.HasOption(MerchantOption.Withdraw));

        Windows.Close(HudWindows.Vault);
        MainMenu();
        Switch.OnSessionClosed();
        Assert.False(Flow.HasOption(MerchantOption.Withdraw));
    }

    [Fact]
    public void AMenuFromAnotherNpcSaysSo()
    {
        MainMenu();
        Assert.True(Switch.SourceChanged);

        WithdrawList();
        Assert.False(Switch.SourceChanged);

        WithdrawList(OTHER_NPC);
        Assert.True(Switch.SourceChanged);
    }

    [Fact]
    public void AClassicHudShowsEveryListInTheSession()
    {
        MainMenu();
        WithdrawList();

        Assert.Equal(NpcMenuWindow.Session, Switch.WindowFor(newHud: false));
        Assert.Equal(NpcMenuWindow.Vault, Switch.WindowFor(newHud: true));
    }

    // the gold entry (BRIG-203): a text entry goes on the dialogue route, which shows it in the Gold modal on the new HUD
    // (NpcMenuRoute.DialogueInGold)

    [Fact]
    public void TheVaultsGoldEntryGoesOnTheDialogueRoute()
    {
        ShowVault();
        Assert.NotNull(Flow.RequestOption(MerchantOption.DepositGold));

        Switch.OnMenu(NPC, MenuType.TextEntry, 0xFF25, []);

        Assert.Equal(MerchantOption.DepositGold, Flow.GoldEntryShown);
        Assert.Equal(NpcMenuWindow.Session, Switch.WindowFor(newHud: true));
        Assert.True(Switch.Shows(HudWindows.Vault));
    }

    //a retail gold option that the player picks in the dialogue names the entry that comes after it
    [Fact]
    public void ARetailGoldOptionOfTheDialogueNamesItsEntry()
    {
        Switch.OnMenu(NPC, MenuType.Menu, 0, [new("Deposit Gold", 0x0031), new("Talk", 0x0033)]);
        Switch.OnOptionPicked("Deposit Gold");

        Switch.OnMenu(NPC, MenuType.TextEntry, 0x0040, []);

        Assert.Equal(MerchantOption.DepositGold, Flow.GoldEntryShown);
        Assert.Equal(NpcMenuWindow.Session, Switch.WindowFor(newHud: true));
    }
}
