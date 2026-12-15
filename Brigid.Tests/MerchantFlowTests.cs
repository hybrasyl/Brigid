#region
using Brigid.Systems;
using Chaos.DarkAges.Definitions;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-198 (cluster A phase 3): <see cref="MerchantFlow" /> joins the direct windows of the new HUD to the chain of NPC
///     menus. A Hybrasyl menu is read by its pursuits only, another by its text; each list is known from the Hybrasyl pursuit
///     that it carries, else from its type and the option that opened it; a request sends the pick when its list shows, else
///     the main-menu option, and the pick waits for its list; any other menu, a dialogue, a cancel or the wait time ends the
///     wait; a pick takes the reply form of its list type; a menu from another NPC starts again.
/// </summary>
public class MerchantFlowTests
{
    private const uint NPC = 7;
    private const uint OTHER_NPC = 8;

    //the main menu of a Hybrasyl merchant with the Vend and Bank jobs (server Interfaces/IPursuitable.cs)
    private static readonly MerchantMenuOption[] HybrasylVendor =
    [
        new("Buy", 0xFF01),
        new("Sell", 0xFF02),
        new("Withdraw Item", 0xFF03),
        new("Withdraw Gold", 0xFF04),
        new("Deposit Item", 0xFF05),
        new("Deposit Gold", 0xFF06)
    ];

    //a retail merchant: pursuits that Brigid does not know, so the text decides
    private static readonly MerchantMenuOption[] RetailVendor =
    [
        new("Buy items", 0x0012),
        new("Sell items", 0x0013),
        new("Talk", 0x0014)
    ];

    private long Now;

    //the Sell tab asks for the sell list on retail too: the list shows in the NPC list window there, and in the Merchant
    //window on Hybrasyl
    [Fact]
    public void OnRetailTheSellTabAsksForTheSellList_WhichShowsOutsideTheMerchant()
    {
        var retail = WithMainMenu(RetailVendor);

        Assert.False(retail.IsHybrasyl);
        Assert.False(retail.SellsInWindow);
        Assert.True(retail.CanShow(MerchantListKind.Sell));
        Assert.True(retail.CanShow(MerchantListKind.Buy));
        Assert.Equal(MerchantStep.Option(0x0013, null), retail.Request(MerchantRequest.Show(MerchantListKind.Sell)));

        var hybrasyl = WithMainMenu(HybrasylVendor);

        Assert.True(hybrasyl.IsHybrasyl);
        Assert.True(hybrasyl.SellsInWindow);
        Assert.True(hybrasyl.CanShow(MerchantListKind.Sell));
    }

    private MerchantFlow WithMainMenu(MerchantMenuOption[] options)
    {
        var flow = new MerchantFlow(() => Now);
        Assert.Null(flow.OnMenu(NPC, MenuType.Menu, 0, options));

        return flow;
    }

    // the kinds

    [Theory]
    [InlineData(MenuType.ShowItems, 0xFF11, MerchantListKind.Buy)]
    [InlineData(MenuType.ShowPlayerItems, 0xFF14, MerchantListKind.Sell)]
    [InlineData(MenuType.ShowItems, 0xFF21, MerchantListKind.Withdraw)]
    [InlineData(MenuType.ShowPlayerItems, 0xFF23, MerchantListKind.Deposit)]
    [InlineData(MenuType.ShowSkills, 0xFF30, MerchantListKind.LearnSkill)]
    [InlineData(MenuType.ShowSpells, 0xFF32, MerchantListKind.LearnSpell)]
    [InlineData(MenuType.ShowPlayerSkills, 0xFF35, MerchantListKind.ForgetSkill)]
    [InlineData(MenuType.ShowPlayerSpells, 0xFF37, MerchantListKind.ForgetSpell)]
    [InlineData(MenuType.ShowPlayerItems, 0xFF40, MerchantListKind.Repair)]
    public void AHybrasylListIsKnownByItsPursuit(MenuType type, ushort pursuit, MerchantListKind kind)
        => Assert.Equal(kind, MerchantFlow.ListKindOf(type, pursuit, openedBy: "Talk"));

    //the quantity prompts carry the action pursuits that the review found in the table: they are not lists
    [Theory]
    [InlineData(MenuType.ShowPlayerItems, 0xFF13)]
    [InlineData(MenuType.ShowItems, 0xFF20)]
    [InlineData(MenuType.ShowPlayerItems, 0xFF22)]
    public void ThePursuitOfAQuantityPromptIsNotAList(MenuType type, ushort pursuit)
        => Assert.Equal(MerchantListKind.Other, MerchantFlow.ListKindOf(type, pursuit, openedBy: "Talk"));

    [Fact]
    public void AHybrasylPursuitOnTheWrongListTypeIsNotTrusted()
        => Assert.Equal(MerchantListKind.Sell, MerchantFlow.ListKindOf(MenuType.ShowPlayerItems, 0xFF11, "Sell your goods"));

    [Theory]
    [InlineData(MenuType.ShowItems, "Buy items", MerchantListKind.Buy)]
    [InlineData(MenuType.ShowItems, "Withdraw", MerchantListKind.Withdraw)]
    [InlineData(MenuType.ShowItems, "Hear a story", MerchantListKind.Other)]
    [InlineData(MenuType.ShowPlayerItems, "Sell items", MerchantListKind.Sell)]
    [InlineData(MenuType.ShowPlayerItems, "Deposit Item", MerchantListKind.Deposit)]
    [InlineData(MenuType.ShowPlayerItems, "Repair an item", MerchantListKind.Repair)]
    [InlineData(MenuType.ShowPlayerItems, "Give an offering", MerchantListKind.Other)]
    [InlineData(MenuType.ShowSkills, null, MerchantListKind.LearnSkill)]
    [InlineData(MenuType.ShowPlayerSpells, null, MerchantListKind.ForgetSpell)]
    public void ARetailListIsKnownByItsTypeAndTheOptionThatOpenedIt(MenuType type, string? openedBy, MerchantListKind kind)
        => Assert.Equal(kind, MerchantFlow.ListKindOf(type, 0x0042, openedBy));

    [Theory]
    [InlineData("Withdraw Gold", MerchantOption.WithdrawGold)]
    [InlineData("Withdraw Item", MerchantOption.Withdraw)]
    [InlineData("Deposit coins", MerchantOption.DepositGold)]
    [InlineData("Forget Secret", MerchantOption.ForgetSpell)]
    [InlineData("Learn Skill", MerchantOption.LearnSkill)]
    [InlineData("Fix Item", MerchantOption.Repair)]
    [InlineData("Fix All Items", null)]
    [InlineData("Repair small items", MerchantOption.Repair)]
    [InlineData("Ask the seller", null)]
    [InlineData("A prefix", null)]
    [InlineData("Talk", null)]
    [InlineData("Deposit Money", MerchantOption.DepositGold)]
    [InlineData("Withdraw an item", MerchantOption.Withdraw)]
    [InlineData("Ask about the gold deposit", null)]
    [InlineData("Deposit the ring for the quest", null)]
    [InlineData("Withdraw from the guild", null)]
    [InlineData("Withdraw all gold", null)]
    public void AnOptionIsKnownByTheWordsOfItsText(string text, MerchantOption? kind) => Assert.Equal(kind, MerchantFlow.OptionKindOfText(text));

    //a menu with Hybrasyl pursuits is read by its pursuits only: the text does not count, also when it would match
    [Fact]
    public void AHybrasylMenuIsReadByItsPursuitsOnly()
    {
        var flow = WithMainMenu([new MerchantMenuOption("Talk", 0xFF01), new MerchantMenuOption("Sell your soul", 0xFF0D)]);

        Assert.True(flow.CanShow(MerchantListKind.Buy));
        Assert.False(flow.CanShow(MerchantListKind.Sell));
    }

    //a quest sub-menu of a Hybrasyl merchant has a text that matches, but no merchant pursuit: it does not replace the
    //main menu
    [Fact]
    public void AQuestSubMenuDoesNotReplaceAHybrasylMainMenu()
    {
        var flow = WithMainMenu(HybrasylVendor);

        flow.OnMenu(NPC, MenuType.Menu, 0, [new MerchantMenuOption("Buy me a drink", 0xFF60), new MerchantMenuOption("Leave", 0xFF61)]);

        Assert.True(flow.CanShow(MerchantListKind.Sell));
        Assert.Equal(MerchantStep.Option(0xFF01, null), flow.Request(MerchantRequest.Show(MerchantListKind.Buy)));
    }

    [Fact]
    public void AMenuWithNoMerchantOptionKeepsTheMainMenu()
    {
        var flow = WithMainMenu(RetailVendor);

        flow.OnMenu(NPC, MenuType.Menu, 0, [new MerchantMenuOption("Yes", 0x0001), new MerchantMenuOption("No", 0x0002)]);

        Assert.True(flow.CanShow(MerchantListKind.Buy));
    }

    //retail sends a list again after a buy or a sale, with no option text that names it: none after a typed count, "Yes"
    //after a confirmation. It keeps the kind that it had
    [Theory]
    [InlineData("Buy items", MenuType.ShowItems, MerchantListKind.Buy, null)]
    [InlineData("Sell items", MenuType.ShowPlayerItems, MerchantListKind.Sell, null)]
    [InlineData("Sell items", MenuType.ShowPlayerItems, MerchantListKind.Sell, "Yes")]
    public void ARetailListThatComesAgainKeepsItsKind(string option, MenuType type, MerchantListKind kind, string? followUp)
    {
        var flow = WithMainMenu(RetailVendor);
        flow.OnOptionPicked(option);
        flow.OnMenu(NPC, type, 0x0060, []);
        Assert.Equal(kind, flow.ListShown);

        //the pick's follow-up, a dialogue (retail's "I'll give you x for y" with Yes and No), then the list again
        flow.OnDialog();

        if (followUp is not null)
            flow.OnOptionPicked(followUp);

        flow.OnMenu(NPC, type, 0x0060, []);
        Assert.Equal(kind, flow.ListShown);

        //another list with no option text is not that list
        flow.OnMenu(NPC, type, 0x0061, []);
        Assert.Equal(MerchantListKind.Other, flow.ListShown);
    }

    [Fact]
    public void AnotherNpcForgetsTheKindsOfTheLists()
    {
        var flow = WithMainMenu(RetailVendor);
        flow.OnOptionPicked("Sell items");
        flow.OnMenu(NPC, MenuType.ShowPlayerItems, 0x0060, []);

        flow.OnMenu(OTHER_NPC, MenuType.ShowPlayerItems, 0x0060, []);

        Assert.Equal(MerchantListKind.Other, flow.ListShown);
    }

    // the requests

    [Fact]
    public void APickOnTheListThatShowsGoesAtOnce()
    {
        var flow = WithMainMenu(HybrasylVendor);
        flow.OnMenu(NPC, MenuType.ShowPlayerItems, 0xFF14, []);

        var step = flow.Request(MerchantRequest.PickSlot(MerchantListKind.Sell, 7));

        Assert.Equal(MerchantStep.ItemSlot(0xFF14, 7), step);
        Assert.False(flow.IsWaiting);
    }

    [Fact]
    public void APickWhoseListDoesNotShowSendsTheOptionAndWaitsForTheList()
    {
        var flow = WithMainMenu(HybrasylVendor);

        var first = flow.Request(MerchantRequest.PickSlot(MerchantListKind.Deposit, 3));

        Assert.Equal(MerchantStep.Option(0xFF05, null), first);
        Assert.True(flow.IsWaiting);
        Assert.False(flow.CanShow(MerchantListKind.Sell));

        var second = flow.OnMenu(NPC, MenuType.ShowPlayerItems, 0xFF23, []);

        Assert.Equal(MerchantStep.ItemSlot(0xFF23, 3), second);
        Assert.False(flow.IsWaiting);
        Assert.Equal(MerchantListKind.Deposit, flow.ListShown);
    }

    [Fact]
    public void AnUnexpectedMenuEndsTheWait()
    {
        var flow = WithMainMenu(HybrasylVendor);
        flow.Request(MerchantRequest.PickName(MerchantListKind.Buy, "Apple"));

        Assert.Null(flow.OnMenu(NPC, MenuType.TextEntry, 0xFF99, []));
        Assert.False(flow.IsWaiting);
        Assert.Null(flow.OnMenu(NPC, MenuType.ShowItems, 0xFF11, []));
    }

    [Fact]
    public void AnotherListEndsTheWaitWithNoPick()
    {
        var flow = WithMainMenu(HybrasylVendor);
        flow.Request(MerchantRequest.PickSlot(MerchantListKind.Deposit, 3));

        var step = flow.OnMenu(NPC, MenuType.ShowPlayerItems, 0xFF14, []);

        Assert.Null(step);
        Assert.False(flow.IsWaiting);
        Assert.Equal(MerchantListKind.Sell, flow.ListShown);
    }

    [Fact]
    public void ADialogueEndsTheWait()
    {
        var flow = WithMainMenu(HybrasylVendor);
        flow.Request(MerchantRequest.PickSlot(MerchantListKind.Sell, 2));

        flow.OnDialog();

        Assert.False(flow.IsWaiting);
        Assert.Null(flow.ListShown);
    }

    //a server that does not answer (retail's empty withdraw sends nothing) does not lock the windows
    [Fact]
    public void AWaitEndsAfterTheWaitTime()
    {
        var flow = WithMainMenu(HybrasylVendor);
        flow.Request(MerchantRequest.PickSlot(MerchantListKind.Sell, 2));

        Now += MerchantFlow.WAIT_MS - 1;

        Assert.True(flow.IsWaiting);

        Now += 1;

        Assert.False(flow.IsWaiting);
        Assert.NotNull(flow.RequestOption(MerchantOption.DepositGold));
    }

    //the list of a wait that timed out is not picked from when it comes late
    [Fact]
    public void ALateListAfterTheWaitTimeIsNotPickedFrom()
    {
        var flow = WithMainMenu(HybrasylVendor);
        flow.Request(MerchantRequest.PickSlot(MerchantListKind.Sell, 2));
        Now += MerchantFlow.WAIT_MS;

        Assert.Null(flow.OnMenu(NPC, MenuType.ShowPlayerItems, 0xFF14, []));
    }

    [Fact]
    public void ASecondRequestWhileOneWaitsSendsNothing()
    {
        var flow = WithMainMenu(HybrasylVendor);
        flow.Request(MerchantRequest.PickSlot(MerchantListKind.Sell, 2));

        Assert.Null(flow.Request(MerchantRequest.PickSlot(MerchantListKind.Deposit, 4)));
        Assert.Null(flow.RequestOption(MerchantOption.DepositGold));
    }

    [Fact]
    public void ARequestWithNoOptionForItsListSendsNothing()
    {
        var flow = WithMainMenu(RetailVendor);

        Assert.False(flow.CanShow(MerchantListKind.Withdraw));
        Assert.Null(flow.Request(MerchantRequest.PickName(MerchantListKind.Withdraw, "Apple")));
        Assert.False(flow.IsWaiting);
        Assert.False(flow.HasOption(MerchantOption.DepositGold));
        Assert.Null(flow.RequestOption(MerchantOption.DepositGold));
    }

    [Fact]
    public void ATabSendsTheOptionOfItsListAndWaitsForIt()
    {
        var flow = WithMainMenu(RetailVendor);

        Assert.Equal(MerchantStep.Option(0x0013, null), flow.Request(MerchantRequest.Show(MerchantListKind.Sell)));
        Assert.True(flow.IsWaiting);
        Assert.Null(flow.Request(MerchantRequest.Show(MerchantListKind.Buy)));
        Assert.Null(flow.OnMenu(NPC, MenuType.ShowPlayerItems, 0x0050, []));
        Assert.False(flow.IsWaiting);
        Assert.Equal(MerchantListKind.Sell, flow.ListShown);
    }

    [Fact]
    public void ATabForTheListThatShowsSendsNothing()
    {
        var flow = WithMainMenu(HybrasylVendor);
        flow.OnMenu(NPC, MenuType.ShowItems, 0xFF11, []);

        Assert.Null(flow.Request(MerchantRequest.Show(MerchantListKind.Buy)));
        Assert.True(flow.CanShow(MerchantListKind.Buy));
    }

    //retail closes a merchant list on the client with no packet: a pick then needs the option again
    [Fact]
    public void AClosedListNeedsItsOptionAgain()
    {
        var flow = WithMainMenu(HybrasylVendor);
        flow.OnMenu(NPC, MenuType.ShowPlayerItems, 0xFF14, []);

        flow.OnListClosed();

        Assert.Equal(MerchantStep.Option(0xFF02, null), flow.Request(MerchantRequest.PickSlot(MerchantListKind.Sell, 4)));
    }

    // the retail text

    [Fact]
    public void OnRetailTheOptionThatTheFlowSentNamesTheList()
    {
        var flow = WithMainMenu(RetailVendor);

        flow.Request(MerchantRequest.PickSlot(MerchantListKind.Sell, 9));

        Assert.Equal(MerchantStep.ItemSlot(0x0077, 9), flow.OnMenu(NPC, MenuType.ShowPlayerItems, 0x0077, []));
    }

    [Fact]
    public void AnOptionThatThePlayerPickedNamesTheList()
    {
        var flow = WithMainMenu(RetailVendor);

        flow.OnOptionPicked("Buy items");
        flow.OnMenu(NPC, MenuType.ShowItems, 0x0077, []);

        Assert.Equal(MerchantListKind.Buy, flow.ListShown);
    }

    //the text of an option names only the menu that answers it: after a refusal, a later list is not that list
    [Fact]
    public void TheTextOfAnOptionIsUsedOnce()
    {
        var flow = WithMainMenu(RetailVendor);

        flow.OnOptionPicked("Buy items");
        flow.OnDialog();
        flow.OnMenu(NPC, MenuType.ShowItems, 0x0077, []);

        Assert.Equal(MerchantListKind.Other, flow.ListShown);

        flow.OnOptionPicked("Buy items");
        flow.OnMenu(NPC, MenuType.ShowItems, 0x0077, []);
        flow.OnMenu(NPC, MenuType.ShowItems, 0x0078, []);

        Assert.Equal(MerchantListKind.Other, flow.ListShown);
    }

    // the reply forms

    [Theory]
    [InlineData(MerchantListKind.Buy, MenuType.ShowItems, 0xFF11, MerchantStepKind.Name)]
    [InlineData(MerchantListKind.Withdraw, MenuType.ShowItems, 0xFF21, MerchantStepKind.Name)]
    [InlineData(MerchantListKind.LearnSkill, MenuType.ShowSkills, 0xFF30, MerchantStepKind.Name)]
    [InlineData(MerchantListKind.Repair, MenuType.ShowPlayerItems, 0xFF40, MerchantStepKind.ItemSlot)]
    [InlineData(MerchantListKind.ForgetSpell, MenuType.ShowPlayerSpells, 0xFF37, MerchantStepKind.Slot)]
    public void EachListIsPickedTheWayItsReplyIsRead(MerchantListKind kind, MenuType type, ushort pursuit, MerchantStepKind expected)
    {
        var flow = new MerchantFlow(() => Now);
        flow.OnMenu(NPC, type, pursuit, []);

        var request = expected == MerchantStepKind.Name ? MerchantRequest.PickName(kind, "Thing") : MerchantRequest.PickSlot(kind, 5);

        Assert.Equal(expected, flow.Request(request)?.Kind);
    }

    //the reply form follows the list type: an other list of a catalog is picked by name, of the player's items by slot
    [Theory]
    [InlineData(MenuType.ShowItems, true, MerchantStepKind.Name)]
    [InlineData(MenuType.ShowPlayerItems, false, MerchantStepKind.ItemSlot)]
    public void AnOtherListIsPickedByTheFormOfItsType(MenuType type, bool byName, MerchantStepKind expected)
    {
        var flow = new MerchantFlow(() => Now);
        flow.OnMenu(NPC, type, 0x0042, []);
        var request = byName ? MerchantRequest.PickName(MerchantListKind.Other, "Relic") : MerchantRequest.PickSlot(MerchantListKind.Other, 4);

        Assert.Equal(expected, flow.Request(request)?.Kind);
    }

    //a pick that does not carry what its list needs sends nothing: a slot for a catalog, a name for the player's items
    [Fact]
    public void APickThatDoesNotFitItsListSendsNothing()
    {
        var flow = new MerchantFlow(() => Now);
        flow.OnMenu(NPC, MenuType.ShowItems, 0xFF11, []);

        Assert.Null(flow.Request(MerchantRequest.PickSlot(MerchantListKind.Buy, 3)));

        flow.OnMenu(NPC, MenuType.ShowPlayerItems, 0xFF14, []);

        Assert.Null(flow.Request(MerchantRequest.PickName(MerchantListKind.Sell, "Apple")));
    }

    [Fact]
    public void TheGoldOptionsGoAsOptionsAndWaitForTheirAnswer()
    {
        var flow = WithMainMenu(HybrasylVendor);

        Assert.True(flow.HasOption(MerchantOption.WithdrawGold));
        Assert.Equal(MerchantStep.Option(0xFF04, null), flow.RequestOption(MerchantOption.WithdrawGold));
        Assert.True(flow.IsWaiting);

        flow.OnMenu(NPC, MenuType.TextEntry, 0xFF24, []);

        Assert.False(flow.IsWaiting);
    }

    //Deposit, then Withdraw before the first answer, on a retail server: the second option does not go, so the
    //answer keeps the name of the option that it answers
    [Fact]
    public void ASecondGoldOptionWaitsForTheFirstAnswer()
    {
        var flow = WithMainMenu([new("Deposit Gold", 0x0031), new("Withdraw Gold", 0x0032)]);

        Assert.NotNull(flow.RequestOption(MerchantOption.DepositGold));
        Assert.False(flow.CanRequestOption(MerchantOption.WithdrawGold));
        Assert.Null(flow.RequestOption(MerchantOption.WithdrawGold));

        flow.OnMenu(NPC, MenuType.TextEntryWithArgs, 0x0040, []);

        Assert.Equal(MerchantOption.DepositGold, flow.GoldEntryShown);
    }

    //a request can give its own time limit (the Vault's refresh); the option of a dialogue after it waits the whole time
    [Fact]
    public void ARequestGivesItsTimeLimitAndTheNextWaitTakesItsOwn()
    {
        var flow = WithMainMenu(HybrasylVendor);

        Assert.NotNull(flow.Request(MerchantRequest.Show(MerchantListKind.Buy), 100));

        Now = 99;
        Assert.True(flow.IsWaiting);

        Now = 100;
        Assert.False(flow.IsWaiting);

        flow.OnOptionPicked("Talk");

        Now = 100 + MerchantFlow.WAIT_MS - 1;
        Assert.True(flow.IsWaiting);

        Now = 100 + MerchantFlow.WAIT_MS;
        Assert.False(flow.IsWaiting);
    }

    //a server that does not answer does not lock the options
    [Fact]
    public void AnOptionCanGoAgainAfterTheWait()
    {
        var flow = WithMainMenu([new("Deposit Gold", 0x0031), new("Withdraw Gold", 0x0032)]);

        Assert.NotNull(flow.RequestOption(MerchantOption.DepositGold));

        Now = MerchantFlow.WAIT_MS - 1;

        Assert.Null(flow.RequestOption(MerchantOption.DepositGold));

        Now = MerchantFlow.WAIT_MS;

        Assert.NotNull(flow.RequestOption(MerchantOption.DepositGold));
    }

    //the vault's gold buttons grey out while a request waits, as the tabs do, and for an option that the NPC lacks
    [Fact]
    public void AGoldOptionCanGoOnlyWhenTheNpcHasItAndNoRequestWaits()
    {
        var flow = WithMainMenu(HybrasylVendor);

        Assert.True(flow.CanRequestOption(MerchantOption.DepositGold));
        Assert.False(flow.CanRequestOption(MerchantOption.Repair));

        flow.Request(MerchantRequest.PickSlot(MerchantListKind.Deposit, 3));

        Assert.True(flow.IsWaiting);
        Assert.False(flow.CanRequestOption(MerchantOption.DepositGold));
    }

    [Fact]
    public void AnOptionOfAMenuWithAnArgumentCarriesTheArgument()
    {
        var flow = new MerchantFlow(() => Now);
        flow.OnMenu(NPC, MenuType.MenuWithArgs, 0, HybrasylVendor, "token");

        Assert.Equal(MerchantStep.Option(0xFF02, "token"), flow.Request(MerchantRequest.Show(MerchantListKind.Sell)));
    }

    //a sell list names the slots that may be sold, and takes the item that each of them held when it came; a pick of
    //another item, or of an item in a slot that the list does not name, sends nothing, at once or when the list comes
    [Fact]
    public void APickThatTheSellListDoesNotTakeSendsNothing()
    {
        var flow = WithMainMenu(HybrasylVendor);
        flow.OnMenu(NPC, MenuType.ShowPlayerItems, 0xFF14, [], items: Items((3, "Apple"), (5, "Pear"), (9, "Rose")));

        Assert.True(flow.ListTakes(5, "Pear"));
        Assert.False(flow.ListTakes(5, "Apple"));
        Assert.False(flow.ListTakes(4, "Pear"));
        Assert.False(flow.ListTakes(5, null));
        Assert.Null(flow.Request(MerchantRequest.PickSlot(MerchantListKind.Sell, 3, "Sword")));
        Assert.Equal(MerchantStep.ItemSlot(0xFF14, 9, "Rose"), flow.Request(MerchantRequest.PickSlot(MerchantListKind.Sell, 9, "Rose")));

        flow.OnListClosed();
        flow.Request(MerchantRequest.PickSlot(MerchantListKind.Sell, 4, "Sword"));

        Assert.Null(flow.OnMenu(NPC, MenuType.ShowPlayerItems, 0xFF14, [], items: Items((3, "Apple"))));
    }

    //a swap, a compact or a use changes a slot that the list names: the list is stale, and a pick asks for it again
    [Fact]
    public void AListWhoseSlotsChangedIsStale()
    {
        var flow = WithMainMenu(HybrasylVendor);
        flow.OnMenu(NPC, MenuType.ShowPlayerItems, 0xFF14, [], items: Items((3, "Apple"), (5, "Pear")));
        Dictionary<byte, string> now = new() { [3] = "Apple", [5] = "Pear", [7] = "Rose" };

        Assert.False(flow.ListIsStale(slot => now.GetValueOrDefault(slot)));

        now[5] = "Rose";
        Assert.True(flow.ListIsStale(slot => now.GetValueOrDefault(slot)));

        now.Remove(5);
        Assert.True(flow.ListIsStale(slot => now.GetValueOrDefault(slot)));
    }

    private static Dictionary<byte, string> Items(params (byte Slot, string Item)[] items)
        => items.ToDictionary(item => item.Slot, item => item.Item);

    //the items of a sell or deposit list can change after it came, so its tab asks for it again; a catalog tab does not
    [Fact]
    public void TheTabOfAListOfThePlayersItemsAsksForTheListAgain()
    {
        var flow = WithMainMenu(HybrasylVendor);
        flow.OnMenu(NPC, MenuType.ShowPlayerItems, 0xFF14, [], items: Items((3, "Apple")));

        Assert.Equal(MerchantStep.Option(0xFF02, null), flow.Request(MerchantRequest.Show(MerchantListKind.Sell)));
    }

    //Hybrasyl answers a refused gold amount with one option, "Go back", that has the pursuit of the gold option: it is not
    //a main menu, so the other options stay
    [Theory]
    [InlineData(0xFF04)]
    [InlineData(0xFF06)]
    public void TheGoBackMenuOfARefusedGoldAmountKeepsTheMainMenu(int pursuit)
    {
        var flow = WithMainMenu(HybrasylVendor);

        flow.OnMenu(NPC, MenuType.Menu, 0, [new MerchantMenuOption("Go back", (ushort)pursuit)]);

        Assert.False(flow.LastWasMainMenu);
        Assert.True(flow.CanShow(MerchantListKind.Withdraw));
        Assert.True(flow.CanShow(MerchantListKind.Deposit));
        Assert.True(flow.HasOption(MerchantOption.DepositGold));
        Assert.True(flow.HasOption(MerchantOption.WithdrawGold));
    }

    // the NPC

    //the state belongs to one NPC: another NPC's menu, even with no merchant option, forgets the last NPC's main menu, so
    //no pursuit of the last NPC goes to the new one
    [Fact]
    public void AMenuFromAnotherNpcForgetsTheLastNpc()
    {
        var flow = WithMainMenu(RetailVendor);
        flow.Request(MerchantRequest.PickSlot(MerchantListKind.Sell, 1));

        flow.OnMenu(OTHER_NPC, MenuType.Menu, 0, [new MerchantMenuOption("Hello", 0x0001)]);

        Assert.False(flow.IsWaiting);
        Assert.False(flow.CanShow(MerchantListKind.Sell));
        Assert.Null(flow.Request(MerchantRequest.Show(MerchantListKind.Buy)));
    }

    [Fact]
    public void AResetForgetsTheMenus()
    {
        var flow = WithMainMenu(HybrasylVendor);
        flow.Request(MerchantRequest.PickSlot(MerchantListKind.Sell, 1));

        flow.Reset();

        Assert.False(flow.IsWaiting);
        Assert.False(flow.CanShow(MerchantListKind.Sell));
        Assert.Null(flow.ListShown);
    }

    // the gold entry (BRIG-203): the text entry that answers a gold deposit or withdraw

    //on Hybrasyl the pursuit of the text entry names the gold, whatever option opened it
    [Theory]
    [InlineData(0xFF25, MerchantOption.DepositGold)]
    [InlineData(0xFF24, MerchantOption.WithdrawGold)]
    public void AHybrasylGoldEntryIsKnownByItsPursuit(int pursuit, MerchantOption gold)
    {
        var flow = WithMainMenu(HybrasylVendor);

        flow.OnMenu(NPC, MenuType.TextEntry, (ushort)pursuit, []);

        Assert.Equal(gold, flow.GoldEntryShown);
    }

    //another Hybrasyl text entry (an item count) is no gold entry, also after a gold option: only the pursuit decides
    [Fact]
    public void AnotherHybrasylTextEntryIsNoGoldEntry()
    {
        var flow = WithMainMenu(HybrasylVendor);

        Assert.NotNull(flow.RequestOption(MerchantOption.DepositGold));
        flow.OnMenu(NPC, MenuType.TextEntry, 0xFF22, []);

        Assert.Null(flow.GoldEntryShown);
    }

    //on retail the text of the option that opened the entry names the gold; the Vault's D and W send that option
    [Theory]
    [InlineData(MerchantOption.DepositGold)]
    [InlineData(MerchantOption.WithdrawGold)]
    public void ARetailGoldEntryIsKnownByTheOptionThatOpenedIt(MerchantOption gold)
    {
        var flow = WithMainMenu([new("Deposit Gold", 0x0031), new("Withdraw Gold", 0x0032), new("Talk", 0x0033)]);

        Assert.NotNull(flow.RequestOption(gold));
        flow.OnMenu(NPC, MenuType.TextEntryWithArgs, 0x0040, []);

        Assert.Equal(gold, flow.GoldEntryShown);
    }

    //a Hybrasyl script's text entry (a pursuit under 0xFF00) is no gold entry, though an option text names gold
    [Fact]
    public void AHybrasylScriptTextEntryIsNoGoldEntry()
    {
        var flow = WithMainMenu(HybrasylVendor);

        flow.OnOptionPicked("Deposit coins at the shrine");
        flow.OnMenu(NPC, MenuType.TextEntry, 0x0042, []);

        Assert.Null(flow.GoldEntryShown);
    }

    //a script's option that names gold and a deposit is no bank option, so the text entry after it takes any text
    [Fact]
    public void AScriptOptionThatNamesAGoldDepositOpensNoGoldEntry()
    {
        var flow = WithMainMenu(RetailVendor);

        flow.OnOptionPicked("Ask about the gold deposit");
        flow.OnMenu(NPC, MenuType.TextEntry, 0x0040, []);

        Assert.Null(flow.GoldEntryShown);
    }

    [Fact]
    public void ARetailTextEntryOfNoKnownKindIsNoGoldEntry()
    {
        var flow = WithMainMenu(RetailVendor);

        flow.OnOptionPicked("Talk");
        flow.OnMenu(NPC, MenuType.TextEntry, 0x0040, []);

        Assert.Null(flow.GoldEntryShown);
    }

    //the gold entry ends with the next menu, a dialogue and the end of the session
    [Fact]
    public void TheGoldEntryEndsWithTheNextMenuADialogueAndAReset()
    {
        var flow = WithMainMenu(HybrasylVendor);

        void Entry() => flow.OnMenu(NPC, MenuType.TextEntry, 0xFF25, []);

        Entry();
        flow.OnMenu(NPC, MenuType.Menu, 0, HybrasylVendor);
        Assert.Null(flow.GoldEntryShown);

        Entry();
        flow.OnDialog();
        Assert.Null(flow.GoldEntryShown);

        Entry();
        flow.Reset();
        Assert.Null(flow.GoldEntryShown);
    }

    // one pick at a time

    //Hybrasyl keeps one item that waits for its amount, and the prompt does not name it: a second pick before the prompt
    //would take the amount of the first one. It does not go until the prompt comes
    [Fact]
    public void ASecondBuyDoesNotGoUntilThePromptOfTheFirstOne()
    {
        var flow = WithMainMenu(HybrasylVendor);
        flow.OnMenu(NPC, MenuType.ShowItems, 0xFF11, []);

        Assert.Equal(MerchantStep.Name(0xFF11, "Apple"), flow.Request(MerchantRequest.PickName(MerchantListKind.Buy, "Apple")));
        Assert.Null(flow.Request(MerchantRequest.PickName(MerchantListKind.Buy, "Pear")));

        //the prompt ends the list, so the next buy asks for it again
        flow.OnMenu(NPC, MenuType.TextEntry, 0xFF12, []);

        Assert.Equal(MerchantStep.Option(0xFF01, null), flow.Request(MerchantRequest.PickName(MerchantListKind.Buy, "Pear")));
    }

    //a pick that waited for its list goes when the list comes: the list is not its answer, so a second pick still waits
    //for the prompt
    [Fact]
    public void APickThatWaitedForItsListHoldsTheNextPickUntilThePrompt()
    {
        var flow = WithMainMenu(HybrasylVendor);
        flow.Request(MerchantRequest.PickName(MerchantListKind.Buy, "Apple"));

        Assert.Equal(MerchantStep.Name(0xFF11, "Apple"), flow.OnMenu(NPC, MenuType.ShowItems, 0xFF11, []));
        Assert.Null(flow.Request(MerchantRequest.PickName(MerchantListKind.Buy, "Pear")));

        flow.OnDialog();

        Assert.NotNull(flow.Request(MerchantRequest.PickName(MerchantListKind.Buy, "Pear")));
    }

    //a pick with no answer does not hold the next one for longer than the wait time; a dropped pick holds nothing
    [Fact]
    public void APickWithNoAnswerHoldsTheNextOneForTheWaitTimeAtMost()
    {
        var flow = WithMainMenu(HybrasylVendor);
        flow.OnMenu(NPC, MenuType.ShowItems, 0xFF11, []);
        flow.Request(MerchantRequest.PickName(MerchantListKind.Buy, "Apple"));

        Now += MerchantFlow.WAIT_MS;
        Assert.NotNull(flow.Request(MerchantRequest.PickName(MerchantListKind.Buy, "Pear")));

        flow.OnPickDropped();
        Assert.NotNull(flow.Request(MerchantRequest.PickName(MerchantListKind.Buy, "Rose")));
    }

    //a retail withdraw list that comes after a deposit asked for its list: it shows, and the deposit and the text of its
    //option stay, so its list is still known as a deposit list and takes the pick
    [Fact]
    public void ALateWithdrawListKeepsTheRequestThatWaits()
    {
        var flow = WithMainMenu([new("Withdraw Item", 0x0021), new("Deposit Item", 0x0022)]);
        Assert.Equal(MerchantStep.Option(0x0022, null), flow.Request(MerchantRequest.PickSlot(MerchantListKind.Deposit, 3, "Apple")));

        Assert.True(flow.OnLateList(MenuType.ShowItems, 0x0050, MerchantListKind.Withdraw));
        Assert.Equal(MerchantListKind.Withdraw, flow.ListShown);
        Assert.True(flow.IsWaiting);

        Assert.Equal(
            MerchantStep.ItemSlot(0x0051, 3, "Apple"),
            flow.OnMenu(NPC, MenuType.ShowPlayerItems, 0x0051, [], items: new Dictionary<byte, string> { [3] = "Apple" }));
    }

    //a list of another kind is no late withdraw list, and a withdraw list is the answer of a withdraw that waits for it
    [Fact]
    public void ALateListIsOnlyAWithdrawListThatNoWithdrawWaitsFor()
    {
        var flow = WithMainMenu(HybrasylVendor);
        flow.Request(MerchantRequest.PickSlot(MerchantListKind.Deposit, 3, "Apple"));

        Assert.False(flow.OnLateList(MenuType.ShowPlayerItems, 0xFF23, MerchantListKind.Withdraw));
        Assert.Null(flow.ListShown);

        var withdrawing = WithMainMenu(HybrasylVendor);
        withdrawing.Request(MerchantRequest.PickName(MerchantListKind.Withdraw, "Apple"));

        Assert.False(withdrawing.OnLateList(MenuType.ShowItems, 0xFF21, MerchantListKind.Withdraw));
        Assert.True(withdrawing.IsWaiting);
    }
}
