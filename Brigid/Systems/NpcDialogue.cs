#region
using Brigid.Definitions;
using Chaos.DarkAges.Definitions;
using DALib.Networking.Packets.Server;
#endregion

namespace Brigid.Systems;

/// <summary>What an NPC dialogue or menu asks of the player (<see cref="NpcDialogue.State" />).</summary>
internal enum NpcDialogueState
{
    /// <summary>No dialogue, or a type that the client does not show.</summary>
    None,

    /// <summary>Text with Previous and Next: a normal dialogue.</summary>
    Text,

    /// <summary>Text and options: an options dialogue or an options menu.</summary>
    Options,

    /// <summary>Text and a text field: a text entry, a Speak dialogue, or a text entry menu.</summary>
    Prompt,

    /// <summary>Text and an ID field and a password field: a Protected dialogue.</summary>
    Protected,

    /// <summary>A list of the player's items, skills or spells, or the NPC's skills or spells.</summary>
    List,

    /// <summary>The NPC's items (a shop or a bank list).</summary>
    Merchant
}

/// <summary>An option of an NPC dialogue or menu: its text, and the pursuit that a menu option sends.</summary>
internal sealed record NpcChoice(string Text, ushort Pursuit);

/// <summary>One packet that a step of the player sends to the NPC. The world screen sends it.</summary>
internal abstract record NpcReply;

/// <summary>A dialogue response (<c>0x3A</c>).</summary>
internal sealed record DialogReply(
    byte ObjectType,
    uint SourceId,
    ushort PursuitId,
    ushort DialogId,
    DialogArgsType ArgsType = DialogArgsType.None,
    byte? Option = null,
    IReadOnlyList<string>? Args = null) : NpcReply;

/// <summary>A menu response (<c>0x39</c>) with text arguments, or with no arguments.</summary>
internal sealed record MenuReply(byte ObjectType, uint SourceId, ushort PursuitId, IReadOnlyList<string>? Args = null) : NpcReply;

/// <summary>
///     A menu response (<c>0x39</c>) with a slot of the player's items, skills or spells (<paramref name="Panel" />); it does
///     not go while a move holds the slot.
/// </summary>
internal sealed record MenuSlotReply(byte ObjectType, uint SourceId, ushort PursuitId, PanelType Panel, byte Slot) : NpcReply;

/// <summary>A click on the NPC (Top: back to its main menu).</summary>
internal sealed record ClickReply(uint SourceId) : NpcReply;

/// <summary>A public say: the text of a Speak dialogue.</summary>
internal sealed record SayReply(string Text) : NpcReply;

/// <summary>
///     The NPC dialogue or menu that shows (BRIG-201): the state of the last <c>0x30</c> or <c>0x2F</c>, and the packets
///     that each step of the player sends. It does not use the network or the controls. The
///     dialogue of the retail layouts and the Dialogue window of New reply through it, and use one wait.
///     <list type="bullet">
///         <item>
///             Close sends the pursuit and the dialog id of a dialogue (<c>0x30</c>) back. A menu (<c>0x2F</c>) closes with
///             no packet, as on retail, which reads a close of a menu as a step.
///         </item>
///         <item>Previous and Next send the dialog id −1 and +1; Top clicks the NPC.</item>
///         <item>
///             An option of a dialogue goes as a menu response with its number from 1; an option of a menu goes as a menu
///             response with its pursuit, and with the argument of the menu when it has one.
///         </item>
///         <item>
///             A text of a dialogue goes as a text response; a Speak dialogue also says the prompt, the text and the epilog
///             in public first. A text of a menu goes with the argument of the menu before it when it has one.
///         </item>
///         <item>The Protected prompt sends the ID and the password as the text response of the dialogue.</item>
///     </list>
///     <para>
///         The retail server drops a connection whose dialog id is more than one step away from its own, so one reply waits
///         at a time (<see cref="TryBeginReply" />): the next dialogue or menu, or 5 s with no answer, ends the wait. A close
///         by the player while a reply waits sends nothing; it waits for the answer, and the answer then closes with no show
///         (<see cref="CloseByPlayer" />, <see cref="AnswersPlayerClose" />), so the two replies do not cross. When no answer
///         comes and Hybrasyl can have dropped the reply, the close goes at the timeout (<see cref="TakeDueClose" />). The
///         connection keeps the gap that Hybrasyl needs between two dialogue replies.
///     </para>
/// </summary>
internal sealed class NpcDialogue
{
    /// <summary>The longest wait for an answer, in ms; then a step can go again.</summary>
    public const double REPLY_TIMEOUT_MS = 5000;

    /// <summary>
    ///     The time after a dialogue reply in which Hybrasyl can drop the next one, in ms: after a reply that comes within
    ///     100 ms of the last one that it took, it drops every dialogue reply until 1 s has passed.
    /// </summary>
    public const double DROP_WINDOW_MS = 1000;

    private double WaitedMs;

    //the time since the last dialogue reply (0x3A) went, up to DROP_WINDOW_MS, and whether the reply that waits went
    //inside the drop window of the one before it, so that Hybrasyl can have dropped it
    private double SinceDialogReplyMs = DROP_WINDOW_MS;
    private bool ReplyCanBeDropped;

    //the NPC whose dialogue the player closed while a reply waited: its answer closes with no show. While it is set,
    //LaterClose holds the close of the player, or nothing when Hybrasyl cannot have dropped the reply
    private uint? ClosedSource;

    //the time since that reply, and the close of the player that goes at the timeout
    private double SinceReplyMs;
    private NpcReply? LaterClose;

    /// <summary>What the dialogue asks of the player.</summary>
    public NpcDialogueState State { get; private set; }

    /// <summary>
    ///     True for an Enter or a Space that answers nothing: Space is the assail key, so a key that was down before the
    ///     dialogue came, or before its options or its list, is not an answer. A held key still turns the pages of a text.
    /// </summary>
    public bool IgnoresHeldKey(KeyDownEvent e)
        => e.IsHeldFromElsewhere
           || (e.IsRepeat && (State is NpcDialogueState.Options or NpcDialogueState.List or NpcDialogueState.Merchant));

    /// <summary>True while a dialogue or menu is open.</summary>
    public bool IsOpen => SourceId is not null;

    /// <summary>The last dialogue, or null when a menu came last.</summary>
    public NpcDialogPacket? Dialog { get; private set; }

    /// <summary>The last menu, or null when a dialogue came last.</summary>
    public NpcMenuPacket? Menu { get; private set; }

    /// <summary>True for a dialogue (<c>0x30</c>), false for a menu (<c>0x2F</c>).</summary>
    public bool IsDialogOpcode => Dialog is not null;

    /// <summary>The type of the dialogue, or null for a menu.</summary>
    public DialogType? CurrentDialogType => Dialog is { } dialog ? (DialogType)(byte)dialog.DialogType : null;

    /// <summary>The type of the menu, or null for a dialogue.</summary>
    public MenuType? CurrentMenuType => Menu is { } menu ? (MenuType)(byte)menu.MenuType : null;

    /// <summary>The wire object type of the source (creature 1, item 2, …), echoed in each reply.</summary>
    public byte ObjectType { get; private set; }

    /// <summary>The id of the NPC, or the item, that talks; null when no dialogue is open.</summary>
    public uint? SourceId { get; private set; }

    /// <summary>The pursuit of a dialogue, or the pursuit that a pick of a menu sends.</summary>
    public ushort PursuitId { get; private set; }

    /// <summary>The step of a dialogue; 0 for a menu.</summary>
    public ushort DialogId { get; private set; }

    /// <summary>The name of the NPC.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>The text of the dialogue or menu.</summary>
    public string Text { get; private set; } = string.Empty;

    /// <summary>True when the dialogue has a page before this one, and after it.</summary>
    public bool HasPrevious { get; private set; }

    public bool HasNext { get; private set; }

    /// <summary>The sprite of the portrait; 0 for no sprite.</summary>
    public ushort Sprite { get; private set; }

    /// <summary>The colour of an item sprite.</summary>
    public byte Color { get; private set; }

    /// <summary>The variant of the NPC's illustration; a dialogue has none, so 0.</summary>
    public byte IllustrationIndex { get; private set; }

    /// <summary>True when the source is an item, so the portrait is an item sprite, not a creature.</summary>
    public bool FromItem => IsOpen && (ObjectType == NpcDialogPacket.ObjectTypeItem);

    /// <summary>The argument of a menu with an argument, or null.</summary>
    public string? MenuArgs { get; private set; }

    /// <summary>The options of an options dialogue or menu.</summary>
    public IReadOnlyList<NpcChoice> Choices { get; private set; } = [];

    /// <summary>The caption above the text field of a dialogue's prompt; empty for a menu's prompt.</summary>
    public string PromptTop { get; private set; } = string.Empty;

    /// <summary>The epilog after the text field of a dialogue's prompt; empty for a menu's prompt.</summary>
    public string PromptBottom { get; private set; } = string.Empty;

    /// <summary>The most characters that the text field of a prompt takes; a packet with 0 gives 255.</summary>
    public int PromptLength { get; private set; } = byte.MaxValue;

    /// <summary>True while a reply waits for its answer.</summary>
    public bool Waiting { get; private set; }

    /// <summary>
    ///     The notice for the timeout of the reply that waits, or that waited last (<see cref="NoticeOf" />); null for none.
    /// </summary>
    public string? TimeoutNotice { get; private set; }

    /// <summary>The notice for a withdraw with no answer.</summary>
    public const string EMPTY_BANK_NOTICE = "If you see this: server lag, or no items in the bank. Try again.";

    /// <summary>The notice for a buy with no answer.</summary>
    public const string NO_STOCK_NOTICE = "No answer. The vendor has no stock, or the server is slow.";

    /// <summary>
    ///     The notice for a pick of the option <paramref name="index" /> that gets no answer. A retail server sends nothing
    ///     for a withdraw from an empty bank and for a buy from a vendor with no stock. Only an option of a menu
    ///     (<c>0x2F</c>) opens a list, so an option of a dialogue has no notice.
    /// </summary>
    public string? NoticeOf(int index)
    {
        if (Menu is null || (index < 0) || (index >= Choices.Count))
            return null;

        var option = new MerchantMenuOption(Choices[index].Text, Choices[index].Pursuit);

        var byPursuit = MerchantFlow.IsByPursuit(Choices.Select(choice => choice.Pursuit));

        return MerchantFlow.OptionKindOf(option, byPursuit) switch
        {
            MerchantOption.Withdraw => EMPTY_BANK_NOTICE,
            MerchantOption.Buy when byPursuit || MerchantFlow.IsVendorsBuyOption(option.Text) => NO_STOCK_NOTICE,
            _ => null
        };
    }

    /// <summary>Takes the state of a dialogue (<c>0x30</c>). A Close dialogue ends the dialogue.</summary>
    public void Show(NpcDialogPacket packet)
    {
        if (packet.DialogType is NpcDialogType.Close)
        {
            End();

            return;
        }

        Clear();
        Dialog = packet;
        ObjectType = packet.ObjectType;
        SourceId = packet.SourceId;
        PursuitId = packet.PursuitId;
        DialogId = packet.DialogId;
        Name = packet.Name;
        Text = packet.Text ?? string.Empty;
        Sprite = packet.Sprite;
        Color = packet.Color;
        HasPrevious = packet.HasPreviousButton;
        HasNext = packet.HasNextButton;

        switch (CurrentDialogType)
        {
            case DialogType.Normal:
                State = NpcDialogueState.Text;

                break;
            case DialogType.DialogMenu or DialogType.CreatureMenu:
                State = NpcDialogueState.Options;
                Choices = packet.Body is OptionsDialog options ? options.Options.Select(text => new NpcChoice(text, 0)).ToList() : [];

                break;
            case DialogType.TextEntry or DialogType.Speak:
                State = NpcDialogueState.Prompt;
                NoPages();

                if (packet.Body is TextInputDialog input)
                {
                    PromptTop = input.TopCaption ?? string.Empty;
                    PromptBottom = input.BottomCaption ?? string.Empty;
                    PromptLength = input.InputLength > 0 ? input.InputLength : byte.MaxValue;
                }

                break;
            case DialogType.Protected:
                State = NpcDialogueState.Protected;
                NoPages();

                break;
        }
    }

    /// <summary>Takes the state of a menu (<c>0x2F</c>).</summary>
    public void Show(NpcMenuPacket packet)
    {
        Clear();
        Menu = packet;
        ObjectType = packet.EntityType;
        SourceId = packet.SourceId;
        PursuitId = packet.Menu is { } body ? PursuitOf(body) : (ushort)0;
        Name = packet.Name;
        Text = packet.Text ?? string.Empty;
        Sprite = packet.Sprite;
        Color = packet.Color;
        IllustrationIndex = packet.IllustrationIndex;

        MenuArgs = packet.Menu switch
        {
            OptionsWithArgumentMenu menu   => menu.Argument,
            TextEntryWithArgumentMenu menu => menu.Argument,
            _                              => null
        };

        switch (CurrentMenuType)
        {
            case MenuType.Menu or MenuType.MenuWithArgs:
                State = NpcDialogueState.Options;
                Choices = OptionsOf(packet.Menu)?.Select(option => new NpcChoice(option.Text, option.Pursuit)).ToList() ?? [];

                break;
            case MenuType.TextEntry or MenuType.TextEntryWithArgs:
                State = NpcDialogueState.Prompt;

                break;
            case MenuType.ShowItems:
                State = NpcDialogueState.Merchant;

                break;
            case MenuType.ShowPlayerItems or MenuType.ShowSkills
                or MenuType.ShowSpells or MenuType.ShowPlayerSkills
                or MenuType.ShowPlayerSpells:
                State = NpcDialogueState.List;

                break;
        }
    }

    /// <summary>Ends the dialogue: nothing shows, and no reply waits.</summary>
    public void End()
    {
        Clear();
        SourceId = null;
    }

    /// <summary>The options of an options menu, or null for any other menu.</summary>
    public static IList<NpcMenuOption>? OptionsOf(NpcMenu? menu)
        => menu switch
        {
            OptionsMenu m             => m.Options,
            OptionsWithArgumentMenu m => m.Options,
            _                         => null
        };

    /// <summary>The pursuit that a pick of a menu sends; an options menu gives a pursuit with each option.</summary>
    public static ushort PursuitOf(NpcMenu menu) => menu switch
    {
        TextEntryMenu m             => m.PursuitId,
        TextEntryWithArgumentMenu m => m.PursuitId,
        ItemListMenu m              => m.PursuitId,
        ServerItemMenu              => ServerItemMenu.ServerItemPursuit,
        PlayerItemListMenu m        => m.PursuitId,
        PlayerItemHandleMenu        => PlayerItemHandleMenu.HandlePursuit,
        SpellListMenu m             => m.PursuitId,
        SkillListMenu m             => m.PursuitId,
        PlayerSpellListMenu m       => m.PursuitId,
        PlayerSkillListMenu m       => m.PursuitId,
        _                           => (ushort)0
    };

    //--- the replies ---

    /// <summary>The reply of a close: the echo of a dialogue, or null for a menu.</summary>
    public NpcReply? Close() => Dialog is { } dialog ? CloseOf(dialog) : null;

    //the echo that closes a dialogue, or null for a Close dialogue
    private static NpcReply? CloseOf(NpcDialogPacket packet)
        => packet.DialogType is NpcDialogType.Close ? null : new DialogReply(packet.ObjectType, packet.SourceId, packet.PursuitId, packet.DialogId);

    /// <summary>
    ///     The player closes the dialogue, and it ends. Returns the close to send now (<see cref="Close" />). While a reply
    ///     of a dialogue (<c>0x30</c>) waits, nothing goes: the answer to that reply is still to come, and a close of the
    ///     page before it would be a second reply. That answer then closes with no show (<see cref="AnswersPlayerClose" />).
    ///     Hybrasyl drops a reply that comes too soon after the one before it, and sends nothing: when the reply went inside
    ///     <see cref="DROP_WINDOW_MS" /> of the one before it and no answer comes in the time of a reply, counted from the
    ///     reply, the close goes then (<see cref="TakeDueClose" />). Another reply that has no answer is lag, and the server
    ///     can be on the next page: a close of this page would then be a Previous, so it does not go. A menu closes with no
    ///     packet, so the answer to a reply of a menu shows.
    /// </summary>
    public NpcReply? CloseByPlayer()
    {
        if (Waiting && IsDialogOpcode)
        {
            ClosedSource = SourceId;
            SinceReplyMs = WaitedMs;
            LaterClose = ReplyCanBeDropped ? Close() : null;
        }

        var reply = Waiting ? null : Close();
        End();

        return reply;
    }

    /// <summary>
    ///     Ends the wait for the answer to a close (<see cref="AnswersPlayerClose" />), and the closes that wait do not go.
    ///     The player sends a new request (a click on an entity, a step of an NPC window): its answer shows, and a close of
    ///     the old dialogue after it could close the new one. A server that did not answer the reply before the close
    ///     cannot hide the answer to the new request. A lost connection or a transfer: the closes name a dialogue of the old
    ///     server.
    /// </summary>
    public void ForgetPlayerClose()
    {
        ClosedSource = null;
        LaterClose = null;
    }

    /// <summary>
    ///     A dialogue reply (<c>0x3A</c>) went: a reply that waits and went inside <see cref="DROP_WINDOW_MS" /> of the reply
    ///     before it can be dropped by Hybrasyl (<see cref="CloseByPlayer" />).
    /// </summary>
    public void DialogReplySent()
    {
        ReplyCanBeDropped = SinceDialogReplyMs < DROP_WINDOW_MS;
        SinceDialogReplyMs = 0;
    }

    /// <summary>
    ///     True when a dialogue or menu from <paramref name="source" /> answers a reply that waited when the player closed
    ///     the dialogue (<see cref="CloseByPlayer" />), in the time of a reply. It does not show: the caller closes it
    ///     (<see cref="CloseAnswer" />). One answer is taken.
    /// </summary>
    public bool AnswersPlayerClose(uint source)
    {
        if (ClosedSource != source)
            return false;

        ForgetPlayerClose();

        return true;
    }

    /// <summary>
    ///     True when <paramref name="dialog" /> answers a reply that waited when the player closed the dialogue
    ///     (<see cref="AnswersPlayerClose(uint)" />). A Close dialogue names no NPC (Hybrasyl sends its type alone): while no
    ///     dialogue shows, it answers the reply of the NPC that the player closed; else it closes the dialogue that shows.
    /// </summary>
    public bool AnswersPlayerClose(NpcDialogPacket dialog)
        => AnswersPlayerClose(dialog.DialogType is NpcDialogType.Close && !IsOpen && ClosedSource is { } closed ? closed : dialog.SourceId);

    /// <summary>
    ///     The echo that closes <paramref name="answer" />, an answer that does not show (<see cref="AnswersPlayerClose" />),
    ///     to send now; null for a menu or a Close dialogue.
    /// </summary>
    public NpcReply? CloseAnswer(NpcDialogPacket? answer) => answer is null ? null : CloseOf(answer);

    /// <summary>
    ///     The close that goes now, once: the close of the player when its reply had no answer in the time of a reply.
    ///     <see cref="Tick" /> counts the time.
    /// </summary>
    public NpcReply? TakeDueClose()
    {
        if (LaterClose is not { } close || (SinceReplyMs < REPLY_TIMEOUT_MS))
            return null;

        ForgetPlayerClose();

        return close;
    }

    /// <summary>The next page: the dialog id + 1.</summary>
    public NpcReply? Next() => Step(1);

    /// <summary>The page before: the dialog id − 1.</summary>
    public NpcReply? Previous() => Step(-1);

    /// <summary>Top: a click on the NPC, which sends its main menu.</summary>
    public NpcReply? Top() => SourceId is { } source ? new ClickReply(source) : null;

    /// <summary>The reply of the option <paramref name="index" /> (from 0), or null for no such option.</summary>
    public NpcReply? PickOption(int index)
    {
        if (SourceId is not { } source || (index < 0) || (index >= Choices.Count))
            return null;

        if (IsDialogOpcode)
            return new DialogReply(ObjectType, source, PursuitId, (ushort)(DialogId + 1), DialogArgsType.MenuResponse, (byte)(index + 1));

        return new MenuReply(ObjectType, source, Choices[index].Pursuit, MenuArgs is { } args ? [args] : null);
    }

    /// <summary>The replies of a text in the prompt: a Speak dialogue says it in public first.</summary>
    public IReadOnlyList<NpcReply> SubmitText(string text)
    {
        if (SourceId is not { } source)
            return [];

        if (!IsDialogOpcode)
        {
            var previous = CurrentMenuType == MenuType.TextEntryWithArgs ? MenuArgs : null;

            return [new MenuReply(ObjectType, source, PursuitId, previous is not null ? [previous, text] : [text])];
        }

        var reply = new DialogReply(ObjectType, source, PursuitId, (ushort)(DialogId + 1), DialogArgsType.TextResponse, Args: [text]);

        if (CurrentDialogType != DialogType.Speak)
            return [reply];

        var say = string.Join(" ", new[] { PromptTop, text, PromptBottom }.Where(part => !string.IsNullOrEmpty(part)));

        return [new SayReply(say), reply];
    }

    /// <summary>The reply of the Protected prompt: the ID and the password as the text response.</summary>
    public NpcReply? SubmitProtected(string id, string password)
        => SourceId is { } source
            ? new DialogReply(ObjectType, source, PursuitId, (ushort)(DialogId + 1), DialogArgsType.TextResponse, Args: [id, password])
            : null;

    /// <summary>
    ///     The reply of an entry of a list: an inventory slot for the player's items, a slot for the player's skills or
    ///     spells, else the name.
    /// </summary>
    public NpcReply? PickListEntry(byte? slot, string? name)
    {
        if (SourceId is not { } source)
            return null;

        if (NpcMenuRoute.SlotPanelOf(CurrentMenuType) is { } panel)
            return slot is { } picked ? new MenuSlotReply(ObjectType, source, PursuitId, panel, picked) : null;

        return name is not null ? new MenuReply(ObjectType, source, PursuitId, [name]) : null;
    }

    /// <summary>The reply of an item of a shop or a bank list: its name.</summary>
    public NpcReply? PickMerchantEntry(string name) => SourceId is { } source ? new MenuReply(ObjectType, source, PursuitId, [name]) : null;

    //--- the wait ---

    /// <summary>
    ///     Starts a reply: true when no reply waits, and then the next reply waits until <see cref="Show(NpcDialogPacket)" />,
    ///     <see cref="Show(NpcMenuPacket)" />, <see cref="End" /> or the timeout. False drops the step.
    ///     <paramref name="timeoutNotice" /> is the notice for the timeout (<see cref="TimeoutNotice" />).
    /// </summary>
    public bool TryBeginReply(string? timeoutNotice = null)
    {
        if (Waiting)
            return false;

        Waiting = true;
        WaitedMs = 0;
        TimeoutNotice = timeoutNotice;

        return true;
    }

    /// <summary>
    ///     Counts the wait; returns true when the timeout ends it, so the step can go again. The wait for the answer to a
    ///     close by the player (<see cref="CloseByPlayer" />) also ends after the timeout, and its close is then due
    ///     (<see cref="TakeDueClose" />).
    /// </summary>
    public bool Tick(double elapsedMs)
    {
        SinceDialogReplyMs = Math.Min(SinceDialogReplyMs + elapsedMs, DROP_WINDOW_MS);

        if (ClosedSource is not null)
        {
            SinceReplyMs += elapsedMs;

            if (SinceReplyMs >= REPLY_TIMEOUT_MS)
                ClosedSource = null;
        }

        if (!Waiting)
            return false;

        WaitedMs += elapsedMs;

        if (WaitedMs < REPLY_TIMEOUT_MS)
            return false;

        Waiting = false;

        return true;
    }

    //a menu has no pages, so only a dialogue steps
    private NpcReply? Step(int step)
        => IsDialogOpcode && SourceId is { } source ? new DialogReply(ObjectType, source, PursuitId, (ushort)(DialogId + step)) : null;

    //a prompt or the Protected prompt has no pages
    private void NoPages()
    {
        HasPrevious = false;
        HasNext = false;
    }

    private void Clear()
    {
        State = NpcDialogueState.None;
        Dialog = null;
        Menu = null;
        DialogId = 0;
        MenuArgs = null;
        Choices = [];
        PromptTop = string.Empty;
        PromptBottom = string.Empty;
        PromptLength = byte.MaxValue;
        HasPrevious = false;
        HasNext = false;
        Sprite = 0;
        Color = 0;
        IllustrationIndex = 0;
        Waiting = false;
        WaitedMs = 0;
        TimeoutNotice = null;
    }
}
