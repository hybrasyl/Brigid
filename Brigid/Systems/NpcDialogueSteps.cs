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

    void SendMenuResponse(byte objectType, uint sourceId, ushort pursuitId, string[]? args);

    void SendSlotMenuResponse(byte objectType, uint sourceId, ushort pursuitId, PanelType panel, byte slot);

    void ClickEntity(uint sourceId);

    void SendPublicMessage(string text);

    /// <summary>True while a move or a reply that waits holds the slot (<see cref="ConnectionManager.HoldsSlot" />).</summary>
    bool HoldsSlot(PanelType panel, byte slot);
}

/// <summary>The <see cref="INpcConnection" /> of the client: the calls go to the <see cref="ConnectionManager" />.</summary>
internal sealed class NpcConnection(ConnectionManager connection) : INpcConnection
{
    public void SendDialogResponse(byte objectType, uint sourceId, ushort pursuitId, ushort dialogId, DialogArgsType argsType, byte? option, List<string>? args)
        => connection.SendDialogResponse(objectType, sourceId, pursuitId, dialogId, argsType, option, args);

    public void SendMenuResponse(byte objectType, uint sourceId, ushort pursuitId, string[]? args)
        => connection.SendMenuResponse(objectType, sourceId, pursuitId, args);

    public void SendSlotMenuResponse(byte objectType, uint sourceId, ushort pursuitId, PanelType panel, byte slot)
        => connection.SendSlotMenuResponse(objectType, sourceId, pursuitId, panel, slot);

    public void ClickEntity(uint sourceId) => connection.ClickEntity(sourceId);

    public void SendPublicMessage(string text) => connection.SendPublicMessage(text);

    public bool HoldsSlot(PanelType panel, byte slot) => connection.HoldsSlot(panel, slot);
}

/// <summary>
///     The steps of the player in an NPC dialogue (BRIG-201), for the retail dialogue and the Dialogue window: each step
///     takes its replies from the <see cref="NpcDialogue" /> and sends them on the <see cref="INpcConnection" />. A step
///     goes only when no reply waits (<see cref="NpcDialogue.TryBeginReply" />); a close goes at once, or with the answer
///     to the reply that waits (<see cref="CloseByPlayer" />, <see cref="CloseAnswer" />). The world screen keeps the
///     windows and the menu state of the NPC; <paramref name="entityClicked" /> tells its NPC windows of each click on an
///     entity.
/// </summary>
internal sealed class NpcDialogueSteps(NpcDialogue dialogue, INpcConnection connection, Action<uint>? entityClicked = null)
{
    /// <summary>Sends <paramref name="reply" /> when no reply waits, and then waits for its answer.</summary>
    public void SendOnce(NpcReply? reply)
    {
        if ((reply is not null) && dialogue.TryBeginReply())
            Send(reply);
    }

    /// <summary>
    ///     Picks the option <paramref name="index" />, from 0, and returns its text, or null when nothing went. The wait
    ///     takes the notice of the option (<see cref="NpcDialogue.NoticeOf" />).
    /// </summary>
    public string? PickOption(int index)
    {
        if (dialogue.PickOption(index) is not { } reply)
            return null;

        var text = dialogue.Choices[index].Text;

        if (!dialogue.TryBeginReply(dialogue.NoticeOf(index)))
            return null;

        Send(reply);

        return text;
    }

    /// <summary>
    ///     Picks an entry of the list that shows: by its name, or by its slot for a list of the player's things. A pick by
    ///     slot goes only while the slot still holds <paramref name="held" />, and nothing goes while a move or a reply holds
    ///     the slot.
    /// </summary>
    /// <param name="held">The name of the item or the ability that the slot held when the list came.</param>
    /// <param name="nameInSlot">The name of what a slot holds now, or null.</param>
    /// <returns>False when the slot holds something else now, so the list must show again.</returns>
    public bool PickListEntry(byte slot, string name, string held, Func<PanelType, byte, string?> nameInSlot)
    {
        if (NpcMenuRoute.SlotPanelOf(dialogue.CurrentMenuType) is { } panel)
        {
            if (connection.HoldsSlot(panel, slot))
                return true;

            if (!NpcMenuRoute.PickStillFits(held, nameInSlot(panel, slot), moveWaits: false))
                return false;
        }

        SendOnce(dialogue.PickListEntry(slot, name));

        return true;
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

    /// <summary>
    ///     A click on an entity (Top of a dialogue too): a new request. Its answer shows, also after the player closed a
    ///     dialogue while a reply waited (<see cref="NpcDialogue.ForgetPlayerClose" />), or a list (the NPC windows, through
    ///     the entityClicked hook).
    /// </summary>
    public void ClickEntity(uint id)
    {
        dialogue.ForgetPlayerClose();
        entityClicked?.Invoke(id);
        connection.ClickEntity(id);
    }

    /// <summary>
    ///     Sends a step of the NPC windows (<paramref name="step" />, from <see cref="MerchantFlow" />) to the NPC of the last
    ///     menu, in the reply form that the step names. A pick by slot holds its slot until it goes. A step of the player is a
    ///     new request, as a click is (<see cref="ClickEntity" />); a step that the close of the dialogue sends
    ///     (<paramref name="newRequest" /> false: the Vault asks for its list again) keeps the close that waits, so the answer
    ///     of the closed dialogue still does not show.
    /// </summary>
    public void SendMenuStep(MerchantStep step, byte objectType, uint sourceId, bool newRequest = true)
    {
        if (newRequest)
            dialogue.ForgetPlayerClose();

        Send(
            step.Kind switch
            {
                MerchantStepKind.Option => new MenuReply(objectType, sourceId, step.Pursuit, step.Text is { } args ? [args] : null),
                MerchantStepKind.Name => new MenuReply(objectType, sourceId, step.Pursuit, [step.Text ?? string.Empty]),
                MerchantStepKind.ItemSlot or MerchantStepKind.Slot => new MenuSlotReply(objectType, sourceId, step.Pursuit, step.Panel, step.SlotNumber),
                _ => null
            });
    }

    /// <summary>The player closes the dialogue (<see cref="NpcDialogue.CloseByPlayer" />).</summary>
    public void CloseByPlayer() => Send(dialogue.CloseByPlayer());

    /// <summary>
    ///     Closes the answer to a reply that waited when the player closed the dialogue
    ///     (<see cref="NpcDialogue.AnswersPlayerClose(uint)" />): it does not show, and a dialogue closes with the echo of its
    ///     own step (<see cref="NpcDialogue.CloseAnswer" />). A menu (null) and a Close dialogue close with no packet. The
    ///     dialogue that is open does not change: it can be the dialogue of another NPC.
    /// </summary>
    public void CloseAnswer(NpcDialogPacket? dialog) => Send(dialogue.CloseAnswer(dialog));

    /// <summary>
    ///     Counts the wait of the dialogue (<see cref="NpcDialogue.Tick" />) and sends a close that is due
    ///     (<see cref="NpcDialogue.TakeDueClose" />). Out of the world (<paramref name="inWorld" /> false: a lost connection
    ///     or a transfer), the closes that wait name a dialogue of the old server, so they do not go. Returns true when the
    ///     timeout ended the wait of a reply.
    /// </summary>
    public bool Tick(double elapsedMs, bool inWorld)
    {
        if (!inWorld)
            dialogue.ForgetPlayerClose();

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
                connection.SendMenuResponse(menu.ObjectType, menu.SourceId, menu.PursuitId, menu.Args?.ToArray());

                return;
            case MenuSlotReply slot:
                connection.SendSlotMenuResponse(slot.ObjectType, slot.SourceId, slot.PursuitId, slot.Panel, slot.Slot);

                return;
            case ClickReply click:
                ClickEntity(click.SourceId);

                return;
            case SayReply say:
                connection.SendPublicMessage(say.Text);

                return;
        }
    }
}
