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
///     with the answer (Next, then Escape, sends one reply). A pick of a bank's withdraw option marks its wait.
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

    public NpcDialogueStepsTests() => Steps = new NpcDialogueSteps(Dialogue, Connection);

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
        Dialogue.Show(Dialog(DialogType.Normal));

        Steps.SendOnce(Dialogue.Next());
        Steps.CloseByPlayer();

        Assert.Equal([DialogCall(DIALOG + 1)], Connection.Calls);
        Assert.False(Dialogue.IsOpen);

        var answer = Dialog(DialogType.Normal, dialogId: DIALOG + 1);

        Assert.True(Dialogue.AnswersPlayerClose(answer.SourceId));

        Steps.CloseAnswer(answer);

        Assert.Equal([DialogCall(DIALOG + 1), DialogCall(DIALOG + 1)], Connection.Calls);
        Assert.False(Dialogue.IsOpen);

        //one answer is taken; the next dialogue of the NPC shows
        Assert.False(Dialogue.AnswersPlayerClose(SOURCE));
    }

    [Fact]
    public void AClosedAnswerThatIsAMenuOrACloseSendsNothing()
    {
        Dialogue.Show(Dialog(DialogType.Normal));
        Steps.SendOnce(Dialogue.Next());
        Steps.CloseByPlayer();

        Assert.True(Dialogue.AnswersPlayerClose(SOURCE));

        Steps.CloseAnswer(null);
        Steps.CloseAnswer(new NpcDialogPacket { DialogType = NpcDialogType.Close, SourceId = SOURCE, Body = new TextDialog() });

        Assert.Equal([DialogCall(DIALOG + 1)], Connection.Calls);
    }

    //the late answer of a closed dialogue does not end the dialogue of another NPC that shows now
    [Fact]
    public void AClosedAnswerLeavesTheDialogueThatShows()
    {
        Dialogue.Show(Dialog(DialogType.Normal));
        Steps.SendOnce(Dialogue.Next());
        Steps.CloseByPlayer();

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

        Assert.Equal([$"menu {CREATURE} {SOURCE} 9  [Sword]"], Connection.Calls);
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

        Assert.Equal([$"item {CREATURE} {SOURCE} 40 7", $"menu {CREATURE} {SOURCE} 41 2 []", $"click {SOURCE}"], Connection.Calls);
    }

    [Theory]
    [InlineData("Withdraw Item", true)]
    [InlineData("Withdraw Gold", false)]
    [InlineData("Buy", false)]
    public void APickOfABanksWithdrawOptionMarksItsWait(string option, bool withdraw)
    {
        Dialogue.Show(Menu(MenuType.Menu, new OptionsMenu { Options = [new NpcMenuOption(option, 3)] }));

        Steps.PickOption(0);

        Assert.Equal(withdraw, Dialogue.WaitIsWithdraw);
    }

    private sealed class RecordingConnection : INpcConnection
    {
        public List<string> Calls { get; } = [];

        public void SendDialogResponse(byte objectType, uint sourceId, ushort pursuitId, ushort dialogId, DialogArgsType argsType, byte? option, List<string>? args)
            => Calls.Add($"dialog {objectType} {sourceId} {pursuitId} {dialogId} {argsType} {option} [{string.Join(",", args ?? [])}]");

        public void SendMenuResponse(byte objectType, uint sourceId, ushort pursuitId, byte? slot, string[]? args)
            => Calls.Add($"menu {objectType} {sourceId} {pursuitId} {slot} [{string.Join(",", args ?? [])}]");

        public void SendItemMenuResponse(byte objectType, uint sourceId, ushort pursuitId, byte slot)
            => Calls.Add($"item {objectType} {sourceId} {pursuitId} {slot}");

        public void ClickEntity(uint sourceId) => Calls.Add($"click {sourceId}");

        public void SendPublicMessage(string text) => Calls.Add($"say {text}");
    }
}
