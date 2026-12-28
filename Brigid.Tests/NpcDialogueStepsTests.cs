#region
using Brigid.Systems;
using Chaos.DarkAges.Definitions;
using DALib.Networking.Packets.Server;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-201: the steps of the player in an NPC dialogue send the packets that the world screen sent before: one
///     step at a time, each argument, the close of a dialogue and of a menu, and a close while a reply waits, which goes
///     with the answer (Next, then Escape, sends one reply), or at the timeout when no answer comes. A pick of a bank's withdraw option marks its wait.
/// </summary>
public sealed class NpcDialogueStepsTests
{
    private const uint SOURCE = 77;
    private const byte CREATURE = 1;
    private const ushort PURSUIT = 12;
    private const ushort DIALOG = 5;

    private readonly NpcDialogue Dialogue = new();
    private readonly RecordingConnection Connection = new();
    private readonly NpcDialogueSteps Steps;
    private readonly List<uint> Clicked = [];

    public NpcDialogueStepsTests() => Steps = new NpcDialogueSteps(Dialogue, Connection, Clicked.Add);

    private static NpcDialogPacket Dialog(DialogType type, NpcDialog? body = null, ushort dialogId = DIALOG)
        => new()
        {
            DialogType = (NpcDialogType)(byte)type,
            ObjectType = CREATURE,
            SourceId = SOURCE,
            PursuitId = PURSUIT,
            DialogId = dialogId,
            HasNextButton = true,
            HasPreviousButton = true,
            Name = "Aingeal",
            Text = "Hello.",
            Body = body ?? new TextDialog()
        };

    private static NpcMenuPacket Menu(MenuType type, NpcMenu menu)
        => new()
        {
            MenuType = (NpcMenuType)(byte)type,
            EntityType = CREATURE,
            SourceId = SOURCE,
            Name = "Aingeal",
            Text = "What do you want?",
            Menu = menu
        };

    private static string DialogCall(ushort dialogId, DialogArgsType argsType = DialogArgsType.None, byte? option = null, params string[] args)
        => $"dialog {CREATURE} {SOURCE} {PURSUIT} {dialogId} {argsType} {option} [{string.Join(",", args)}]";

    //the player turns a page and presses Next again at once: the second reply goes inside the drop window of the first,
    //so Hybrasyl can drop it. Only the second reply stays in the calls
    private void NextSoonAfterAnotherStep(double gapMs = 0)
    {
        Dialogue.Show(Dialog(DialogType.Normal, dialogId: DIALOG - 1));
        Steps.SendOnce(Dialogue.Next());
        Dialogue.Show(Dialog(DialogType.Normal));
        Steps.Tick(gapMs, inWorld: true);
        Connection.Calls.Clear();
        Steps.SendOnce(Dialogue.Next());
    }

    //the player presses Next soon after another step, and closes the dialogue before the answer
    private void CloseWhileNextWaits()
    {
        NextSoonAfterAnotherStep();
        Steps.CloseByPlayer();
    }

    //the answer to Next comes: it does not show, and its echo goes
    private void HideAnswer()
    {
        var answer = Dialog(DialogType.Normal, dialogId: DIALOG + 1);
        Assert.True(Dialogue.AnswersPlayerClose(answer));
        Steps.CloseAnswer(answer);
    }

    [Fact]
    public void AStepGoesOnceUntilTheAnswer()
    {
        Dialogue.Show(Dialog(DialogType.Normal));

        Steps.SendOnce(Dialogue.Next());
        Steps.SendOnce(Dialogue.Next());

        Assert.Equal([DialogCall(DIALOG + 1)], Connection.Calls);
    }

    [Fact]
    public void ACloseSendsTheEchoOfTheDialogue()
    {
        Dialogue.Show(Dialog(DialogType.Normal));

        Steps.CloseByPlayer();

        Assert.Equal([DialogCall(DIALOG)], Connection.Calls);
        Assert.False(Dialogue.IsOpen);
    }

    [Fact]
    public void ACloseOfAMenuSendsNothing()
    {
        Dialogue.Show(Menu(MenuType.Menu, new OptionsMenu { Options = [new NpcMenuOption("Buy", 3)] }));

        Steps.CloseByPlayer();

        Assert.Empty(Connection.Calls);
        Assert.False(Dialogue.IsOpen);
    }

    //Next, then Escape before the answer: the close does not go as a second reply; the answer does not show, and it
    //closes with the echo of its own step
    [Fact]
    public void NextThenCloseSendsOneReplyAndTheAnswerClosesItself()
    {
        CloseWhileNextWaits();

        Assert.Equal([DialogCall(DIALOG + 1)], Connection.Calls);
        Assert.False(Dialogue.IsOpen);

        var answer = Dialog(DialogType.Normal, dialogId: DIALOG + 1);

        Assert.True(Dialogue.AnswersPlayerClose(answer));

        Steps.CloseAnswer(answer);

        Assert.Equal([DialogCall(DIALOG + 1), DialogCall(DIALOG + 1)], Connection.Calls);
        Assert.False(Dialogue.IsOpen);

        //one answer is taken; the next dialogue of the NPC shows, and the close that waited for the answer does not go
        Assert.False(Dialogue.AnswersPlayerClose(SOURCE));

        Steps.Tick(NpcDialogue.REPLY_TIMEOUT_MS, inWorld: true);

        Assert.Equal(2, Connection.Calls.Count);
    }

    //Hybrasyl drops a dialogue reply that comes within 100 ms of the one before it, and sends nothing: the close that
    //waited for the answer goes when the time of a reply ends, counted from the reply, with the echo of the page that
    //shows on the server
    [Fact]
    public void ACloseWhoseReplyHasNoAnswerGoesAtTheTimeoutOfTheReply()
    {
        NextSoonAfterAnotherStep();
        Steps.Tick(1000, inWorld: true);
        Steps.CloseByPlayer();

        Steps.Tick(NpcDialogue.REPLY_TIMEOUT_MS - 1001, inWorld: true);

        Assert.Equal([DialogCall(DIALOG + 1)], Connection.Calls);

        Steps.Tick(1, inWorld: true);

        Assert.Equal([DialogCall(DIALOG + 1), DialogCall(DIALOG)], Connection.Calls);

        Steps.Tick(NpcDialogue.REPLY_TIMEOUT_MS, inWorld: true);

        Assert.Equal(2, Connection.Calls.Count);

        //a late answer then shows
        Assert.False(Dialogue.AnswersPlayerClose(SOURCE));
    }

    //the echo of a hidden answer goes at once, also right after the reply: the connection keeps the gap that Hybrasyl
    //needs between two dialogue replies
    [Fact]
    public void TheEchoOfAHiddenAnswerGoesAtOnce()
    {
        CloseWhileNextWaits();

        HideAnswer();

        Assert.Equal([DialogCall(DIALOG + 1), DialogCall(DIALOG + 1)], Connection.Calls);

        Steps.Tick(NpcDialogue.REPLY_TIMEOUT_MS, inWorld: true);

        Assert.Equal(2, Connection.Calls.Count);
    }

    //Hybrasyl can drop a reply only inside the drop window of the reply before it. A reply after the window that has no
    //answer is lag: the server can be on the next page, where the close of this page is a Previous, so it does not go
    [Theory]
    [InlineData(NpcDialogue.DROP_WINDOW_MS - 1, true)]
    [InlineData(NpcDialogue.DROP_WINDOW_MS, false)]
    public void TheCloseGoesAtTheTimeoutOnlyWhenHybrasylCanHaveDroppedTheReply(double gapMs, bool goes)
    {
        NextSoonAfterAnotherStep(gapMs);
        Steps.CloseByPlayer();
        Steps.Tick(NpcDialogue.REPLY_TIMEOUT_MS, inWorld: true);

        Assert.Equal(goes ? [DialogCall(DIALOG + 1), DialogCall(DIALOG)] : [DialogCall(DIALOG + 1)], Connection.Calls);
    }

    //the first reply of a dialogue cannot be dropped, and its answer still does not show after the close
    [Fact]
    public void TheAnswerToAReplyThatCannotBeDroppedStillCloses()
    {
        Dialogue.Show(Dialog(DialogType.Normal));
        Steps.SendOnce(Dialogue.Next());
        Steps.CloseByPlayer();

        HideAnswer();

        Assert.Equal([DialogCall(DIALOG + 1), DialogCall(DIALOG + 1)], Connection.Calls);
    }

    //a Close from the server names no NPC: it answers the reply that waited, so the next answer of the NPC shows, and
    //the close of the player does not go
    [Fact]
    public void ACloseFromTheServerAnswersTheHiddenReply()
    {
        CloseWhileNextWaits();

        var close = new NpcDialogPacket { DialogType = NpcDialogType.Close, Body = new TextDialog() };

        Assert.True(Dialogue.AnswersPlayerClose(close));

        Steps.CloseAnswer(close);
        Steps.Tick(NpcDialogue.REPLY_TIMEOUT_MS, inWorld: true);

        Assert.False(Dialogue.AnswersPlayerClose(SOURCE));
        Assert.Equal([DialogCall(DIALOG + 1)], Connection.Calls);
    }

    //while another dialogue shows, a Close from the server closes that dialogue, not the hidden answer
    [Fact]
    public void ACloseFromTheServerClosesTheDialogueThatShows()
    {
        CloseWhileNextWaits();

        var other = Dialog(DialogType.Normal);
        other.SourceId = SOURCE + 1;
        Dialogue.Show(other);

        Assert.False(Dialogue.AnswersPlayerClose(new NpcDialogPacket { DialogType = NpcDialogType.Close, Body = new TextDialog() }));
    }

    //a new request, a transfer or a lost connection ends the wait for the answer, and the close that waited does not go
    [Fact]
    public void ANewRequestDropsTheCloseThatWaits()
    {
        CloseWhileNextWaits();

        Dialogue.ForgetPlayerClose();
        Steps.Tick(NpcDialogue.REPLY_TIMEOUT_MS, inWorld: true);

        Assert.False(Dialogue.AnswersPlayerClose(SOURCE));
        Assert.Equal([DialogCall(DIALOG + 1)], Connection.Calls);
    }

    //a click on an entity, a step of an NPC window, a lost connection or a transfer: the close that waits for the timeout
    //does not go, and the answer of the closed dialogue then shows
    [Theory]
    [InlineData("click")]
    [InlineData("step")]
    [InlineData("out of the world")]
    public void ANewRequestOrALostWorldDropsTheCloseThatWaits(string what)
    {
        NextSoonAfterAnotherStep();
        Steps.CloseByPlayer();
        Connection.Calls.Clear();

        switch (what)
        {
            case "click":
                Steps.ClickEntity(SOURCE + 1);

                break;
            case "step":
                Steps.SendMenuStep(MerchantStep.Option(0xFF01, null), CREATURE, SOURCE + 1);

                break;
        }

        Steps.Tick(NpcDialogue.REPLY_TIMEOUT_MS, inWorld: what != "out of the world");

        Assert.DoesNotContain(Connection.Calls, call => call.StartsWith("dialog"));
        Assert.False(Dialogue.AnswersPlayerClose(SOURCE));
    }

    //the Vault's list request that the close of the dialogue sends is no step of the player: the close that waits
    //stays, so the answer of the closed dialogue still closes with no show
    [Fact]
    public void AMenuStepOfTheCloseKeepsTheCloseThatWaits()
    {
        CloseWhileNextWaits();

        Steps.SendMenuStep(MerchantStep.Option(0xFF03, null), CREATURE, SOURCE, newRequest: false);

        Assert.True(Dialogue.AnswersPlayerClose(SOURCE));
    }

    //a click on an entity, Top of a dialogue too, tells the NPC windows: a list that it brings shows
    [Fact]
    public void AClickAndTopTellTheNpcWindows()
    {
        Steps.ClickEntity(SOURCE + 1);
        Dialogue.Show(Dialog(DialogType.Normal));
        Steps.SendOnce(Dialogue.Top());

        Assert.Equal([SOURCE + 1, SOURCE], Clicked);
        Assert.Equal([$"click {SOURCE + 1}", $"click {SOURCE}"], Connection.Calls);
    }

    //each step of the NPC windows goes in the reply form that it names; a pick by slot holds its slot
    [Fact]
    public void AMenuStepGoesInItsReplyForm()
    {
        Steps.SendMenuStep(MerchantStep.Option(0xFF01, null), CREATURE, SOURCE);
        Steps.SendMenuStep(MerchantStep.Option(0x0031, "args"), CREATURE, SOURCE);
        Steps.SendMenuStep(MerchantStep.Name(0xFF11, "Apple"), CREATURE, SOURCE);
        Steps.SendMenuStep(MerchantStep.ItemSlot(0xFF13, 3, "Apple"), CREATURE, SOURCE);
        Steps.SendMenuStep(MerchantStep.Slot(0x0041, PanelType.SpellBook, 2, "ioc"), CREATURE, SOURCE);

        Assert.Equal(
            [
                $"menu {CREATURE} {SOURCE} {0xFF01} []",
                $"menu {CREATURE} {SOURCE} {0x0031} [args]",
                $"menu {CREATURE} {SOURCE} {0xFF11} [Apple]",
                $"slot {CREATURE} {SOURCE} {0xFF13} Inventory 3",
                $"slot {CREATURE} {SOURCE} {0x0041} SpellBook 2"
            ],
            Connection.Calls);
    }

    [Fact]
    public void AClosedAnswerThatIsAMenuOrACloseSendsNothing()
    {
        CloseWhileNextWaits();

        Assert.True(Dialogue.AnswersPlayerClose(SOURCE));

        Steps.CloseAnswer(null);
        Steps.CloseAnswer(new NpcDialogPacket { DialogType = NpcDialogType.Close, SourceId = SOURCE, Body = new TextDialog() });

        Assert.Equal([DialogCall(DIALOG + 1)], Connection.Calls);
    }

    //the late answer of a closed dialogue does not end the dialogue of another NPC that shows now
    [Fact]
    public void AClosedAnswerLeavesTheDialogueThatShows()
    {
        CloseWhileNextWaits();

        var other = Dialog(DialogType.Normal);
        other.SourceId = SOURCE + 1;
        Dialogue.Show(other);

        Assert.True(Dialogue.AnswersPlayerClose(SOURCE));

        Steps.CloseAnswer(Dialog(DialogType.Normal, dialogId: DIALOG + 1));

        Assert.Equal(SOURCE + 1, Dialogue.SourceId);
        Assert.Equal([DialogCall(DIALOG + 1), DialogCall(DIALOG + 1)], Connection.Calls);
    }

    [Fact]
    public void AnOptionOfADialogueSendsItsNumberAndReturnsItsText()
    {
        Dialogue.Show(Dialog(DialogType.DialogMenu, new OptionsDialog { Options = ["Yes", "No"] }));

        Assert.Equal("No", Steps.PickOption(1));
        Assert.Null(Steps.PickOption(0));
        Assert.Equal([DialogCall(DIALOG + 1, DialogArgsType.MenuResponse, 2)], Connection.Calls);
    }

    [Fact]
    public void AnOptionOfAMenuSendsItsPursuitAndTheArgument()
    {
        Dialogue.Show(Menu(MenuType.MenuWithArgs, new OptionsWithArgumentMenu { Argument = "Sword", Options = [new NpcMenuOption("Repair", 9)] }));

        Steps.PickOption(0);

        Assert.Equal([$"menu {CREATURE} {SOURCE} 9 [Sword]"], Connection.Calls);
    }

    [Fact]
    public void ATextGoesAsATextResponse()
    {
        Dialogue.Show(Dialog(DialogType.TextEntry, new TextInputDialog { TopCaption = "Name:", InputLength = 12, BottomCaption = "" }));

        Steps.SubmitText("Brigid");

        Assert.Equal([DialogCall(DIALOG + 1, DialogArgsType.TextResponse, null, "Brigid")], Connection.Calls);
    }

    [Fact]
    public void ASpeakDialogueSaysTheTextFirst()
    {
        Dialogue.Show(Dialog(DialogType.Speak, new TextInputDialog { TopCaption = "I swear by", InputLength = 20, BottomCaption = "forever." }));

        Steps.SubmitText("Danaan");

        Assert.Equal(["say I swear by Danaan forever.", DialogCall(DIALOG + 1, DialogArgsType.TextResponse, null, "Danaan")], Connection.Calls);
    }

    [Fact]
    public void TheProtectedPromptSendsBothFields()
    {
        Dialogue.Show(Dialog(DialogType.Protected));

        Steps.SendOnce(Dialogue.SubmitProtected("brigid", "secret"));

        Assert.Equal([DialogCall(DIALOG + 1, DialogArgsType.TextResponse, null, "brigid", "secret")], Connection.Calls);
    }

    [Fact]
    public void AListEntryTopAndAnAbilitySlotSendTheirPackets()
    {
        Dialogue.Show(Menu(MenuType.ShowPlayerItems, new PlayerItemListMenu { PursuitId = 40, Slots = [3, 7] }));
        Steps.SendOnce(Dialogue.PickListEntry(7, "Apple"));

        Dialogue.Show(Menu(MenuType.ShowPlayerSkills, new TextEntryMenu { PursuitId = 41 }));
        Steps.SendOnce(Dialogue.PickListEntry(2, "Assail"));

        Dialogue.Show(Dialog(DialogType.Normal));
        Steps.SendOnce(Dialogue.Top());

        Assert.Equal([$"slot {CREATURE} {SOURCE} 40 Inventory 7", $"slot {CREATURE} {SOURCE} 41 SkillBook 2", $"click {SOURCE}"], Connection.Calls);
    }

    [Theory]
    [InlineData("Withdraw Item", NpcDialogue.EMPTY_BANK_NOTICE)]
    [InlineData("Withdraw Gold", null)]
    [InlineData("Buy", NpcDialogue.NO_STOCK_NOTICE)]
    [InlineData("Buy Item", NpcDialogue.NO_STOCK_NOTICE)]
    [InlineData("Buy goods", NpcDialogue.NO_STOCK_NOTICE)]
    [InlineData("Buy me a drink", null)]
    [InlineData("Sell", null)]
    public void APickGivesItsWaitTheNoticeOfTheOption(string option, string? notice)
    {
        Dialogue.Show(Menu(MenuType.Menu, new OptionsMenu { Options = [new NpcMenuOption(option, 3)] }));

        Steps.PickOption(0);

        Assert.Equal(notice, Dialogue.TimeoutNotice);
    }

    //a pick that does not go, because another one waits, must not give the wait its notice
    [Fact]
    public void ADroppedPickKeepsTheNoticeOfThePickThatWaits()
    {
        Dialogue.Show(Menu(MenuType.Menu, new OptionsMenu { Options = [new NpcMenuOption("Talk", 3), new NpcMenuOption("Buy", 4)] }));

        Steps.PickOption(0);
        Assert.Null(Steps.PickOption(1));

        Assert.Null(Dialogue.TimeoutNotice);
    }

    //the pick names only the slot, so it goes only while the slot still holds the item that the list showed
    [Fact]
    public void APickOfAListOfThePlayersItemsGoesOnlyWhileTheSlotHoldsTheItem()
    {
        Dialogue.Show(Menu(MenuType.ShowPlayerItems, new PlayerItemListMenu { PursuitId = 40, Slots = [3, 7] }));
        var inSlot = "Dirk";

        //another item is in the slot: nothing goes, and the list must show again
        Assert.False(Steps.PickListEntry(7, "Apple [2]", "Apple", (_, _) => inSlot));

        //a move of the slot waits: nothing goes, and the list stays
        inSlot = "Apple";
        Connection.HeldSlot = 7;
        Assert.True(Steps.PickListEntry(7, "Apple [2]", "Apple", (_, _) => inSlot));
        Assert.Empty(Connection.Calls);

        Connection.HeldSlot = null;
        Assert.True(Steps.PickListEntry(7, "Apple [2]", "Apple", (_, _) => inSlot));
        Assert.Equal([$"slot {CREATURE} {SOURCE} 40 {PanelType.Inventory} 7"], Connection.Calls);
    }

    //a word of a script's option is not a vendor's option: a dialogue opens no list, and a Hybrasyl menu goes by pursuit
    [Fact]
    public void AnOptionThatOpensNoListHasNoNotice()
    {
        Dialogue.Show(Dialog(DialogType.DialogMenu, new OptionsDialog { Options = ["Buy me a drink"] }));
        Steps.PickOption(0);
        Assert.Null(Dialogue.TimeoutNotice);

        Dialogue.Show(Menu(MenuType.Menu, new OptionsMenu { Options = [new NpcMenuOption("Buy me a drink", 3), new NpcMenuOption("Browse", 0xFF01)] }));
        Assert.Null(Dialogue.NoticeOf(0));
        Assert.Equal(NpcDialogue.NO_STOCK_NOTICE, Dialogue.NoticeOf(1));
    }

    private sealed class RecordingConnection : INpcConnection
    {
        public List<string> Calls { get; } = [];

        public void SendDialogResponse(byte objectType, uint sourceId, ushort pursuitId, ushort dialogId, DialogArgsType argsType, byte? option, List<string>? args)
            => Calls.Add($"dialog {objectType} {sourceId} {pursuitId} {dialogId} {argsType} {option} [{string.Join(",", args ?? [])}]");

        public void SendMenuResponse(byte objectType, uint sourceId, ushort pursuitId, string[]? args)
            => Calls.Add($"menu {objectType} {sourceId} {pursuitId} [{string.Join(",", args ?? [])}]");

        public void SendSlotMenuResponse(byte objectType, uint sourceId, ushort pursuitId, PanelType panel, byte slot)
            => Calls.Add($"slot {objectType} {sourceId} {pursuitId} {panel} {slot}");

        public void ClickEntity(uint sourceId) => Calls.Add($"click {sourceId}");

        public void SendPublicMessage(string text) => Calls.Add($"say {text}");

        public byte? HeldSlot { get; set; }

        public bool HoldsSlot(PanelType panel, byte slot) => slot == HeldSlot;
    }
}
