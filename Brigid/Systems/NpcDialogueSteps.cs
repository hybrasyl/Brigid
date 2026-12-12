#region
using Brigid.Networking;
using Chaos.DarkAges.Definitions;
using DALib.Networking.Packets.Server;
#endregion

namespace Brigid.Systems;

/// <summary>The connection calls that the NPC replies use (<see cref="NpcDialogueSteps" />). A test records them.</summary>
internal interface INpcConnection
{
    void SendDialogResponse(byte objectType, uint sourceId, ushort pursuitId, ushort dialogId, DialogArgsType argsType, byte? option, List<string>? args);

    void SendMenuResponse(byte objectType, uint sourceId, ushort pursuitId, byte? slot, string[]? args);

    void SendItemMenuResponse(byte objectType, uint sourceId, ushort pursuitId, byte slot);

    void ClickEntity(uint sourceId);

    void SendPublicMessage(string text);
}

/// <summary>The <see cref="INpcConnection" /> of the client: the calls go to the <see cref="ConnectionManager" />.</summary>
internal sealed class NpcConnection(ConnectionManager connection) : INpcConnection
{
    public void SendDialogResponse(byte objectType, uint sourceId, ushort pursuitId, ushort dialogId, DialogArgsType argsType, byte? option, List<string>? args)
        => connection.SendDialogResponse(objectType, sourceId, pursuitId, dialogId, argsType, option, args);

    public void SendMenuResponse(byte objectType, uint sourceId, ushort pursuitId, byte? slot, string[]? args)
        => connection.SendMenuResponse(objectType, sourceId, pursuitId, slot, args);

    public void SendItemMenuResponse(byte objectType, uint sourceId, ushort pursuitId, byte slot)
        => connection.SendItemMenuResponse(objectType, sourceId, pursuitId, slot);

    public void ClickEntity(uint sourceId) => connection.ClickEntity(sourceId);

    public void SendPublicMessage(string text) => connection.SendPublicMessage(text);
}

/// <summary>
///     The steps of the player in an NPC dialogue (BRIG-201), for the classic session and the Dialogue window: each step
///     takes its replies from the <see cref="NpcDialogue" /> and sends them on the <see cref="INpcConnection" />. A step
///     goes only when no reply waits (<see cref="NpcDialogue.TryBeginReply" />); a close goes at once, or with the answer
///     to the reply that waits (<see cref="CloseByPlayer" />, <see cref="CloseAnswer" />). The world screen keeps the
///     windows and the menu state of the NPC.
/// </summary>
internal sealed class NpcDialogueSteps(NpcDialogue dialogue, INpcConnection connection)
{
    /// <summary>Sends <paramref name="reply" /> when no reply waits, and then waits for its answer.</summary>
    public void SendOnce(NpcReply? reply)
    {
        if ((reply is not null) && dialogue.TryBeginReply())
            Send(reply);
    }

    /// <summary>
    ///     Picks the option <paramref name="index" />, from 0, and returns its text, or null when nothing went. A pick of a
    ///     bank's withdraw option marks its wait (<see cref="NpcDialogue.WaitIsWithdraw" />): a retail bank answers a
    ///     withdraw from an empty bank with nothing.
    /// </summary>
    public string? PickOption(int index)
    {
        if (dialogue.PickOption(index) is not { } reply)
            return null;

        var text = dialogue.Choices[index].Text;

        if (!dialogue.TryBeginReply(withdraw: MerchantFlow.OptionKindOfText(text) == MerchantOption.Withdraw))
            return null;

        Send(reply);

        return text;
    }

    /// <summary>Sends the text of the prompt; a Speak dialogue says it in public first.</summary>
    public void SubmitText(string text)
    {
        var replies = dialogue.SubmitText(text);

        if ((replies.Count == 0) || !dialogue.TryBeginReply())
            return;

        foreach (var reply in replies)
            Send(reply);
    }

    /// <summary>The player closes the dialogue (<see cref="NpcDialogue.CloseByPlayer" />).</summary>
    public void CloseByPlayer() => Send(dialogue.CloseByPlayer());

    /// <summary>
    ///     Closes the answer to a reply that waited when the player closed the dialogue
    ///     (<see cref="NpcDialogue.AnswersPlayerClose(uint)" />): it does not show, and a dialogue closes with the echo of its
    ///     own step (<see cref="NpcDialogue.CloseAnswer" />), now or from <see cref="Tick" />. A menu (null) and a Close
    ///     dialogue close with no packet. The dialogue that is open does not change: it can be the dialogue of another NPC.
    /// </summary>
    public void CloseAnswer(NpcDialogPacket? dialog) => Send(dialogue.CloseAnswer(dialog));

    /// <summary>
    ///     Counts the wait of the dialogue (<see cref="NpcDialogue.Tick" />) and sends a close that is due
    ///     (<see cref="NpcDialogue.TakeDueClose" />). Returns true when the timeout ended the wait of a reply.
    /// </summary>
    public bool Tick(double elapsedMs)
    {
        var timedOut = dialogue.Tick(elapsedMs);
        Send(dialogue.TakeDueClose());

        return timedOut;
    }

    //sends one reply of the dialogue; nothing for null
    private void Send(NpcReply? reply)
    {
        switch (reply)
        {
            case DialogReply dialog:
                connection.SendDialogResponse(
                    dialog.ObjectType,
                    dialog.SourceId,
                    dialog.PursuitId,
                    dialog.DialogId,
                    dialog.ArgsType,
                    dialog.Option,
                    dialog.Args?.ToList());

                dialogue.DialogReplySent();

                return;
            case MenuReply menu:
                connection.SendMenuResponse(menu.ObjectType, menu.SourceId, menu.PursuitId, null, menu.Args?.ToArray());

                return;
            case MenuSlotReply slot:
                connection.SendMenuResponse(slot.ObjectType, slot.SourceId, slot.PursuitId, slot.Slot, null);

                return;
            case ItemSlotReply item:
                connection.SendItemMenuResponse(item.ObjectType, item.SourceId, item.PursuitId, item.Slot);

                return;
            case ClickReply click:
                connection.ClickEntity(click.SourceId);

                return;
            case SayReply say:
                connection.SendPublicMessage(say.Text);

                return;
        }
    }
}
