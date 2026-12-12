#region
using System.Diagnostics;
using System.Text.RegularExpressions;
using Chaos.DarkAges.Definitions;
#endregion

namespace Brigid.Systems;

/// <summary>
///     The menu state of an NPC for the windows of the new HUD (BRIG-198; the cluster A plan, phase 3). The windows act
///     directly (a tab, a drag, a double click); the protocol is a chain of NPC menus (the main menu, then a list, then the
///     server's prompts). <see cref="MerchantFlow" /> joins the two. It knows the options of the NPC's main menu and what the
///     list on the screen is for, and it answers a window's request with the next step to send: the main-menu option that
///     opens the list, or the pick on the list that shows. A pick that needs a list that does not show waits for that list;
///     any other menu, a dialogue or <see cref="WAIT_MS" /> ends the wait. On Hybrasyl the
///     merchant pursuits are fixed (the server's <c>MerchantMenuItem</c>), so a menu with a pursuit in that range is read
///     by its pursuits only; on another server the type of the list and the text of the option that opened it decide, and
///     an unknown list is <see cref="MerchantListKind.Other" />. The state belongs to one NPC: a menu from another NPC starts
///     again. It is pure: it sends nothing and owns no control.
/// </summary>
internal sealed class MerchantFlow
{
    /// <summary>The longest time that a request waits for its list; a server that does not answer does not lock the windows.</summary>
    public const long WAIT_MS = 3000;

    //the first pursuit of the Hybrasyl merchant range (server Objects/Merchant.cs, MerchantMenuItem.MainMenu)
    private const ushort HYBRASYL_FIRST = 0xFF00;

    private readonly Func<long> Clock;

    //the first option of each kind in the merchant main menu, read once when the menu comes: the windows ask for it each frame
    private readonly Dictionary<MerchantOption, MerchantMenuOption> MainOptions = [];
    private string? MainMenuArgs;
    private string? LastOptionText;
    //the pick that waits for its list, and the time since a main-menu option went (null while none waits)
    private MerchantRequest? Pending;
    private long? WaitSince;
    private ShownList? Shown;
    private uint? Source;

    /// <param name="clock">The time in milliseconds; null for a monotonic clock.</param>
    public MerchantFlow(Func<long>? clock = null)
    {
        var watch = Stopwatch.StartNew();
        Clock = clock ?? (() => watch.ElapsedMilliseconds);
    }

    //the kind of each list of the NPC that a kind was found for, by its type and pursuit: on retail the server sends a list
    //again after a pick (a buy, a sale), with no option text that names it (none after a typed count, "Yes" after a
    //confirmation), and it is the same list
    private readonly Dictionary<(MenuType Type, ushort Pursuit), MerchantListKind> KnownLists = [];

    /// <summary>The kind of the list on the screen, or null while no list shows.</summary>
    public MerchantListKind? ListShown => Shown?.Kind;

    /// <summary>
    ///     The gold that the last text entry asks for (<see cref="MerchantOption.DepositGold" /> or
    ///     <see cref="MerchantOption.WithdrawGold" />), or null for another text entry or menu. On Hybrasyl its pursuit names
    ///     it; on another server the text of the option that opened it. The next menu or dialogue ends it.
    /// </summary>
    public MerchantOption? GoldEntryShown { get; private set; }

    /// <summary>The pursuit of the list on the screen, which its pick sends; 0 while no list shows.</summary>
    public ushort ListShownPursuit => Shown?.Pursuit ?? 0;

    /// <summary>True when the NPC's menus carry the Hybrasyl merchant pursuits; false for a retail server, whose text decides.</summary>
    public bool IsHybrasyl { get; private set; }

    /// <summary>
    ///     True when the sell list shows in the Merchant window: on Hybrasyl. A retail sell does not go through the window
    ///     (Sabrael's retail test, 2026-12-06), so there the Sell tab asks for the sell list, which shows in the NPC list
    ///     window, as retail shows it in a list like the learn and forget lists (2026-12-07).
    /// </summary>
    public bool SellsInWindow => IsHybrasyl;

    /// <summary>True when the last menu was a merchant main menu (an options menu with a merchant option).</summary>
    public bool LastWasMainMenu { get; private set; }

    /// <summary>
    ///     True while a main-menu option that went waits for its answer, for <see cref="WAIT_MS" /> at most. One option goes
    ///     at a time: on a retail server the option's text names the answer, so a second option before the answer would
    ///     name the first answer wrongly.
    /// </summary>
    public bool IsWaiting
    {
        get
        {
            if (WaitSince is { } since && (Clock() - since >= WAIT_MS))
                EndWait();

            return WaitSince is not null;
        }
    }

    /// <summary>
    ///     A menu (0x2F) from the NPC <paramref name="source" />. Keeps a merchant main menu and the kind of a list, and returns
    ///     the pick of a request that waited for this list, or null. A menu that a waiting request did not expect ends the
    ///     request, and a menu from another NPC forgets the last one. A list of the player's items gives its
    ///     <paramref name="slots" />: the only slots that a pick on it can name, as on retail, where the list shows only them.
    /// </summary>
    public MerchantStep? OnMenu(
        uint source,
        MenuType type,
        ushort pursuit,
        IReadOnlyList<MerchantMenuOption> options,
        string? args = null,
        IEnumerable<byte>? slots = null)
    {
        if (Source != source)
        {
            Reset();
            Source = source;
        }

        var pending = IsWaiting ? Pending : null;
        EndWait();
        var openedBy = LastOptionText;
        LastOptionText = null;
        Shown = null;
        GoldEntryShown = null;
        LastWasMainMenu = false;

        switch (type)
        {
            case MenuType.Menu or MenuType.MenuWithArgs:
                var byPursuit = options.Any(option => option.Pursuit >= HYBRASYL_FIRST);
                var kinds = new Dictionary<MerchantOption, MerchantMenuOption>();

                foreach (var option in options)
                    if (OptionKindOf(option, byPursuit) is { } kind)
                        kinds.TryAdd(kind, option);

                if (kinds.Count > 0)
                {
                    MainOptions.Clear();

                    foreach ((var kind, var option) in kinds)
                        MainOptions[kind] = option;

                    MainMenuArgs = type == MenuType.MenuWithArgs ? args : null;
                    IsHybrasyl = byPursuit;
                    LastWasMainMenu = true;
                }

                return null;

            case MenuType.ShowItems or MenuType.ShowPlayerItems or MenuType.ShowSkills or MenuType.ShowSpells
                or MenuType.ShowPlayerSkills or MenuType.ShowPlayerSpells:
                var shown = new ShownList(
                    KindOfList(type, pursuit, openedBy),
                    type,
                    pursuit,
                    (type == MenuType.ShowPlayerItems) && slots is not null ? [..slots] : null);
                Shown = shown;
                IsHybrasyl |= pursuit >= HYBRASYL_FIRST;

                return pending is { } request && (request.Kind == shown.Kind) ? PickOf(request) : null;

            case MenuType.TextEntry or MenuType.TextEntryWithArgs:
                GoldEntryShown = GoldEntryOf(pursuit, openedBy, IsHybrasyl);

                return null;

            default:
                return null;
        }
    }

    /// <summary>A dialogue from the NPC (0x30), such as a prompt or a refusal: no list shows, and a waiting request ends.</summary>
    public void OnDialog()
    {
        EndWait();
        LastOptionText = null;
        Shown = null;
        GoldEntryShown = null;
        LastWasMainMenu = false;
    }

    /// <summary>
    ///     The player picked an option of a menu in the dialogue: its text names the next list on a retail server, and it
    ///     waits for its answer, as an option of a window does.
    /// </summary>
    public void OnOptionPicked(string text)
    {
        LastOptionText = text;
        WaitSince = Clock();
    }

    /// <summary>The window closed the list on the client, as retail closes a merchant list with no packet: no list shows.</summary>
    public void OnListClosed() => Shown = null;


    /// <summary>The NPC session ended: nothing is kept.</summary>
    public void Reset()
    {
        MainOptions.Clear();
        KnownLists.Clear();
        MainMenuArgs = null;
        LastOptionText = null;
        EndWait();
        Shown = null;
        GoldEntryShown = null;
        Source = null;
        IsHybrasyl = false;
        LastWasMainMenu = false;
    }

    /// <summary>
    ///     True when a request for <paramref name="kind" /> can go now: no request waits, and its list shows or the main menu
    ///     has its option. A window greys out a tab for which this is false.
    /// </summary>
    public bool CanShow(MerchantListKind kind)
        => !IsWaiting && ((ListShown == kind) || (OptionFor(kind) is not null));

    /// <summary>
    ///     True when the list of the player's items that shows names <paramref name="slot" />, or when that list names no
    ///     slots; false while no such list shows.
    /// </summary>
    public bool ListNamesSlot(byte slot) => Shown is { Type: MenuType.ShowPlayerItems, Slots: var slots } && ((slots is null) || slots.Contains(slot));

    /// <summary>True when the main menu has the option <paramref name="option" />. Internal for the tests.</summary>
    internal bool HasOption(MerchantOption option) => MainOptions.ContainsKey(option);

    /// <summary>True when <see cref="RequestOption" /> can send <paramref name="option" /> now: no request waits, and the main menu has it.</summary>
    public bool CanRequestOption(MerchantOption option) => !IsWaiting && HasOption(option);

    /// <summary>
    ///     A window asks for its list (a tab), or for a pick on it (a drop or a double click). The answer is the step to send
    ///     now: the pick when the list shows, else the main-menu option that opens the list, and the pick then waits for it.
    ///     Null when nothing can go: a request waits already, the NPC has no option for that list, or the pick does not fit
    ///     the list (a name for a list of slots, or a slot for a list of names).
    /// </summary>
    public MerchantStep? Request(MerchantRequest request)
    {
        if (IsWaiting)
            return null;

        if (ListShown == request.Kind)
            return request.IsPick ? PickOf(request) : null;

        if (OptionFor(request.Kind) is not { } option)
            return null;

        if (request.IsPick)
            Pending = request;

        return Select(option);
    }

    /// <summary>
    ///     A main-menu option that opens no list of the window, such as the vault's gold deposit or withdraw, after which the
    ///     server asks the amount. Null when a request waits or the NPC has no such option.
    /// </summary>
    public MerchantStep? RequestOption(MerchantOption kind)
    {
        if (IsWaiting || (FindOption(kind) is not { } option))
            return null;

        return Select(option);
    }

    //a main-menu option goes: its text names the list that comes, on a retail server, and it waits for its answer
    private MerchantStep Select(MerchantMenuOption option)
    {
        LastOptionText = option.Text;
        WaitSince = Clock();

        return MerchantStep.Option(option.Pursuit, MainMenuArgs);
    }

    private void EndWait()
    {
        Pending = null;
        WaitSince = null;
    }

    //the form of a pick is the form that the client sends for that list type today: a catalog by name, the player's
    //items by inventory slot, the player's book by slot. A pick that does not carry what the list needs sends nothing,
    //and a pick of an inventory slot that the list does not name sends nothing: the server may not check it again
    private MerchantStep? PickOf(MerchantRequest request)
        => Shown?.Type switch
        {
            MenuType.ShowItems or MenuType.ShowSkills or MenuType.ShowSpells when request.Name is { } name
                => MerchantStep.Name(ListShownPursuit, name),
            MenuType.ShowPlayerItems when (request.Name is null) && ListNamesSlot(request.Slot)
                => MerchantStep.ItemSlot(ListShownPursuit, request.Slot),
            MenuType.ShowPlayerSkills or MenuType.ShowPlayerSpells when request.Name is null => MerchantStep.Slot(ListShownPursuit, request.Slot),
            _ => null
        };

    private MerchantMenuOption? OptionFor(MerchantListKind kind)
        => kind switch
        {
            MerchantListKind.Buy => FindOption(MerchantOption.Buy),
            MerchantListKind.Sell => FindOption(MerchantOption.Sell),
            MerchantListKind.Withdraw => FindOption(MerchantOption.Withdraw),
            MerchantListKind.Deposit => FindOption(MerchantOption.Deposit),
            MerchantListKind.Repair => FindOption(MerchantOption.Repair),
            MerchantListKind.LearnSkill => FindOption(MerchantOption.LearnSkill),
            MerchantListKind.LearnSpell => FindOption(MerchantOption.LearnSpell),
            MerchantListKind.ForgetSkill => FindOption(MerchantOption.ForgetSkill),
            MerchantListKind.ForgetSpell => FindOption(MerchantOption.ForgetSpell),
            _ => null
        };

    private MerchantMenuOption? FindOption(MerchantOption kind) => MainOptions.TryGetValue(kind, out var option) ? option : null;

    //the list on the screen: its kind, its menu type (which decides the form of its pick), the pursuit that its pick sends,
    //and the inventory slots that a list of the player's items names (null for none named)
    private readonly record struct ShownList(MerchantListKind Kind, MenuType Type, ushort Pursuit, HashSet<byte>? Slots);

    //the Hybrasyl main-menu options (server Objects/Merchant.cs, MerchantMenuItem; offered in Interfaces/IPursuitable.cs)
    private static readonly Dictionary<ushort, MerchantOption> HybrasylOptions = new()
    {
        [0xFF01] = MerchantOption.Buy,
        [0xFF02] = MerchantOption.Sell,
        [0xFF03] = MerchantOption.Withdraw,
        [0xFF04] = MerchantOption.WithdrawGold,
        [0xFF05] = MerchantOption.Deposit,
        [0xFF06] = MerchantOption.DepositGold,
        [0xFF07] = MerchantOption.LearnSkill,
        [0xFF08] = MerchantOption.LearnSpell,
        [0xFF09] = MerchantOption.ForgetSkill,
        [0xFF0A] = MerchantOption.ForgetSpell,
        [0xFF0B] = MerchantOption.Repair
    };

    //the pick pursuit that each Hybrasyl list carries (server Objects/User.cs): ShowBuyMenu BuyItemQuantity, ShowSellMenu
    //SellItemQuantity, ShowWithdrawItemMenu WithdrawItemQuantity, ShowDepositItemMenu DepositItemQuantity, the learn menus
    //LearnSkill and LearnSpell, the forget menus ForgetSkillAccept and ForgetSpellAccept, the repair menu RepairItem
    private static readonly Dictionary<ushort, MerchantListKind> HybrasylLists = new()
    {
        [0xFF11] = MerchantListKind.Buy,
        [0xFF14] = MerchantListKind.Sell,
        [0xFF21] = MerchantListKind.Withdraw,
        [0xFF23] = MerchantListKind.Deposit,
        [0xFF30] = MerchantListKind.LearnSkill,
        [0xFF32] = MerchantListKind.LearnSpell,
        [0xFF35] = MerchantListKind.ForgetSkill,
        [0xFF37] = MerchantListKind.ForgetSpell,
        [0xFF40] = MerchantListKind.Repair
    };

    private static readonly string[] GoldWords = ["gold", "coin", "coins", "money"];

    //the other words of a bank's withdraw or deposit option: what it moves, and an article
    private static readonly HashSet<string> BankOptionWords = [..GoldWords, "item", "items", "a", "an", "the", "my", "some"];

    //the pursuit of the Hybrasyl gold text entries (server Objects/Merchant.cs, MerchantMenuItem)
    private static readonly Dictionary<ushort, MerchantOption> HybrasylGoldEntries = new()
    {
        [0xFF24] = MerchantOption.WithdrawGold,
        [0xFF25] = MerchantOption.DepositGold
    };

    /// <summary>
    ///     What a main-menu option opens. In a menu with Hybrasyl pursuits (<paramref name="byPursuit" />) only the pursuit
    ///     decides, so a quest option such as "Buy me a drink" is not a merchant option; in another menu the text decides.
    ///     Null for any other option.
    /// </summary>
    public static MerchantOption? OptionKindOf(MerchantMenuOption option, bool byPursuit)
        => byPursuit
            ? HybrasylOptions.TryGetValue(option.Pursuit, out var kind) ? kind : null
            : OptionKindOfText(option.Text);

    /// <summary>
    ///     What an option opens by the words of its text, for a server whose pursuits are not known; null when it names no
    ///     merchant list. A withdraw or a deposit is a bank's own option only: the verb and what it moves, such as "Withdraw
    ///     Item" or "Deposit Gold", so a script's option such as "Ask about the gold deposit" opens no bank list or gold entry.
    ///     An option that moves all ("Withdraw all gold") asks for no amount, so it is a script's option too.
    /// </summary>
    public static MerchantOption? OptionKindOfText(string text)
    {
        var words = new HashSet<string>(Regex.Split(text.ToLowerInvariant(), "[^a-z]+").Where(word => word.Length > 0));
        bool Has(params string[] any) => any.Any(words.Contains);
        var gold = Has(GoldWords);

        bool BankOption(string verb) => Has(verb) && words.All(word => (word == verb) || BankOptionWords.Contains(word));

        if (BankOption("withdraw"))
            return gold ? MerchantOption.WithdrawGold : MerchantOption.Withdraw;

        if (BankOption("deposit"))
            return gold ? MerchantOption.DepositGold : MerchantOption.Deposit;

        if (Has("forget"))
            return Has("skill", "skills") ? MerchantOption.ForgetSkill : Has("spell", "spells", "secret", "secrets") ? MerchantOption.ForgetSpell : null;

        if (Has("learn"))
            return Has("skill", "skills") ? MerchantOption.LearnSkill : Has("spell", "spells", "secret", "secrets") ? MerchantOption.LearnSpell : null;

        if (Has("sell"))
            return MerchantOption.Sell;

        if (Has("buy", "purchase"))
            return MerchantOption.Buy;

        //"fix all items" repairs at once and opens no list
        if (Has("repair", "fix") && !Has("all"))
            return MerchantOption.Repair;

        return null;
    }

    /// <summary>
    ///     The gold that a text entry asks for: the Hybrasyl pursuit (<c>WithdrawGoldQuantity</c>,
    ///     <c>DepositGoldQuantity</c>), else the text of the option that opened it. For a Hybrasyl NPC
    ///     (<paramref name="byPursuit" />) only the pursuit decides, so a script's text entry is not a gold entry. Null for
    ///     any other text entry.
    /// </summary>
    public static MerchantOption? GoldEntryOf(ushort pursuit, string? openedBy, bool byPursuit)
    {
        if (byPursuit || (pursuit >= HYBRASYL_FIRST))
            return HybrasylGoldEntries.TryGetValue(pursuit, out var exact) ? exact : null;

        var kind = openedBy is null ? null : OptionKindOfText(openedBy);

        return kind is MerchantOption.DepositGold or MerchantOption.WithdrawGold ? kind : null;
    }

    //the kind of a list: as ListKindOf, else, for a list that no option text names, the kind of the same list before
    private MerchantListKind KindOfList(MenuType type, ushort pursuit, string? openedBy)
    {
        var kind = ListKindOf(type, pursuit, openedBy);

        if ((kind == MerchantListKind.Other) && KnownLists.TryGetValue((type, pursuit), out var known))
            return known;

        if (kind != MerchantListKind.Other)
            KnownLists[(type, pursuit)] = kind;

        return kind;
    }

    /// <summary>
    ///     What a list is for: the Hybrasyl pursuit, else the type of the list with the text of the option that opened it.
    ///     The skill and spell lists decide by their type.
    /// </summary>
    public static MerchantListKind ListKindOf(MenuType type, ushort pursuit, string? openedBy)
    {
        if (HybrasylLists.TryGetValue(pursuit, out var exact) && Fits(exact, type))
            return exact;

        var opened = openedBy is null ? null : OptionKindOfText(openedBy);

        return type switch
        {
            MenuType.ShowSkills => MerchantListKind.LearnSkill,
            MenuType.ShowSpells => MerchantListKind.LearnSpell,
            MenuType.ShowPlayerSkills => MerchantListKind.ForgetSkill,
            MenuType.ShowPlayerSpells => MerchantListKind.ForgetSpell,
            MenuType.ShowItems => opened switch
            {
                MerchantOption.Buy => MerchantListKind.Buy,
                MerchantOption.Withdraw => MerchantListKind.Withdraw,
                _ => MerchantListKind.Other
            },
            MenuType.ShowPlayerItems => opened switch
            {
                MerchantOption.Sell => MerchantListKind.Sell,
                MerchantOption.Deposit => MerchantListKind.Deposit,
                MerchantOption.Repair => MerchantListKind.Repair,
                _ => MerchantListKind.Other
            },
            _ => MerchantListKind.Other
        };
    }

    //a Hybrasyl list pursuit counts only on the list type that carries it
    private static bool Fits(MerchantListKind kind, MenuType type)
        => kind switch
        {
            MerchantListKind.Buy or MerchantListKind.Withdraw => type == MenuType.ShowItems,
            MerchantListKind.Sell or MerchantListKind.Deposit or MerchantListKind.Repair => type == MenuType.ShowPlayerItems,
            MerchantListKind.LearnSkill => type == MenuType.ShowSkills,
            MerchantListKind.LearnSpell => type == MenuType.ShowSpells,
            MerchantListKind.ForgetSkill => type == MenuType.ShowPlayerSkills,
            MerchantListKind.ForgetSpell => type == MenuType.ShowPlayerSpells,
            _ => false
        };
}

//the three enums are public only because the xunit theories take them as parameters, and a public test method cannot
//take an internal type

/// <summary>What a merchant list is for (<see cref="MerchantFlow" />).</summary>
public enum MerchantListKind
{
    Other,
    Buy,
    Sell,
    Withdraw,
    Deposit,
    Repair,
    LearnSkill,
    LearnSpell,
    ForgetSkill,
    ForgetSpell
}

/// <summary>What an option of a merchant's main menu opens (<see cref="MerchantFlow" />).</summary>
public enum MerchantOption
{
    Buy,
    Sell,
    Withdraw,
    Deposit,
    Repair,
    LearnSkill,
    LearnSpell,
    ForgetSkill,
    ForgetSpell,
    WithdrawGold,
    DepositGold
}

/// <summary>An option of an NPC menu: its text and the pursuit that its pick sends.</summary>
internal readonly record struct MerchantMenuOption(string Text, ushort Pursuit);

/// <summary>
///     A window's request: the list of <see cref="Kind" /> (a tab), or a pick on it, by name (a buy, a withdraw, a learn)
///     or by slot (a sell, a deposit, a repair, a forget). Make one with <see cref="Show" />, <see cref="PickName" /> or
///     <see cref="PickSlot" />.
/// </summary>
internal readonly record struct MerchantRequest
{
    private MerchantRequest(MerchantListKind kind, string? name, byte slot, bool isPick)
    {
        Kind = kind;
        Name = name;
        Slot = slot;
        IsPick = isPick;
    }

    public MerchantListKind Kind { get; }

    /// <summary>The name of a pick by name, or null for a pick by slot or a tab.</summary>
    public string? Name { get; }

    /// <summary>The slot of a pick by slot.</summary>
    public byte Slot { get; }

    public bool IsPick { get; }

    public static MerchantRequest Show(MerchantListKind kind) => new(kind, null, 0, false);

    public static MerchantRequest PickName(MerchantListKind kind, string name) => new(kind, name, 0, true);

    public static MerchantRequest PickSlot(MerchantListKind kind, byte slot) => new(kind, null, slot, true);
}

/// <summary>The kind of a step that <see cref="MerchantFlow" /> answers.</summary>
public enum MerchantStepKind
{
    /// <summary>A main-menu option: <c>SendMenuResponse(pursuit)</c>, with the menu's argument when it has one.</summary>
    Option,

    /// <summary>A pick by name on a catalog list: <c>SendMenuResponse(pursuit, args: [name])</c>.</summary>
    Name,

    /// <summary>A pick by inventory slot: <c>SendItemMenuResponse(pursuit, slot)</c>.</summary>
    ItemSlot,

    /// <summary>A pick by skill or spell slot: <c>SendMenuResponse(pursuit, slot)</c>.</summary>
    Slot
}

/// <summary>A step to send to the NPC; the sender adds the NPC.</summary>
internal readonly record struct MerchantStep(MerchantStepKind Kind, ushort Pursuit, string? Text = null, byte SlotNumber = 0)
{
    public static MerchantStep Option(ushort pursuit, string? args) => new(MerchantStepKind.Option, pursuit, args);

    public static MerchantStep Name(ushort pursuit, string name) => new(MerchantStepKind.Name, pursuit, name);

    public static MerchantStep ItemSlot(ushort pursuit, byte slot) => new(MerchantStepKind.ItemSlot, pursuit, SlotNumber: slot);

    public static MerchantStep Slot(ushort pursuit, byte slot) => new(MerchantStepKind.Slot, pursuit, SlotNumber: slot);
}
