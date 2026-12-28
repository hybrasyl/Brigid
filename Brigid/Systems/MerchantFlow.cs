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
    //the pick that waits for its list; the time since a main-menu option went (null while none waits) and the time limit
    //of that wait; and the time since a pick went (PickWaits)
    private MerchantRequest? Pending;
    private long? WaitSince;
    private long WaitLimit = WAIT_MS;
    private long? PickSince;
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
    ///     True while a main-menu option that went waits for its answer, up to the time limit of its request
    ///     (<see cref="WAIT_MS" />, unless the request gives another). One option goes
    ///     at a time: on a retail server the option's text names the answer, so a second option before the answer would
    ///     name the first answer wrongly.
    /// </summary>
    public bool IsWaiting
    {
        get
        {
            if (WaitSince is { } since && (Clock() - since >= WaitLimit))
                EndWait();

            return WaitSince is not null;
        }
    }

    /// <summary>
    ///     True while a pick outside the Vault waits for its answer, for <see cref="WAIT_MS" /> at most: no other pick goes. A
    ///     merchant keeps one item that waits for its amount, and the prompt does not name the item, so a second pick would
    ///     take the amount of the first one. The Vault sends one pick at a time itself.
    /// </summary>
    public bool PickWaits
    {
        get
        {
            if (PickSince is { } since && Expired(since))
                PickSince = null;

            return PickSince is not null;
        }
    }

    /// <summary>
    ///     A menu (0x2F) from the NPC <paramref name="source" />. Keeps a merchant main menu and the kind of a list, and returns
    ///     the pick of a request that waited for this list, or null. A menu that a waiting request did not expect ends the
    ///     request, and a menu from another NPC forgets the last one. A list of the player's items gives the item in each
    ///     slot that it names when it came (<paramref name="items" />): the only picks that it takes, as on retail, where the
    ///     list shows only them. A move of the inventory makes it stale (<see cref="ListIsStale" />).
    /// </summary>
    public MerchantStep? OnMenu(
        uint source,
        MenuType type,
        ushort pursuit,
        IReadOnlyList<MerchantMenuOption> options,
        string? args = null,
        IReadOnlyDictionary<byte, string>? items = null)
    {
        if (Source != source)
        {
            Reset();
            Source = source;
        }

        var pending = IsWaiting ? Pending : null;
        EndWaits();
        var openedBy = LastOptionText;
        LastOptionText = null;
        Shown = null;
        GoldEntryShown = null;
        LastWasMainMenu = false;

        switch (type)
        {
            case MenuType.Menu or MenuType.MenuWithArgs:
                var byPursuit = IsByPursuit(options.Select(option => option.Pursuit));
                var kinds = new Dictionary<MerchantOption, MerchantMenuOption>();

                foreach (var option in options)
                    if (OptionKindOf(option, byPursuit) is { } kind)
                        kinds.TryAdd(kind, option);

                if ((kinds.Count > 0) && !IsGoBack(options, kinds))
                {
                    MainOptions.Clear();

                    foreach ((var kind, var option) in kinds)
                        MainOptions[kind] = option;

                    MainMenuArgs = type == MenuType.MenuWithArgs ? args : null;
                    IsHybrasyl = byPursuit;
                    LastWasMainMenu = true;
                }

                return null;

            case var list when IsList(list):
                var shown = new ShownList(
                    KindOfList(type, pursuit, openedBy),
                    type,
                    pursuit,
                    type == MenuType.ShowPlayerItems ? items : null);
                Shown = shown;
                IsHybrasyl |= pursuit >= HYBRASYL_FIRST;

                return pending is { } request && (request.Kind == shown.Kind) ? StartPick(request) : null;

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
        EndWaits();
        LastOptionText = null;
        Shown = null;
        GoldEntryShown = null;
        LastWasMainMenu = false;
    }

    /// <summary>
    ///     A list that answers an earlier request of <paramref name="kind" />, after a later request went: it shows, and the
    ///     request that waits and the option text stay, because the list is not their answer. False, with nothing changed,
    ///     when the menu is no list of <paramref name="kind" /> or the request that waits is for that list.
    /// </summary>
    public bool OnLateList(MenuType type, ushort pursuit, MerchantListKind kind)
    {
        if ((IsWaiting && (Pending?.Kind == kind)) || (ListKindOf(type, pursuit, OptionFor(kind)?.Text) != kind))
            return false;

        Shown = new ShownList(kind, type, pursuit, null);
        LastWasMainMenu = false;

        return true;
    }

    /// <summary>
    ///     The player picked an option of a menu in the dialogue: its text names the next list on a retail server, and it
    ///     waits for its answer, as an option of a window does.
    /// </summary>
    public void OnOptionPicked(string text)
    {
        LastOptionText = text;
        WaitSince = Clock();
        WaitLimit = WAIT_MS;
    }

    /// <summary>The sender dropped a pick before it went (its slot no longer holds the item): the next pick can go.</summary>
    public void OnPickDropped() => PickSince = null;

    /// <summary>The window closed the list on the client, as retail closes a merchant list with no packet: no list shows.</summary>
    public void OnListClosed() => Shown = null;

    /// <summary>The dialogue with the NPC ended: nothing is kept.</summary>
    public void Reset()
    {
        MainOptions.Clear();
        KnownLists.Clear();
        MainMenuArgs = null;
        LastOptionText = null;
        EndWaits();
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
    ///     True when the list of the player's items that shows takes <paramref name="item" /> in <paramref name="slot" />: the
    ///     list names the slot, and the slot held that item when the list came; or the list names no slots. False while no
    ///     such list shows, and for no item.
    /// </summary>
    public bool ListTakes(byte slot, string? item)
        => Shown is { Type: MenuType.ShowPlayerItems, Items: var items }
           && ((items is null) || ((item is not null) && items.TryGetValue(slot, out var listed) && (listed == item)));

    /// <summary>
    ///     True when the list of the player's items that shows is stale: a slot that it names holds another item now
    ///     (<paramref name="itemIn" />), after a swap, a compact or a use. A pick on it asks for the list again.
    /// </summary>
    public bool ListIsStale(Func<byte, string?> itemIn)
    {
        if (Shown is not { Type: MenuType.ShowPlayerItems, Items: { } items })
            return false;

        foreach ((var slot, var item) in items)
            if (itemIn(slot) != item)
                return true;

        return false;
    }

    /// <summary>True when the main menu has an option that opens the list of <paramref name="kind" />, so a request can ask for it again.</summary>
    public bool CanReopen(MerchantListKind kind) => OptionFor(kind) is not null;

    /// <summary>True when the main menu has the option <paramref name="option" />. Internal for the tests.</summary>
    internal bool HasOption(MerchantOption option) => MainOptions.ContainsKey(option);

    /// <summary>True when <see cref="RequestOption" /> can send <paramref name="option" /> now: no request waits, and the main menu has it.</summary>
    public bool CanRequestOption(MerchantOption option) => !IsWaiting && HasOption(option);

    /// <summary>
    ///     A window asks for its list (a tab), or for a pick on it (a drop or a double click). The answer is the step to send
    ///     now: the pick when the list shows, else the main-menu option that opens the list, and the pick then waits for it.
    ///     Null when nothing can go: a request waits already, a pick waits for its answer (<see cref="PickWaits" />), the NPC
    ///     has no option for that list, or the pick does not fit the list (a name for a list of slots, or a slot for a list
    ///     of names). <paramref name="waitMs" /> is the time limit of the wait for the answer to an option that goes.
    /// </summary>
    public MerchantStep? Request(MerchantRequest request, long waitMs = WAIT_MS)
    {
        if (IsWaiting || (request.IsPick && PickWaits))
            return null;

        if (ListShown == request.Kind)
        {
            if (request.IsPick)
                return StartPick(request);

            //a tab of a list of the player's items asks for the list again, because the items can have changed since it came
            if ((Shown?.Type == MenuType.ShowPlayerItems) && (OptionFor(request.Kind) is { } again))
                return Select(again, waitMs);

            return null;
        }

        if (OptionFor(request.Kind) is not { } option)
            return null;

        if (request.IsPick)
            Pending = request;

        return Select(option, waitMs);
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

    //a main-menu option goes: its text names the list that comes, on a retail server, and it waits for its answer, for
    //waitMs at most
    private MerchantStep Select(MerchantMenuOption option, long waitMs = WAIT_MS)
    {
        LastOptionText = option.Text;
        WaitSince = Clock();
        WaitLimit = waitMs;

        return MerchantStep.Option(option.Pursuit, MainMenuArgs);
    }

    private void EndWait()
    {
        Pending = null;
        WaitSince = null;
    }

    //an answer, or the end of the session: no option and no pick waits
    private void EndWaits()
    {
        EndWait();
        PickSince = null;
    }

    private bool Expired(long since) => Clock() - since >= WAIT_MS;

    //a pick that goes: outside the Vault, no other pick goes until its answer (PickWaits)
    private MerchantStep? StartPick(MerchantRequest request)
    {
        var pick = PickOf(request);

        if ((pick is not null) && request.Kind is not (MerchantListKind.Withdraw or MerchantListKind.Deposit))
            PickSince = Clock();

        return pick;
    }

    //the form of a pick is the form that the client sends for that list type today: a catalog by name, the player's
    //items by inventory slot, the player's book by slot. A pick that does not carry what the list needs sends nothing,
    //and a pick of an item that the list does not take sends nothing: the server may not check it again. A pick by slot
    //carries the item or the ability that the player picked, which the sender checks in the slot when it sends
    private MerchantStep? PickOf(MerchantRequest request)
        => Shown?.Type switch
        {
            MenuType.ShowItems or MenuType.ShowSkills or MenuType.ShowSpells when request.Name is { } name
                => MerchantStep.Name(ListShownPursuit, name),
            MenuType.ShowPlayerItems when (request.Name is null) && ListTakes(request.Slot, request.Item)
                => MerchantStep.ItemSlot(ListShownPursuit, request.Slot, request.Item),
            MenuType.ShowPlayerSkills when request.Name is null
                => MerchantStep.Slot(ListShownPursuit, PanelType.SkillBook, request.Slot, request.Item),
            MenuType.ShowPlayerSpells when request.Name is null
                => MerchantStep.Slot(ListShownPursuit, PanelType.SpellBook, request.Slot, request.Item),
            _ => null
        };

    //the server's answer to a refused gold amount (Hybrasyl ShowMerchantGoBack): one option, "Go back", with the pursuit of
    //the gold option, so it reads as a menu with a gold option. It is not the main menu, and keeps the main menu's options
    private static bool IsGoBack(IReadOnlyList<MerchantMenuOption> options, Dictionary<MerchantOption, MerchantMenuOption> kinds)
        => (options.Count == 1) && kinds.Keys.All(kind => kind is MerchantOption.DepositGold or MerchantOption.WithdrawGold);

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
    //and the item in each slot that a list of the player's items names, when it came (null for none named)
    private readonly record struct ShownList(MerchantListKind Kind, MenuType Type, ushort Pursuit, IReadOnlyDictionary<byte, string>? Items);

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

    //the other words of an NPC's own bank or buy option: what it moves, and an article
    private static readonly HashSet<string> OwnOptionWords = [..GoldWords, "item", "items", "a", "an", "the", "my", "some"];

    //the pursuit of the Hybrasyl gold text entries (server Objects/Merchant.cs, MerchantMenuItem)
    private static readonly Dictionary<ushort, MerchantOption> HybrasylGoldEntries = new()
    {
        [0xFF24] = MerchantOption.WithdrawGold,
        [0xFF25] = MerchantOption.DepositGold
    };

    /// <summary>True for a menu with a Hybrasyl pursuit, whose options <see cref="OptionKindOf" /> reads by pursuit.</summary>
    public static bool IsByPursuit(IEnumerable<ushort> pursuits) => pursuits.Any(pursuit => pursuit >= HYBRASYL_FIRST);

    /// <summary>
    ///     What a main-menu option opens. In a menu with Hybrasyl pursuits (<paramref name="byPursuit" />) only the pursuit
    ///     decides, so a quest option such as "Buy me a drink" is not a merchant option; in another menu the text decides.
    ///     Null for any other option.
    /// </summary>
    public static MerchantOption? OptionKindOf(MerchantMenuOption option, bool byPursuit)
        => byPursuit
            ? HybrasylOptions.TryGetValue(option.Pursuit, out var kind) ? kind : null
            : OptionKindOfText(option.Text);

    /// <summary>True for a menu type that shows a list (items, skills or spells), not a menu or a prompt.</summary>
    public static bool IsList(MenuType type)
        => type is MenuType.ShowItems or MenuType.ShowPlayerItems or MenuType.ShowSkills or MenuType.ShowSpells
            or MenuType.ShowPlayerSkills or MenuType.ShowPlayerSpells;

    /// <summary>
    ///     What an option opens by the words of its text, for a server whose pursuits are not known; null when it names no
    ///     merchant list. A withdraw or a deposit is a bank's own option only: the verb and what it moves, such as "Withdraw
    ///     Item" or "Deposit Gold", so a script's option such as "Ask about the gold deposit" opens no bank list or gold entry.
    ///     An option that moves all ("Withdraw all gold") asks for no amount, so it is a script's option too.
    /// </summary>
    public static MerchantOption? OptionKindOfText(string text)
    {
        var words = WordsOf(text);
        bool Has(params string[] any) => any.Any(words.Contains);
        var gold = Has(GoldWords);

        if (Has("withdraw") && IsOwnOption(words, "withdraw"))
            return gold ? MerchantOption.WithdrawGold : MerchantOption.Withdraw;

        if (Has("deposit") && IsOwnOption(words, "deposit"))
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
    ///     True when each word of <paramref name="text" /> is of a vendor's own buy option, such as "Buy" or "Buy Item". A
    ///     script's option ("Buy me a drink") has other words.
    /// </summary>
    public static bool IsVendorsBuyOption(string text)
        => IsOwnOption(WordsOf(text), "buy", "purchase", "good", "goods");

    private static HashSet<string> WordsOf(string text) => [..Regex.Split(text.ToLowerInvariant(), "[^a-z]+").Where(word => word.Length > 0)];

    //a script's option has words that an NPC's own option does not have
    private static bool IsOwnOption(HashSet<string> words, params string[] own) => words.All(word => own.Contains(word) || OwnOptionWords.Contains(word));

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
///     or by slot (a sell, a deposit, a repair, a forget), with the item or the ability in that slot. Make one with
///     <see cref="Show" />, <see cref="PickName" /> or <see cref="PickSlot" />.
/// </summary>
internal readonly record struct MerchantRequest
{
    private MerchantRequest(MerchantListKind kind, string? name, byte slot, bool isPick, string? item = null)
    {
        Kind = kind;
        Name = name;
        Slot = slot;
        IsPick = isPick;
        Item = item;
    }

    public MerchantListKind Kind { get; }

    /// <summary>The name of a pick by name, or null for a pick by slot or a tab.</summary>
    public string? Name { get; }

    /// <summary>The slot of a pick by slot.</summary>
    public byte Slot { get; }

    /// <summary>The name of the item or the ability in the slot of a pick by slot, when the player picked it; else null.</summary>
    public string? Item { get; }

    public bool IsPick { get; }

    public static MerchantRequest Show(MerchantListKind kind) => new(kind, null, 0, false);

    public static MerchantRequest PickName(MerchantListKind kind, string name) => new(kind, name, 0, true);

    public static MerchantRequest PickSlot(MerchantListKind kind, byte slot, string? item = null) => new(kind, null, slot, true, item);
}

/// <summary>The kind of a step that <see cref="MerchantFlow" /> answers.</summary>
public enum MerchantStepKind
{
    /// <summary>A main-menu option: <c>SendMenuResponse(pursuit)</c>, with the menu's argument when it has one.</summary>
    Option,

    /// <summary>A pick by name on a catalog list: <c>SendMenuResponse(pursuit, args: [name])</c>.</summary>
    Name,

    /// <summary>A pick by inventory slot: <c>SendSlotMenuResponse(pursuit, Inventory, slot)</c>; the text is the item that must be in the slot.</summary>
    ItemSlot,

    /// <summary>A pick by skill or spell slot: <c>SendSlotMenuResponse(pursuit, book, slot)</c>; the text is the ability that must be in the slot.</summary>
    Slot
}

/// <summary>
///     A step to send to the NPC; the sender adds the NPC. A pick by slot names its <see cref="Panel" />: the inventory,
///     or the skill or spell book.
/// </summary>
internal readonly record struct MerchantStep(
    MerchantStepKind Kind,
    ushort Pursuit,
    string? Text = null,
    byte SlotNumber = 0,
    PanelType Panel = PanelType.Inventory)
{
    public static MerchantStep Option(ushort pursuit, string? args) => new(MerchantStepKind.Option, pursuit, args);

    public static MerchantStep Name(ushort pursuit, string name) => new(MerchantStepKind.Name, pursuit, name);

    public static MerchantStep ItemSlot(ushort pursuit, byte slot, string? item = null) => new(MerchantStepKind.ItemSlot, pursuit, item, slot);

    public static MerchantStep Slot(ushort pursuit, PanelType book, byte slot, string? ability = null)
        => new(MerchantStepKind.Slot, pursuit, ability, slot, book);
}
