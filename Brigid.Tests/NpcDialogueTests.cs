#region
using Brigid.Systems;
using Chaos.DarkAges.Definitions;
using DALib.Networking.Packets.Server;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-201: the state of each NPC dialogue and menu, and the packets of each step, which are the send rules of the
///     NPC session of the classic HUDs before the move; the route of the dialogue on each HUD; and the one reply that waits.
/// </summary>
public sealed class NpcDialogueTests
{
    private const uint SOURCE = 77;
    private const byte CREATURE = 1;
    private const ushort PURSUIT = 12;
    private const ushort DIALOG = 5;

    private static NpcDialogPacket Dialog(DialogType type, NpcDialog? body = null, bool next = true, bool previous = true)
        => new()
        {
            DialogType = (NpcDialogType)(byte)type,
            ObjectType = CREATURE,
            SourceId = SOURCE,
            PursuitId = PURSUIT,
            DialogId = DIALOG,
            HasNextButton = next,
            HasPreviousButton = previous,
            Name = "Aingeal",
            Text = "Hello.",
            Body = body ?? new TextDialog()
        };

    internal static NpcMenuPacket Menu(MenuType type, NpcMenu menu)
        => new()
        {
            MenuType = (NpcMenuType)(byte)type,
            EntityType = CREATURE,
            SourceId = SOURCE,
            Name = "Aingeal",
            Text = "What do you want?",
            Menu = menu
        };

    private static NpcDialogue Showing(NpcDialogPacket packet)
    {
        var dialogue = new NpcDialogue();
        dialogue.Show(packet);

        return dialogue;
    }

    private static NpcDialogue Showing(NpcMenuPacket packet)
    {
        var dialogue = new NpcDialogue();
        dialogue.Show(packet);

        return dialogue;
    }

    [Fact]
    public void ANormalDialogueHasTextAndPages()
    {
        var dialogue = Showing(Dialog(DialogType.Normal, next: true, previous: false));

        Assert.Equal(NpcDialogueState.Text, dialogue.State);
        Assert.True(dialogue.IsOpen);
        Assert.True(dialogue.IsDialogOpcode);
        Assert.Equal("Aingeal", dialogue.Name);
        Assert.Equal("Hello.", dialogue.Text);
        Assert.True(dialogue.HasNext);
        Assert.False(dialogue.HasPrevious);
    }

    [Fact]
    public void TheSourceOfAnItemDialogueOrMenuIsAnItem()
    {
        var dialog = Dialog(DialogType.Normal);
        dialog.ObjectType = NpcDialogPacket.ObjectTypeItem;
        var menu = Menu(MenuType.Menu, new OptionsMenu { Options = [] });
        menu.EntityType = NpcDialogPacket.ObjectTypeItem;

        Assert.True(Showing(dialog).FromItem);
        Assert.True(Showing(menu).FromItem);
        Assert.False(Showing(Dialog(DialogType.Normal)).FromItem);
    }

    //a menu has no pages: a Next or Previous after a dialogue does not send the dialogue's id against the menu
    [Fact]
    public void AMenuAfterADialogueKeepsNoDialogIdAndSendsNoStep()
    {
        var dialogue = Showing(Dialog(DialogType.Normal));
        dialogue.Show(Menu(MenuType.Menu, new OptionsMenu { Options = [new NpcMenuOption("Buy", 3)] }));

        Assert.Equal(0, dialogue.DialogId);
        Assert.Null(dialogue.Next());
        Assert.Null(dialogue.Previous());
        Assert.Null(dialogue.CurrentDialogType);
        Assert.Equal(MenuType.Menu, dialogue.CurrentMenuType);
    }

    [Fact]
    public void AnEndedDialogueIsNotAnItem()
    {
        var dialog = Dialog(DialogType.Normal);
        dialog.ObjectType = NpcDialogPacket.ObjectTypeItem;
        var dialogue = Showing(dialog);

        dialogue.End();

        Assert.False(dialogue.FromItem);
        Assert.Null(dialogue.CurrentDialogType);
    }

    [Fact]
    public void AClosedDialogueSendsItsPursuitAndDialogIdBack()
        => Assert.Equal(new DialogReply(CREATURE, SOURCE, PURSUIT, DIALOG), Showing(Dialog(DialogType.Normal)).Close());

    [Fact]
    public void AClosedMenuSendsNothing()
        => Assert.Null(Showing(Menu(MenuType.Menu, new OptionsMenu { Options = [new NpcMenuOption("Buy", 3)] })).Close());

    [Fact]
    public void PreviousNextAndTopStepTheDialogue()
    {
        var dialogue = Showing(Dialog(DialogType.Normal));

        Assert.Equal(new DialogReply(CREATURE, SOURCE, PURSUIT, DIALOG + 1), dialogue.Next());
        Assert.Equal(new DialogReply(CREATURE, SOURCE, PURSUIT, DIALOG - 1), dialogue.Previous());
        Assert.Equal(new ClickReply(SOURCE), dialogue.Top());
    }

    [Theory]
    [InlineData(DialogType.DialogMenu)]
    [InlineData(DialogType.CreatureMenu)]
    public void AnOptionOfADialogueGoesWithItsNumberFromOne(DialogType type)
    {
        var dialogue = Showing(Dialog(type, new OptionsDialog { Options = ["Yes", "No"] }));

        Assert.Equal(NpcDialogueState.Options, dialogue.State);
        Assert.Equal(["Yes", "No"], dialogue.Choices.Select(choice => choice.Text));
        Assert.Equal(
            new DialogReply(CREATURE, SOURCE, PURSUIT, DIALOG + 1, DialogArgsType.MenuResponse, 2),
            dialogue.PickOption(1));
        Assert.Null(dialogue.PickOption(2));
        Assert.Null(dialogue.PickOption(-1));
    }

    [Fact]
    public void AnOptionOfAMenuGoesWithItsPursuit()
    {
        var dialogue = Showing(Menu(MenuType.Menu, new OptionsMenu { Options = [new NpcMenuOption("Buy", 3), new NpcMenuOption("Sell", 4)] }));

        Assert.Equal(NpcDialogueState.Options, dialogue.State);
        Assert.False(dialogue.IsDialogOpcode);
        Assert.Equal(new MenuReply(CREATURE, SOURCE, 4), dialogue.PickOption(1));
    }

    [Fact]
    public void AnOptionOfAMenuWithAnArgumentSendsTheArgument()
    {
        var dialogue = Showing(
            Menu(MenuType.MenuWithArgs, new OptionsWithArgumentMenu { Argument = "Sword", Options = [new NpcMenuOption("Repair", 9)] }));

        var reply = Assert.IsType<MenuReply>(dialogue.PickOption(0));

        Assert.Equal((ushort)9, reply.PursuitId);
        Assert.Equal(["Sword"], reply.Args!);
    }

    [Fact]
    public void ATextOfATextEntryDialogueGoesAsATextResponse()
    {
        var dialogue = Showing(Dialog(DialogType.TextEntry, new TextInputDialog { TopCaption = "Name:", InputLength = 12, BottomCaption = "" }));

        Assert.Equal(NpcDialogueState.Prompt, dialogue.State);
        Assert.Equal("Name:", dialogue.PromptTop);
        Assert.Equal(12, dialogue.PromptLength);
        Assert.False(dialogue.HasNext);

        var reply = Assert.IsType<DialogReply>(Assert.Single(dialogue.SubmitText("Brigid")));

        Assert.Equal(DIALOG + 1, reply.DialogId);
        Assert.Equal(DialogArgsType.TextResponse, reply.ArgsType);
        Assert.Equal(["Brigid"], reply.Args!);
    }

    [Fact]
    public void APromptWithNoLengthTakes255Characters()
        => Assert.Equal(255, Showing(Dialog(DialogType.TextEntry, new TextInputDialog { TopCaption = "", InputLength = 0, BottomCaption = "" })).PromptLength);

    [Fact]
    public void ASpeakDialogueSaysThePromptTheTextAndTheEpilogFirst()
    {
        var dialogue = Showing(Dialog(DialogType.Speak, new TextInputDialog { TopCaption = "I swear by", InputLength = 20, BottomCaption = "forever." }));

        var replies = dialogue.SubmitText("Danaan");

        Assert.Equal(2, replies.Count);
        Assert.Equal(new SayReply("I swear by Danaan forever."), replies[0]);

        var reply = Assert.IsType<DialogReply>(replies[1]);

        Assert.Equal(DialogArgsType.TextResponse, reply.ArgsType);
        Assert.Equal(["Danaan"], reply.Args!);
    }

    [Fact]
    public void ASpeakDialogueSaysNoEmptyCaption()
    {
        var dialogue = Showing(Dialog(DialogType.Speak, new TextInputDialog { TopCaption = "", InputLength = 20, BottomCaption = "" }));

        Assert.Equal(new SayReply("Danaan"), dialogue.SubmitText("Danaan")[0]);
    }

    [Theory]
    [InlineData(MenuType.TextEntry, false)]
    [InlineData(MenuType.TextEntryWithArgs, true)]
    public void ATextOfAMenuGoesWithTheArgumentBeforeIt(MenuType type, bool withArgs)
    {
        NpcMenu body = withArgs
            ? new TextEntryWithArgumentMenu { Argument = "Ring", PursuitId = 30 }
            : new TextEntryMenu { PursuitId = 30 };
        var dialogue = Showing(Menu(type, body));

        Assert.Equal(NpcDialogueState.Prompt, dialogue.State);

        var reply = Assert.IsType<MenuReply>(Assert.Single(dialogue.SubmitText("3")));

        Assert.Equal((ushort)30, reply.PursuitId);
        Assert.Equal(withArgs ? ["Ring", "3"] : ["3"], reply.Args!);
    }

    [Fact]
    public void TheProtectedPromptSendsTheIdAndThePassword()
    {
        var dialogue = Showing(Dialog(DialogType.Protected));

        Assert.Equal(NpcDialogueState.Protected, dialogue.State);

        var reply = Assert.IsType<DialogReply>(dialogue.SubmitProtected("brigid", "secret"));

        Assert.Equal(DialogArgsType.TextResponse, reply.ArgsType);
        Assert.Equal(DIALOG + 1, reply.DialogId);
        Assert.Equal(["brigid", "secret"], reply.Args!);
    }

    [Fact]
    public void AnEntryOfThePlayersItemsGoesAsItsInventorySlot()
    {
        var dialogue = Showing(Menu(MenuType.ShowPlayerItems, new PlayerItemListMenu { PursuitId = 40, Slots = [3, 7] }));

        Assert.Equal(NpcDialogueState.List, dialogue.State);
        Assert.Equal([(byte)3, (byte)7], dialogue.ItemSlots);
        Assert.Equal(new MenuSlotReply(CREATURE, SOURCE, 40, PanelType.Inventory, 7), dialogue.PickListEntry(7, "Apple"));
        Assert.Null(dialogue.PickListEntry(null, "Apple"));
    }

    [Theory]
    [InlineData(MenuType.ShowPlayerSkills, PanelType.SkillBook)]
    [InlineData(MenuType.ShowPlayerSpells, PanelType.SpellBook)]
    public void AnEntryOfThePlayersAbilitiesGoesAsItsSlot(MenuType type, PanelType book)
    {
        var dialogue = Showing(Menu(type, new TextEntryMenu { PursuitId = 41 }));

        Assert.Equal(new MenuSlotReply(CREATURE, SOURCE, 41, book, 2), dialogue.PickListEntry(2, "Assail"));
        Assert.Null(dialogue.PickListEntry(null, "Assail"));
    }

    [Fact]
    public void AnEntryOfTheNpcsAbilitiesGoesAsItsName()
    {
        var dialogue = Showing(Menu(MenuType.ShowSkills, new TextEntryMenu { PursuitId = 42 }));

        Assert.Equal(["Assail"], Assert.IsType<MenuReply>(dialogue.PickListEntry(null, "Assail")).Args!);
    }

    [Fact]
    public void AMerchantEntryGoesAsItsName()
    {
        var dialogue = Showing(Menu(MenuType.ShowItems, new TextEntryMenu { PursuitId = 43 }));

        Assert.Equal(NpcDialogueState.Merchant, dialogue.State);

        var reply = Assert.IsType<MenuReply>(dialogue.PickMerchantEntry("Apple"));

        Assert.Equal((ushort)43, reply.PursuitId);
        Assert.Equal(["Apple"], reply.Args!);
    }

    [Fact]
    public void ACloseDialogueEndsTheDialogue()
    {
        var dialogue = Showing(Dialog(DialogType.Normal));

        dialogue.Show(new NpcDialogPacket { DialogType = NpcDialogType.Close, Body = new CloseDialog() });

        Assert.False(dialogue.IsOpen);
        Assert.Equal(NpcDialogueState.None, dialogue.State);
        Assert.Null(dialogue.Close());
        Assert.Null(dialogue.Next());
        Assert.Empty(dialogue.SubmitText("x"));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void ADialogueShowsInTheWindowOnTheNewHudOnly(bool newHud, bool inWindow)
        => Assert.Equal(inWindow, NpcMenuRoute.DialogueInWindow(newHud, Showing(Dialog(DialogType.Normal))));

    //the window shows a text, options, a prompt and the Protected prompt; every list shows in another window
    [Theory]
    [InlineData(MenuType.ShowItems, false)]
    [InlineData(MenuType.ShowSkills, false)]
    [InlineData(MenuType.ShowSpells, false)]
    [InlineData(MenuType.ShowPlayerSkills, false)]
    [InlineData(MenuType.ShowPlayerSpells, false)]
    [InlineData(MenuType.ShowPlayerItems, false)]
    [InlineData(MenuType.TextEntry, true)]
    public void TheWindowTakesTheStatesItShows(MenuType type, bool inWindow)
    {
        NpcMenu body = type == MenuType.ShowPlayerItems ? new PlayerItemListMenu { Slots = [1] } : new TextEntryMenu();

        Assert.Equal(inWindow, NpcMenuRoute.DialogueInWindow(true, Showing(Menu(type, body))));
    }

    [Theory]
    [InlineData(DialogType.DialogMenu)]
    [InlineData(DialogType.TextEntry)]
    [InlineData(DialogType.Protected)]
    public void TheWindowTakesEachDialogue(DialogType type)
        => Assert.True(NpcMenuRoute.DialogueInWindow(true, Showing(Dialog(type, type == DialogType.DialogMenu ? new OptionsDialog { Options = ["A"] } : null))));

    //BRIG-203: a menu's text entry that asks for gold shows in the Gold modal on the new HUD; a retail layout, another text
    //entry, a dialogue's text entry and other states do not
    [Theory]
    [InlineData(true, MerchantOption.DepositGold, true)]
    [InlineData(true, MerchantOption.WithdrawGold, true)]
    [InlineData(false, MerchantOption.DepositGold, false)]
    [InlineData(true, null, false)]
    public void AGoldEntryShowsInTheGoldModalOnTheNewHud(bool newHud, MerchantOption? gold, bool inGold)
        => Assert.Equal(inGold, NpcMenuRoute.DialogueInGold(newHud, Showing(Menu(MenuType.TextEntry, new TextEntryMenu())), gold));

    [Fact]
    public void OnlyAMenuTextEntryShowsInTheGoldModal()
    {
        Assert.False(NpcMenuRoute.DialogueInGold(true, Showing(Dialog(DialogType.TextEntry, new TextInputDialog { TopCaption = "", InputLength = 8, BottomCaption = "" })), MerchantOption.DepositGold));
        Assert.False(NpcMenuRoute.DialogueInGold(true, Showing(Menu(MenuType.Menu, new OptionsMenu { Options = [] })), MerchantOption.DepositGold));
    }

    //the Gold modal's OK sends the amount as the text of the entry: the gold pursuit and the amount
    [Fact]
    public void TheGoldAmountIsTheTextOfTheEntry()
    {
        var dialogue = Showing(Menu(MenuType.TextEntry, new TextEntryMenu { PursuitId = 0xFF25 }));

        var reply = Assert.IsType<MenuReply>(Assert.Single(dialogue.SubmitText("500")));

        Assert.Equal(0xFF25, reply.PursuitId);
        Assert.Equal(["500"], reply.Args!);
    }

    //a hud switch moves an open dialogue from the window to the retail dialogue and back; a list stays
    [Theory]
    [InlineData(false, true, false, true)]
    [InlineData(true, false, true, true)]
    [InlineData(true, true, false, false)]
    [InlineData(false, false, true, false)]
    [InlineData(false, false, false, false)]
    public void AHudSwitchMovesTheDialogue(bool newHud, bool windowShows, bool sessionShows, bool moves)
        => Assert.Equal(moves, NpcMenuRoute.DialogueMoves(newHud, windowShows, sessionShows, Showing(Dialog(DialogType.Normal))));

    [Fact]
    public void AHudSwitchLeavesAMerchantListInTheSession()
        => Assert.False(NpcMenuRoute.DialogueMoves(true, false, true, Showing(Menu(MenuType.ShowItems, new TextEntryMenu()))));

    [Fact]
    public void AHudSwitchMovesNoClosedDialogue()
    {
        var dialogue = Showing(Dialog(DialogType.Normal));
        dialogue.End();

        Assert.False(NpcMenuRoute.DialogueMoves(false, true, false, dialogue));
    }

    [Fact]
    public void OneReplyWaitsUntilTheAnswer()
    {
        var dialogue = Showing(Dialog(DialogType.Normal));

        Assert.True(dialogue.TryBeginReply());
        Assert.False(dialogue.TryBeginReply());

        dialogue.Show(Dialog(DialogType.Normal));

        Assert.False(dialogue.Waiting);
        Assert.True(dialogue.TryBeginReply());

        dialogue.End();

        Assert.False(dialogue.Waiting);
    }

    //the wait is in the dialogue, not in a window, so a hud switch that shows it in the other window keeps it
    [Fact]
    public void TheWaitStaysWhenTheDialogueMoves()
    {
        var dialogue = Showing(Dialog(DialogType.Normal));
        dialogue.TryBeginReply();

        Assert.True(NpcMenuRoute.DialogueMoves(false, true, false, dialogue));
        Assert.True(dialogue.Waiting);
        Assert.False(dialogue.TryBeginReply());
    }

    [Fact]
    public void TheWaitEndsAfterTheTimeout()
    {
        var dialogue = Showing(Dialog(DialogType.Normal));
        dialogue.TryBeginReply();

        Assert.False(dialogue.Tick(NpcDialogue.REPLY_TIMEOUT_MS - 1));
        Assert.True(dialogue.Waiting);
        Assert.True(dialogue.Tick(1));
        Assert.False(dialogue.Waiting);
        Assert.False(dialogue.Tick(10000));
    }

    //a close while a reply waits sends nothing and waits for the answer for the time of a reply, no longer
    [Fact]
    public void ThePlayersCloseWaitsForTheAnswerOnlyForTheTimeout()
    {
        var dialogue = Showing(Dialog(DialogType.Normal));
        dialogue.TryBeginReply();

        Assert.Null(dialogue.CloseByPlayer());
        Assert.False(dialogue.IsOpen);
        Assert.False(dialogue.Waiting);

        dialogue.Tick(NpcDialogue.REPLY_TIMEOUT_MS);

        Assert.False(dialogue.AnswersPlayerClose(SOURCE));
    }

    [Fact]
    public void ThePlayersCloseWithNoWaitSendsTheEchoAndWaitsForNothing()
    {
        var dialogue = Showing(Dialog(DialogType.Normal));

        Assert.Equal(new DialogReply(CREATURE, SOURCE, PURSUIT, DIALOG), dialogue.CloseByPlayer());
        Assert.False(dialogue.AnswersPlayerClose(SOURCE));
    }

    //a menu closes with no packet, so nothing crosses: the answer to a pick of a menu shows (a retail bank that does not
    //answer a withdraw from an empty bank cannot hide the next menu of the NPC)
    [Fact]
    public void ACloseWhileAMenuWaitsHidesNoAnswer()
    {
        var dialogue = Showing(Menu(MenuType.Menu, new OptionsMenu { Options = [new NpcMenuOption("Withdraw Item", 3)] }));
        dialogue.TryBeginReply(NpcDialogue.EMPTY_BANK_NOTICE);

        Assert.Null(dialogue.CloseByPlayer());
        Assert.False(dialogue.AnswersPlayerClose(SOURCE));
    }

    //a new request (a click on the NPC) ends the wait for the answer to the close, so its answer shows
    [Fact]
    public void ANewRequestEndsTheWaitForTheAnswerToTheClose()
    {
        var dialogue = Showing(Dialog(DialogType.Normal));
        dialogue.TryBeginReply();
        dialogue.CloseByPlayer();

        dialogue.ForgetPlayerClose();

        Assert.False(dialogue.AnswersPlayerClose(SOURCE));
    }

    [Fact]
    public void TheAnswerOfAnotherNpcIsNotTheAnswerToTheClose()
    {
        var dialogue = Showing(Dialog(DialogType.Normal));
        dialogue.TryBeginReply();
        dialogue.CloseByPlayer();

        Assert.False(dialogue.AnswersPlayerClose(SOURCE + 1));
        Assert.True(dialogue.AnswersPlayerClose(SOURCE));
    }

    //the notice stays after the timeout, which reads it, and the next reply or dialogue clears it
    [Fact]
    public void TheTimeoutNoticeLastsUntilTheNextReply()
    {
        var dialogue = Showing(Dialog(DialogType.Normal));

        dialogue.TryBeginReply(NpcDialogue.EMPTY_BANK_NOTICE);

        Assert.Equal(NpcDialogue.EMPTY_BANK_NOTICE, dialogue.TimeoutNotice);
        Assert.True(dialogue.Tick(NpcDialogue.REPLY_TIMEOUT_MS));
        Assert.Equal(NpcDialogue.EMPTY_BANK_NOTICE, dialogue.TimeoutNotice);

        dialogue.TryBeginReply();

        Assert.Null(dialogue.TimeoutNotice);

        dialogue.Tick(NpcDialogue.REPLY_TIMEOUT_MS);
        dialogue.TryBeginReply(NpcDialogue.EMPTY_BANK_NOTICE);
        dialogue.Show(Dialog(DialogType.Normal));

        Assert.Null(dialogue.TimeoutNotice);
    }
}
