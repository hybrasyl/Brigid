#region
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

/// <summary>A menu response (<c>0x39</c>) with a slot of the player's skills or spells.</summary>
internal sealed record MenuSlotReply(byte ObjectType, uint SourceId, ushort PursuitId, byte Slot) : NpcReply;

/// <summary>A menu response (<c>0x39</c>) with an inventory slot; it does not go while a swap holds the slot.</summary>
internal sealed record ItemSlotReply(byte ObjectType, uint SourceId, ushort PursuitId, byte Slot) : NpcReply;

/// <summary>A click on the NPC (Top: back to its main menu).</summary>
internal sealed record ClickReply(uint SourceId) : NpcReply;

/// <summary>A public say: the text of a Speak dialogue.</summary>
internal sealed record SayReply(string Text) : NpcReply;

/// <summary>
///     The NPC dialogue or menu that shows (BRIG-201): the state of the last <c>0x30</c> or <c>0x2F</c>, and the packets
///     that each step of the player sends. It does not use the network or the controls. The classic
///     <c>NpcSessionControl</c> and the Dialogue window of the new HUD reply through it, and use one wait.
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
///         (<see cref="CloseByPlayer" />, <see cref="AnswersPlayerClose" />), so the two replies do not cross.
///     </para>
/// </summary>
internal sealed class NpcDialogue
{
    /// <summary>The longest wait for an answer, in ms; then a step can go again.</summary>
    public const double REPLY_TIMEOUT_MS = 5000;

    private double WaitedMs;

    //the NPC whose dialogue the player closed while a reply waited, and the time since: its answer closes with no show
    private uint? ClosedSource;
    private double ClosedMs;

    /// <summary>What the dialogue asks of the player.</summary>
    public NpcDialogueState State { get; private set; }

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

    /// <summary>The most characters that the text field of a prompt takes.</summary>
    public int PromptLength { get; private set; } = byte.MaxValue;

    /// <summary>The inventory slots of a list of the player's items.</summary>
    public IReadOnlyList<byte> ItemSlots { get; private set; } = [];

    /// <summary>True while a reply waits for its answer.</summary>
    public bool Waiting { get; private set; }

    /// <summary>
    ///     True when the reply that waits, or that waited last, picked a bank's withdraw option. A retail server answers a
    ///     withdraw from an empty bank with nothing, so the timeout of this wait gets a notice.
    /// </summary>
    public bool WaitIsWithdraw { get; private set; }

    /// <summary>The notice for the timeout of a withdraw (<see cref="WaitIsWithdraw" />).</summary>
    public const string EMPTY_BANK_NOTICE = "If you see this: server lag, or no items in the bank. Try again.";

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
                    PromptLength = input.InputLength;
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
                ItemSlots = packet.Menu is PlayerItemListMenu items ? items.Slots.ToList() : [];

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

    /// <summary>The echo that closes <paramref name="packet" />, or null for a Close dialogue. It does not read the state.</summary>
    public static NpcReply? CloseOf(NpcDialogPacket packet)
        => packet.DialogType is NpcDialogType.Close ? null : new DialogReply(packet.ObjectType, packet.SourceId, packet.PursuitId, packet.DialogId);

    /// <summary>
    ///     The player closes the dialogue, and it ends. Returns the close to send now (<see cref="Close" />). While a reply
    ///     of a dialogue (<c>0x30</c>) waits, nothing goes: the answer to that reply is still to come, and a close of the
    ///     page before it would be a second reply. That answer then closes with no show (<see cref="AnswersPlayerClose" />).
    ///     A menu closes with no packet, so the answer to a reply of a menu shows.
    /// </summary>
    public NpcReply? CloseByPlayer()
    {
        var crosses = Waiting && IsDialogOpcode;
        var reply = Waiting ? null : Close();
        ClosedSource = crosses ? SourceId : null;
        ClosedMs = 0;
        End();

        return reply;
    }

    /// <summary>
    ///     The player sends a new request (a click on an entity, a step of an NPC window): its answer shows, so the wait for
    ///     the answer to a close (<see cref="AnswersPlayerClose" />) ends. A server that did not answer the reply before the
    ///     close cannot hide the answer to the new request.
    /// </summary>
    public void ForgetPlayerClose() => ClosedSource = null;

    /// <summary>
    ///     True when a dialogue or menu from <paramref name="source" /> answers a reply that waited when the player closed
    ///     the dialogue (<see cref="CloseByPlayer" />), in the time of a reply. It does not show: the caller closes it
    ///     (<see cref="CloseOf" />). One answer is taken.
    /// </summary>
    public bool AnswersPlayerClose(uint source)
    {
        if (ClosedSource != source)
            return false;

        ClosedSource = null;

        return true;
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

        return CurrentMenuType switch
        {
            MenuType.ShowPlayerItems => slot is { } item ? new ItemSlotReply(ObjectType, source, PursuitId, item) : null,
            MenuType.ShowPlayerSkills or MenuType.ShowPlayerSpells => slot is { } ability ? new MenuSlotReply(ObjectType, source, PursuitId, ability) : null,
            _ => name is not null ? new MenuReply(ObjectType, source, PursuitId, [name]) : null
        };
    }

    /// <summary>The reply of an item of a shop or a bank list: its name.</summary>
    public NpcReply? PickMerchantEntry(string name) => SourceId is { } source ? new MenuReply(ObjectType, source, PursuitId, [name]) : null;

    //--- the wait ---

    /// <summary>
    ///     Starts a reply: true when no reply waits, and then the next reply waits until <see cref="Show(NpcDialogPacket)" />,
    ///     <see cref="Show(NpcMenuPacket)" />, <see cref="End" /> or the timeout. False drops the step.
    ///     <paramref name="withdraw" /> marks a pick of a bank's withdraw option (<see cref="WaitIsWithdraw" />).
    /// </summary>
    public bool TryBeginReply(bool withdraw = false)
    {
        if (Waiting)
            return false;

        Waiting = true;
        WaitedMs = 0;
        WaitIsWithdraw = withdraw;

        return true;
    }

    /// <summary>
    ///     Counts the wait; returns true when the timeout ends it, so the step can go again. The wait for the answer to a
    ///     close by the player (<see cref="CloseByPlayer" />) also ends after the timeout.
    /// </summary>
    public bool Tick(double elapsedMs)
    {
        if (ClosedSource is not null)
        {
            ClosedMs += elapsedMs;

            if (ClosedMs >= REPLY_TIMEOUT_MS)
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
        ItemSlots = [];
        HasPrevious = false;
        HasNext = false;
        Sprite = 0;
        Color = 0;
        IllustrationIndex = 0;
        Waiting = false;
        WaitedMs = 0;
        WaitIsWithdraw = false;
    }
}
