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
    private readonly HashSet<string> GoneFromVault = [];
    private readonly List<string> Notices = [];
    private readonly NpcWindowSwitch Switch;
    private bool SessionShows;
    private bool MovableShows;
    private long Now = 1000;

    public NpcWindowSwitchTests()
    {
        FontEngine.Initialize(0);
        Windows = new HudWindowHost();
        Switch = new NpcWindowSwitch(
            Windows,
            new MerchantFlow(() => Now),
            () => SessionShows,
            () => MovableShows,
            slot => Items.GetValueOrDefault(slot),
            () => Now,
            name => !GoneFromVault.Contains(name),
            Notices.Add);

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

    // a tab that asks for its list

    [Theory]
    [InlineData(MerchantListKind.Buy, true)]
    [InlineData(MerchantListKind.Sell, false)]
    public void ABuyTabWithNoAnswerGivesOneNotice(MerchantListKind kind, bool hasNotice)
    {
        MainMenu();
        Assert.NotNull(Switch.RequestList(kind));
        Switch.Tick();
        Assert.Empty(Notices);

        Now += MerchantFlow.WAIT_MS;
        Switch.Tick();
        Switch.Tick();
        Assert.Equal(hasNotice ? [NpcDialogue.NO_STOCK_NOTICE] : [], Notices);
    }

    [Theory]
    [InlineData("list")]
    [InlineData("dialogue")]
    [InlineData("other npc")]
    public void AnAnswerToABuyTabGivesNoNotice(string answer)
    {
        MainMenu();
        Switch.RequestList(MerchantListKind.Buy);

        if (answer == "list")
            Switch.OnMenu(NPC, MenuType.ShowItems, 0xFF20, []);
        else if (answer == "dialogue")
            Switch.OnDialogue(closed: false);
        else
            MainMenu(OTHER_NPC);

        Now += MerchantFlow.WAIT_MS;
        Switch.Tick();
        Assert.Empty(Notices);
    }

    //the late list answers the refresh that ended, not the tab
    [Fact]
    public void ALateWithdrawListKeepsTheNoticeOfABuyTab()
    {
        ShowVault();
        Switch.Withdraw("Pear");
        Switch.OnDialogue(closed: true);
        Now += NpcWindowSwitch.REFRESH_WAIT_MS;
        Switch.Tick();
        Assert.NotNull(Switch.RequestList(MerchantListKind.Buy));

        WithdrawList();
        Now += MerchantFlow.WAIT_MS;
        Switch.Tick();
        Assert.Equal([NpcDialogue.NO_STOCK_NOTICE], Notices);
    }

    [Fact]
    public void AClosedWindowGivesNoNoticeForItsTab()
    {
        MainMenu();
        Switch.OnMenu(NPC, MenuType.ShowPlayerItems, 0xFF22, []);
        Switch.Open(HudWindows.Merchant);
        Assert.NotNull(Switch.RequestList(MerchantListKind.Buy));
        Windows.Close(HudWindows.Merchant);

        Now += MerchantFlow.WAIT_MS;
        Switch.Tick();
        Assert.Empty(Notices);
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
        Assert.Equal(MerchantStep.Name(0xFF21, "Apple"), Switch.VaultStep(opened: false, WithdrawList()));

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

        Assert.Null(Switch.VaultStep(opened: false, DepositList(3)));
        Assert.False(Switch.VaultBusy);
    }

    [Fact]
    public void AWaitedDepositGoesWhenItsSlotStillHoldsTheItem()
    {
        ShowVault();
        Switch.Offer(MerchantListKind.Deposit, 3);

        Assert.Equal(MerchantStep.ItemSlot(0xFF23, 3, "Apple"), Switch.VaultStep(opened: false, DepositList(3)));
        Assert.True(Switch.VaultItemSent);
    }

    //the list takes the item that each slot that it names held when it came. A swap makes it stale: it refuses nothing,
    //and a pick asks for the list again and goes on the new list
    [Fact]
    public void TheListThatShowsRefusesAnItemThatItDoesNotTake_AStaleListAsksAgain()
    {
        Items[1] = "Pear";
        Items[5] = "Sword";
        MainMenu();
        DepositList(1, 3);

        Assert.True(Switch.Refuses(MerchantListKind.Deposit, 5));
        Assert.False(Switch.Refuses(MerchantListKind.Deposit, 1));
        Assert.False(Switch.Refuses(MerchantListKind.Sell, 5));

        (Items[1], Items[5]) = (Items[5], Items[1]);

        Assert.False(Switch.Refuses(MerchantListKind.Deposit, 1));
        Assert.False(Switch.Refuses(MerchantListKind.Deposit, 5));
        Assert.Equal(MerchantStep.Option(0xFF05, null), Switch.Offer(MerchantListKind.Deposit, 5));
        Assert.Equal(MerchantStep.ItemSlot(0xFF23, 5, "Pear"), Switch.VaultStep(opened: false, DepositList(3, 5)));
    }

    // one send of the Vault at a time

    //a second withdraw while the first one waits for its answer goes after the list that comes after the answer
    [Fact]
    public void AWithdrawWhileTheVaultWaitsGoesAfterTheListComesAgain()
    {
        ShowVault();

        Assert.Equal(MerchantStep.Name(0xFF21, "Apple"), Switch.Withdraw("Apple"));
        Assert.Null(Switch.Withdraw("Pear"));
        Assert.Equal(1, Switch.VaultQueued);

        //Hybrasyl ends the withdraw with a close; the Vault asks for its list again and waits for it
        Assert.Equal(MerchantStep.Option(0xFF03, null), Switch.OnDialogue(closed: true));
        Assert.True(Switch.VaultBusy);
        Assert.Null(Switch.Withdraw("Rose"));

        WithdrawList();

        Assert.Equal(MerchantStep.Name(0xFF21, "Pear"), Switch.VaultStep(opened: false, waitedPick: null));
        Assert.Equal(1, Switch.VaultQueued);
        Assert.True(Switch.VaultItemSent);
    }

    //more clicks than items: a waiting withdraw of an item that the list that came no longer has does not go
    [Fact]
    public void AWaitingWithdrawOfAnItemThatTheListNoLongerHasDoesNotGo()
    {
        ShowVault();
        Switch.Withdraw("Apple");
        Switch.Withdraw("Apple");
        Switch.Withdraw("Pear");

        Switch.OnDialogue(closed: true);
        GoneFromVault.Add("Apple");
        WithdrawList();

        Assert.Equal(MerchantStep.Name(0xFF21, "Pear"), Switch.VaultStep(opened: false, waitedPick: null));
        Assert.Equal(0, Switch.VaultQueued);
        Assert.Equal(["Not in the vault: Apple."], Notices);
    }

    //retail answers each withdraw with the main menu; the second withdraw goes only after the first one's list, so each
    //main menu is kept and none shows over the Vault
    [Fact]
    public void FastRetailWithdrawsKeepEachMainMenu()
    {
        Switch.OnMenu(NPC, MenuType.Menu, 0, RetailBank);
        Flow.OnOptionPicked("Withdraw Item");
        Switch.OnMenu(NPC, MenuType.ShowItems, 0x0050, []);
        Switch.Open(HudWindows.Vault);

        Assert.NotNull(Switch.Withdraw("Apple"));
        Assert.Null(Switch.Withdraw("Pear"));

        Assert.Equal(MerchantStep.Option(0x0021, null), Switch.OnMenu(NPC, MenuType.Menu, 0, RetailBank));
        Assert.Equal(NpcMenuWindow.Kept, Switch.WindowFor(newHud: true));

        Switch.OnMenu(NPC, MenuType.ShowItems, 0x0050, []);

        Assert.Equal(MerchantStep.Name(0x0050, "Pear"), Switch.VaultStep(opened: false, waitedPick: null));
        Assert.NotNull(Switch.OnMenu(NPC, MenuType.Menu, 0, RetailBank));
        Assert.Equal(NpcMenuWindow.Kept, Switch.WindowFor(newHud: true));
    }

    //a deposit that waited goes only while its slot still holds the item
    [Fact]
    public void AWaitingDepositWhoseItemMovedDoesNotGo()
    {
        ShowVault();
        Switch.Withdraw("Pear");
        Assert.Null(Switch.Offer(MerchantListKind.Deposit, 3));
        Items.Remove(3);

        Switch.OnDialogue(closed: true);
        WithdrawList();

        Assert.Equal(MerchantStep.Option(0xFF05, null), Switch.VaultStep(opened: false, waitedPick: null));
        Assert.Null(Switch.VaultStep(opened: false, DepositList(5)));
        Assert.Equal(0, Switch.VaultQueued);
        Assert.False(Switch.VaultBusy);
    }

    //the sender drops a pick whose slot no longer holds the item: the Vault waits for no answer, and the next send goes
    [Fact]
    public void ADroppedPickLetsTheNextSendGo()
    {
        ShowVault();
        Assert.Equal(MerchantStep.Name(0xFF21, "Apple"), Switch.Withdraw("Apple"));
        Assert.Null(Switch.Offer(MerchantListKind.Deposit, 3));

        Assert.Equal(MerchantStep.Option(0xFF05, null), Switch.OnPickDropped());
        Assert.Equal(0, Switch.VaultQueued);
    }

    //retail answers a gold deposit or withdraw with the main menu too: the Vault keeps it, and its gold buttons wait
    [Fact]
    public void ARetailMainMenuAfterAVaultGoldOptionIsKept()
    {
        Switch.OnMenu(NPC, MenuType.Menu, 0, RetailBankWithGold);
        Flow.OnOptionPicked("Withdraw Item");
        Switch.OnMenu(NPC, MenuType.ShowItems, 0x0050, []);
        Switch.Open(HudWindows.Vault);

        Assert.Equal(MerchantStep.Option(0x0024, null), Switch.Gold(MerchantOption.DepositGold));
        Assert.False(Switch.CanRequestGold(MerchantOption.WithdrawGold));
        Switch.OnMenu(NPC, MenuType.TextEntry, 0x0060, []);

        Assert.Equal(MerchantStep.Option(0x0021, null), Switch.OnMenu(NPC, MenuType.Menu, 0, RetailBankWithGold));
        Assert.Equal(NpcMenuWindow.Kept, Switch.WindowFor(newHud: true));
    }

    //Hybrasyl answers a refused gold amount with a "Go back" menu: it shows in the dialogue, and the Vault keeps its options
    [Fact]
    public void ARefusedGoldAmountShowsAndKeepsTheVaultOptions()
    {
        ShowVault();
        Switch.Gold(MerchantOption.WithdrawGold);
        Switch.OnMenu(NPC, MenuType.TextEntry, 0xFF24, []);

        Assert.Null(Switch.OnMenu(NPC, MenuType.Menu, 0, [new MerchantMenuOption("Go back", 0xFF04)]));

        Assert.Equal(NpcMenuWindow.Session, Switch.WindowFor(newHud: true));
        Assert.False(Switch.VaultBusy);
        Assert.Equal(MerchantStep.Option(0xFF03, null), Switch.Withdraw("Apple"));
    }

    //a withdraw that went through takes its row at the answer; a refused one keeps its row
    [Fact]
    public void AWithdrawThatWentThroughTakesItsRow_ARefusedOneDoesNot()
    {
        ShowVault();
        Switch.Withdraw("Apple");

        Assert.Null(Switch.TakeWithdrawn());

        Switch.OnDialogue(closed: true);

        Assert.Equal("Apple", Switch.TakeWithdrawn());
        Assert.Null(Switch.TakeWithdrawn());

        Switch.VaultStep(opened: false, WithdrawList());
        Switch.Withdraw("Pear");
        Switch.OnMenu(NPC, MenuType.Menu, 0, []);

        Assert.Null(Switch.TakeWithdrawn());
    }

    //a server can send nothing (a request from out of range): the Vault does not stay locked, and the sends that waited
    //do not go. The withdraw went, so it can have gone through: the chat line says to check, and names the sends that did
    //not go. An answer ends the wait, because a prompt for the amount can show for longer
    [Fact]
    public void ASendWithNoAnswerEndsAfterTheLongestWait()
    {
        ShowVault();
        Switch.Withdraw("Apple");
        Switch.Withdraw("Pear");

        Now += NpcWindowSwitch.VAULT_WAIT_MS - 1;
        Assert.Null(Switch.Tick());
        Assert.True(Switch.VaultBusy);

        Now += 1;
        Assert.Null(Switch.Tick());
        Assert.False(Switch.VaultBusy);
        Assert.Equal(0, Switch.VaultQueued);
        Assert.Equal(["No reply for Apple. Check your inventory before you try again. Not sent: Pear."], Notices);

        Switch.Withdraw("Apple");
        Switch.OnMenu(NPC, MenuType.TextEntry, 0xFF22, []);
        Now += NpcWindowSwitch.VAULT_WAIT_MS;

        Assert.Null(Switch.Tick());
        Assert.True(Switch.VaultBusy);
    }

    //an empty retail bank sends no withdraw list: the refresh ends, and the deposit that waited goes from the frame, with
    //no further click, once
    [Fact]
    public void AtASilentBankTheDepositThatWaitedGoesOnceTheRefreshEnds()
    {
        MainMenu();
        DepositList(3);
        Switch.Open(HudWindows.Vault);
        Assert.Equal(MerchantStep.Option(0xFF03, null), Switch.VaultStep(opened: true, waitedPick: null));
        Assert.Null(Switch.Offer(MerchantListKind.Deposit, 3));

        Now += NpcWindowSwitch.REFRESH_WAIT_MS - 1;
        Assert.Null(Switch.Tick());

        Now += 1;
        Assert.Equal(MerchantStep.ItemSlot(0xFF23, 3, "Apple"), Switch.Tick());
        Assert.Null(Switch.Tick());
        Assert.True(Switch.VaultItemSent);
        Assert.Empty(Notices);
    }

    //the withdraw list of a refresh that ended comes after the next deposit asked for its list: it shows, and the deposit
    //still goes when its list comes, once
    [Fact]
    public void ALateWithdrawListKeepsTheDepositThatWaitsForItsList()
    {
        ShowVault();
        Switch.Withdraw("Pear");
        Assert.Null(Switch.Offer(MerchantListKind.Deposit, 3));
        Assert.Equal(MerchantStep.Option(0xFF03, null), Switch.OnDialogue(closed: true));

        Now += NpcWindowSwitch.REFRESH_WAIT_MS;
        Assert.Equal(MerchantStep.Option(0xFF05, null), Switch.Tick());

        Assert.Null(Switch.VaultStep(opened: false, WithdrawList()));
        Assert.Equal(MerchantListKind.Withdraw, Flow.ListShown);
        Assert.True(Switch.VaultBusy);

        Assert.Equal(MerchantStep.ItemSlot(0xFF23, 3, "Apple"), Switch.VaultStep(opened: false, DepositList(3)));
        Assert.Null(Switch.Tick());
        Assert.Empty(Notices);
    }

    //the list of a send that does not come: the pick did not go, and the chat line names it with the sends that waited
    [Fact]
    public void AListThatDoesNotComeEndsTheSendsAndNamesThem()
    {
        ShowVault();
        Switch.OnDialogue(closed: false);
        Assert.Equal(MerchantStep.Option(0xFF03, null), Switch.Withdraw("Apple"));
        Items[3] = "Sword";
        Assert.Null(Switch.Offer(MerchantListKind.Deposit, 3));

        Now += MerchantFlow.WAIT_MS;

        Assert.Null(Switch.Tick());
        Assert.False(Switch.VaultBusy);
        Assert.Equal(["Not sent: Apple, Sword."], Notices);
    }

    //a refusal answers the send; the chat line names the sends that waited behind it
    [Fact]
    public void ARefusalNamesTheSendsThatWaited()
    {
        ShowVault();
        Switch.Withdraw("Apple");
        Switch.Withdraw("Pear");

        Switch.OnMenu(NPC, MenuType.Menu, 0, []);

        Assert.Equal(["Not sent: Pear."], Notices);
    }

    //a withdraw that waited for its list does not go when the list that came no longer has the item
    [Fact]
    public void AWithdrawThatWaitedForItsListDoesNotGoWhenTheListHasNoItem()
    {
        ShowVault();
        Switch.OnDialogue(closed: false);
        Switch.Withdraw("Apple");
        GoneFromVault.Add("Apple");

        Assert.Null(Switch.VaultStep(opened: false, WithdrawList()));
        Assert.False(Switch.VaultBusy);
        Assert.Equal(["Not in the vault: Apple."], Notices);
    }

    //an empty bank can answer the refresh with a dialogue: the Vault waits for nothing, and the next send goes from the
    //frame, before the next click
    [Fact]
    public void ARefreshThatADialogueAnswersLetsTheNextSendGo()
    {
        ShowVault();
        Switch.Withdraw("Apple");
        Switch.Offer(MerchantListKind.Deposit, 3);
        Assert.Equal(MerchantStep.Option(0xFF03, null), Switch.OnDialogue(closed: true));

        Switch.OnDialogue(closed: false);

        Assert.Equal(MerchantStep.Option(0xFF05, null), Switch.Tick());
        Assert.Equal(0, Switch.VaultQueued);
    }

    //a deposit while a sell waits for its prompt waits in the queue, and goes when the prompt came
    [Fact]
    public void ADepositWhileASellWaitsGoesAfterThePrompt()
    {
        MainMenu();
        Switch.OnMenu(NPC, MenuType.ShowPlayerItems, 0xFF14, [], slots: [3]);
        Assert.Equal(MerchantStep.ItemSlot(0xFF14, 3, "Apple"), Switch.Offer(MerchantListKind.Sell, 3));

        Assert.Null(Switch.Offer(MerchantListKind.Deposit, 3));
        Assert.Equal(1, Switch.VaultQueued);
        Assert.Null(Switch.Tick());

        Switch.OnMenu(NPC, MenuType.TextEntry, 0xFF15, []);

        Assert.Equal(MerchantStep.Option(0xFF05, null), Switch.Tick());
    }

    //a second buy while the first one waits for its prompt does not go, and a chat line says why
    [Fact]
    public void ASecondBuyWhileTheFirstOneWaitsSaysWhy()
    {
        MainMenu();
        Switch.OnMenu(NPC, MenuType.ShowItems, 0xFF11, []);
        Assert.NotNull(Switch.Pick(MerchantRequest.PickName(MerchantListKind.Buy, "Apple")));

        Assert.Null(Switch.Pick(MerchantRequest.PickName(MerchantListKind.Buy, "Pear")));
        Assert.Equal(["Wait for the answer to the last pick."], Notices);
    }

    //the close of the dialogue does not end a list that the Vault waits for: the sends that wait stay, and the pick goes
    //when its list comes
    [Fact]
    public void TheCloseOfTheSessionKeepsAListThatTheVaultWaitsFor()
    {
        ShowVault();
        Switch.OnDialogue(closed: false);
        Assert.Equal(MerchantStep.Option(0xFF05, null), Switch.Offer(MerchantListKind.Deposit, 3));
        Switch.Withdraw("Pear");

        Assert.Null(Switch.OnSessionClosed());

        Assert.Equal(1, Switch.VaultQueued);
        Assert.Equal(MerchantStep.ItemSlot(0xFF23, 3, "Apple"), Switch.VaultStep(opened: false, DepositList(3)));

        //the deposit is still the send that the chat line names
        Now += NpcWindowSwitch.VAULT_WAIT_MS;
        Switch.Tick();
        Assert.Equal(["No reply for Apple. Check your inventory before you try again. Not sent: Pear."], Notices);
    }

    //a list is no answer to a send: the time limit of the send stays
    [Fact]
    public void AListDoesNotEndTheTimeLimitOfASend()
    {
        ShowVault();
        Switch.Withdraw("Apple");

        WithdrawList();
        Now += NpcWindowSwitch.VAULT_WAIT_MS;
        Switch.Tick();

        Assert.False(Switch.VaultBusy);
        Assert.Equal(["No reply for Apple. Check your inventory before you try again."], Notices);
    }

    //a list of another kind in place of the list of a send: the pick did not go, and a chat line names it
    [Fact]
    public void AListOfAnotherKindInPlaceOfTheListOfASendNamesThePick()
    {
        ShowVault();
        Switch.OnDialogue(closed: false);
        Switch.Withdraw("Apple");

        DepositList(3);

        Assert.False(Switch.VaultBusy);
        Assert.Equal(["Not sent: Apple."], Notices);
    }

    //a click whose answer is a dialogue is answered: a late list of the NPC after that does not show
    [Fact]
    public void AClickThatADialogueAnswersDoesNotShowALateList()
    {
        ShowVault();
        Windows.Close(HudWindows.Vault);
        Switch.OnEntityClicked(NPC);
        Switch.OnDialogue(closed: true);

        WithdrawList();

        Assert.Equal(NpcMenuWindow.None, Switch.WindowFor(newHud: true));
    }

    //a stale list that no option opens again stays: a pick on it goes while its own slot still holds its item
    [Fact]
    public void AStaleListThatNoOptionOpensStaysAndTakesItsPicks()
    {
        Items[5] = "Rose";
        Switch.OnMenu(NPC, MenuType.ShowPlayerItems, 0x0042, [], slots: [3, 5]);
        var kind = Flow.ListShown!.Value;
        Items[5] = "Sword";

        Assert.True(Switch.Refuses(kind, 5));
        Assert.Equal(MerchantStep.ItemSlot(0x0042, 3, "Apple"), Switch.Offer(kind, 3));
    }

    //Escape at the Vault's "how many?" ends its send, and the withdraw keeps its row; with nothing waiting, the next main
    //menu shows
    [Fact]
    public void TheCloseOfTheSessionEndsTheSendOfTheVault()
    {
        ShowVault();
        Switch.Withdraw("Apple");
        Switch.OnMenu(NPC, MenuType.TextEntry, 0xFF22, []);

        Assert.Null(Switch.OnSessionClosed());

        Assert.False(Switch.VaultBusy);
        Assert.Null(Switch.TakeWithdrawn());
        Assert.Null(Switch.OnMenu(NPC, MenuType.Menu, 0, ShopAndBank));
        Assert.Equal(NpcMenuWindow.Session, Switch.WindowFor(newHud: true));
    }

    //the sends that wait behind the prompt still go: the Vault asks for its list again, and the next one goes with it
    [Fact]
    public void TheCloseOfTheSessionKeepsTheSendsThatWait()
    {
        ShowVault();
        Switch.Withdraw("Apple");
        Switch.Withdraw("Pear");
        Switch.OnMenu(NPC, MenuType.TextEntry, 0xFF22, []);

        Assert.Equal(MerchantStep.Option(0xFF03, null), Switch.OnSessionClosed());
        Assert.Equal(1, Switch.VaultQueued);
        Assert.Null(Switch.TakeWithdrawn());

        Assert.Equal(MerchantStep.Name(0xFF21, "Pear"), Switch.VaultStep(opened: false, WithdrawList()));
    }

    //a click on the NPC is a new request: a list that it brings shows, also after the player closed a list
    [Fact]
    public void AClickOnTheNpcShowsTheListThatItBrings()
    {
        MainMenu();
        Switch.OnMenu(NPC, MenuType.ShowSkills, 0xFF30, []);
        Switch.Open(HudWindows.NpcList);
        Windows.Close(HudWindows.NpcList);

        Switch.OnMenu(NPC, MenuType.ShowSkills, 0xFF30, []);

        Assert.Equal(NpcMenuWindow.None, Switch.WindowFor(newHud: true));

        Switch.OnEntityClicked(NPC);
        Switch.OnMenu(NPC, MenuType.ShowSkills, 0xFF30, []);

        Assert.Equal(NpcMenuWindow.NpcList, Switch.WindowFor(newHud: true));
    }

    //a click on another entity is no request to this NPC: a late list of this NPC does not show
    [Fact]
    public void AClickOnAnotherEntityDoesNotShowALateListOfTheNpc()
    {
        ShowVault();
        Windows.Close(HudWindows.Vault);

        Switch.OnEntityClicked(OTHER_NPC);
        WithdrawList();

        Assert.Equal(NpcMenuWindow.None, Switch.WindowFor(newHud: true));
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

    //a retail bank with the gold options
    private static readonly MerchantMenuOption[] RetailBankWithGold =
    [
        new("Withdraw Item", 0x0021),
        new("Deposit Item", 0x0022),
        new("Deposit Gold", 0x0024),
        new("Withdraw Gold", 0x0025)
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
    public void ARetailLayoutShowsEveryListInTheSession()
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
