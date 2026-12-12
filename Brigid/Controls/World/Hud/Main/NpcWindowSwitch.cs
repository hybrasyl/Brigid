#region
using Brigid.Systems;
using Chaos.DarkAges.Definitions;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>
///     The rules of the NPC windows of the new HUD (BRIG-198, <see cref="HudWindows.NpcWindows" />: the Merchant, the
///     Vault and the NPC list window) around the menu state of the NPC (<see cref="MerchantFlow" />). It is pure of the
///     network: each request returns the <see cref="MerchantStep" /> that the owner sends, or null.
///     <list type="bullet">
///         <item>An NPC window opens beside the Inventory panel, or the movable inventory when it shows. The panels that the
///         open closes, another NPC window among them (a shop that is also a bank), end nothing.</item>
///         <item>An NPC window that closes in any other way (its X, a map change, a HUD switch) ends its list; the menu
///         state ends when nothing of the NPC shows, and a list that comes after that does not show until the player picks
///         an option of the NPC again, the NPC sends a menu or a dialogue, or another NPC sends anything.</item>
///         <item>An offer of an inventory slot names the item in it. A list of the player's items takes the item that each
///         slot that it names held when it came; after a swap, a compact or a use changed one of them, a pick asks for the
///         list again and waits for it.</item>
///         <item>A withdraw, a deposit or a gold option that the Vault sent makes the next dialogue close ask for the
///         withdraw list again, because Hybrasyl ends one that went through with a close (<c>SendCloseDialog</c>). A retail
///         server answers it with the NPC's main menu: the Vault keeps that menu (<see cref="NpcMenuWindow.Kept" />, the
///         dialogue does not show) and asks for the withdraw list again. Any other options menu (a refusal) or the close of
///         the session ends the refresh; after the close of the session the sends that wait still go.</item>
///         <item>The Vault sends one withdraw or deposit at a time: one that the player asks for while another waits for
///         its answer and the list after it goes when that list comes, in order. A refusal drops the ones that wait.</item>
///         <item>A click on an NPC is a new request: a list that it brings shows, also after the player closed a list.</item>
///         <item>A retail sell list shows in the dialogue, not in the Merchant window (<see cref="MerchantFlow.SellsInWindow" />).</item>
///         <item>A deposit list that opens the Vault asks for the withdraw list, when no pick waits, so the items show.</item>
///     </list>
/// </summary>
internal sealed class NpcWindowSwitch
{
    /// <summary>
    ///     The longest time that the Vault waits for the first answer to a send. A server can send nothing (Hybrasyl ignores a
    ///     request from out of range), and the Vault does not stay locked. Any answer of the NPC ends the wait, because a
    ///     prompt for the amount can show for longer.
    /// </summary>
    public const long VAULT_WAIT_MS = 5000;

    private readonly Func<long> Clock;
    private readonly HudWindowHost Windows;
    private readonly Func<bool> SessionShows;
    private readonly Func<bool> MovableInventoryShows;
    private readonly Func<byte, string?> ItemInSlot;
    private readonly Func<string, bool> VaultHas;

    //the withdraws and deposits that the player asked for while the Vault waited, in order
    private readonly Queue<MerchantRequest> VaultQueue = new();
    private long? VaultWaitSince;
    private string? Withdrawing;
    private string? Withdrawn;
    private bool Replacing;
    private bool Dismissed;
    private bool Kept;
    private uint? LastSource;

    /// <param name="windows">The windows of the new HUD.</param>
    /// <param name="flow">The menu state of the NPC.</param>
    /// <param name="sessionShows">True while the NPC session (the classic dialogue) shows.</param>
    /// <param name="movableInventoryShows">True while the movable inventory window shows.</param>
    /// <param name="itemInSlot">The name of the item in an inventory slot, or null.</param>
    /// <param name="clock">The time in milliseconds; null for a monotonic clock.</param>
    /// <param name="vaultHas">True when the Vault's withdraw list has an item of the name; null for a list that has all.</param>
    public NpcWindowSwitch(
        HudWindowHost windows,
        MerchantFlow flow,
        Func<bool> sessionShows,
        Func<bool> movableInventoryShows,
        Func<byte, string?> itemInSlot,
        Func<long>? clock = null,
        Func<string, bool>? vaultHas = null)
    {
        Clock = clock ?? (() => Environment.TickCount64);
        VaultHas = vaultHas ?? (_ => true);
        Windows = windows;
        Flow = flow;
        SessionShows = sessionShows;
        MovableInventoryShows = movableInventoryShows;
        ItemInSlot = itemInSlot;
    }

    /// <summary>The menu state of the NPC.</summary>
    public MerchantFlow Flow { get; }

    /// <summary>True when the Vault sent a pick or a gold option that a dialogue close has not ended yet.</summary>
    internal bool VaultItemSent { get; private set; }

    /// <summary>True when the Vault asked for its withdraw list again and the list has not come.</summary>
    internal bool VaultRefreshing { get; private set; }

    /// <summary>
    ///     True while the Vault waits for an answer: a send of it, its list again, or a list that a request waits for. A send
    ///     with no answer for <see cref="VAULT_WAIT_MS" /> ends, with the sends that wait after it.
    /// </summary>
    public bool VaultBusy
    {
        get
        {
            if (VaultWaitSince is { } since && (Clock() - since >= VAULT_WAIT_MS))
                EndVaultSends();

            return VaultItemSent || VaultRefreshing || Flow.IsWaiting;
        }
    }

    /// <summary>The number of withdraws and deposits that wait for the Vault. Internal for the tests.</summary>
    internal int VaultQueued => VaultQueue.Count;

    /// <summary>True when the last menu came from another NPC than the menu before it.</summary>
    public bool SourceChanged { get; private set; }

    /// <summary>True while any NPC window shows.</summary>
    public bool AnyShows => HudWindows.NpcWindows.Any(Shows);

    public bool Shows(HudWindow window) => Windows.PanelFor(window).Visible;

    /// <summary>Closes every NPC window (a map change, a switch to a classic HUD); each close runs its close rules.</summary>
    public void CloseAll()
    {
        foreach (var window in HudWindows.NpcWindows)
            Windows.Close(window);
    }

    /// <summary>A menu (0x2F) from the NPC <paramref name="source" />: returns the pick that waited for this list and can go, or null.</summary>
    public MerchantStep? OnMenu(
        uint source,
        MenuType type,
        ushort pursuit,
        IReadOnlyList<MerchantMenuOption> options,
        string? args = null,
        IEnumerable<byte>? slots = null)
    {
        SourceChanged = LastSource != source;
        LastSource = source;
        VaultRefreshing = false;
        VaultWaitSince = null;

        //a list closed at one NPC says nothing about the next NPC; the windows of the last NPC close, because their lists
        //and picks belong to it and a pick would go to the new NPC. Their close keeps the new NPC's menu state
        if (SourceChanged)
        {
            Dismissed = false;
            CloseQuietly();
            EndVaultSends();
        }

        //a list of the player's items takes the item in each slot that it names, as the slot holds it now
        var waited = Flow.OnMenu(source, type, pursuit, options, args, slots is null ? null : ItemsIn(slots));
        Kept = false;

        //retail answers a withdraw or a deposit of the Vault with the NPC's main menu: the Vault keeps it, and its list
        //comes again with the new counts
        if (Flow.LastWasMainMenu && !SourceChanged && VaultItemSent && Shows(HudWindows.Vault))
        {
            Kept = true;
            Dismissed = false;

            return RefreshVault();
        }

        if (type is MenuType.Menu or MenuType.MenuWithArgs)
        {
            Dismissed = false;
            EndVaultSends();
        }

        return waited;
    }

    /// <summary>The player clicked an entity: a new request, so a list that comes from it shows.</summary>
    public void OnEntityClicked() => Dismissed = false;

    /// <summary>The window that shows the menu that came last; <see cref="NpcMenuWindow.None" /> for a list that the player closed.</summary>
    public NpcMenuWindow WindowFor(bool newHud)
    {
        if (Kept && newHud)
            return NpcMenuWindow.Kept;

        var window = NpcMenuRoute.WindowFor(newHud, Flow.ListShown);

        //a retail sell list shows in the dialogue
        if ((window == NpcMenuWindow.Merchant) && (Flow.ListShown == MerchantListKind.Sell) && !Flow.SellsInWindow)
            window = NpcMenuWindow.Session;

        return Dismissed && (window != NpcMenuWindow.Session) ? NpcMenuWindow.None : window;
    }

    /// <summary>The player picked an option of a menu in the NPC session.</summary>
    public void OnOptionPicked(string? text)
    {
        Dismissed = false;

        if (text is not null)
            Flow.OnOptionPicked(text);
    }

    /// <summary>A dialogue (0x30) from the NPC: returns the request for the withdraw list again, or null.</summary>
    public MerchantStep? OnDialogue(bool closed)
    {
        Flow.OnDialog();
        VaultRefreshing = false;
        VaultWaitSince = null;

        //an NPC that talks again (a dialogue that does not close, such as a question about the amount) can send a list
        //next, which shows; the send of the Vault waits for the close or the menu after it
        if (!closed)
        {
            Dismissed = false;

            return null;
        }

        return VaultItemSent && Shows(HudWindows.Vault) ? RefreshVault() : null;
    }

    //the send of the Vault went through: a withdraw takes its row (TakeWithdrawn), and the Vault asks for its withdraw
    //list again
    private MerchantStep? RefreshVault()
    {
        VaultItemSent = false;
        Withdrawn = Withdrawing;
        Withdrawing = null;

        return RequestWithdrawList();
    }

    private MerchantStep? RequestWithdrawList()
    {
        var step = Flow.Request(MerchantRequest.Show(MerchantListKind.Withdraw));
        VaultRefreshing = step is not null;

        if (VaultRefreshing)
            VaultWaitSince = Clock();

        return step;
    }

    /// <summary>
    ///     The item of a withdraw that went through, once, or null: the Vault takes one off its row before the list comes
    ///     again. A refused withdraw gives none, so its row stays.
    /// </summary>
    public string? TakeWithdrawn()
    {
        var item = Withdrawn;
        Withdrawn = null;

        return item;
    }

    //the Vault waits for nothing, and the withdraws and deposits that waited do not go
    private void EndVaultSends()
    {
        VaultItemSent = false;
        VaultRefreshing = false;
        VaultWaitSince = null;
        Withdrawing = null;
        Withdrawn = null;
        VaultQueue.Clear();
    }

    /// <summary>
    ///     True when the list of <paramref name="kind" /> shows and does not take the item in <paramref name="slot" />. A stale
    ///     list refuses nothing: the pick asks for the list again.
    /// </summary>
    public bool Refuses(MerchantListKind kind, byte slot)
        => (Flow.ListShown == kind) && !AsksAgain(kind) && !Flow.ListTakes(slot, ItemInSlot(slot));

    //a stale list of the player's items that an option opens again: a pick asks for it again. A list that no option opens
    //stays, and a pick on it goes while its own slot still holds its item
    private bool AsksAgain(MerchantListKind kind) => Flow.ListIsStale(ItemInSlot) && Flow.CanReopen(kind);

    /// <summary>
    ///     A sell or a deposit of an inventory slot, with the item in it: the pick when its list shows, else the option that
    ///     opens the list. A deposit while the Vault waits goes after the answer.
    /// </summary>
    public MerchantStep? Offer(MerchantListKind kind, byte slot)
    {
        var request = MerchantRequest.PickSlot(kind, slot, ItemInSlot(slot));

        return kind == MerchantListKind.Deposit ? SendFromVault(request) : RequestFresh(request);
    }

    /// <summary>A withdraw of a vault item by its name; nothing while the Vault does not show. A withdraw while the Vault waits goes after the answer.</summary>
    public MerchantStep? Withdraw(string name)
        => Shows(HudWindows.Vault) ? SendFromVault(MerchantRequest.PickName(MerchantListKind.Withdraw, name)) : null;

    /// <summary>A gold option of the Vault (<see cref="MerchantOption.DepositGold" />, <see cref="MerchantOption.WithdrawGold" />); nothing while the Vault waits.</summary>
    public MerchantStep? Gold(MerchantOption option)
    {
        if (!CanRequestGold(option))
            return null;

        var step = Flow.RequestOption(option);
        VaultItemSent |= step is not null;

        if (VaultItemSent)
            VaultWaitSince = Clock();

        return step;
    }

    /// <summary>True when the Vault can send the gold option <paramref name="option" /> now.</summary>
    public bool CanRequestGold(MerchantOption option) => !VaultBusy && Flow.CanRequestOption(option);

    //a withdraw or a deposit goes now, or waits in order while the Vault waits for an answer
    private MerchantStep? SendFromVault(MerchantRequest request)
    {
        if (VaultBusy)
        {
            VaultQueue.Enqueue(request);

            return null;
        }

        return PickSent(RequestFresh(request));
    }

    //a pick of the Vault that goes waits for its answer; an option that opens the list waits in the menu state, and its
    //pick goes from VaultStep when the list comes
    private MerchantStep? PickSent(MerchantStep? step)
    {
        if (step is not { Kind: not MerchantStepKind.Option })
            return step;

        //a pick by name from the Vault is a withdraw
        VaultItemSent = true;
        VaultWaitSince = Clock();
        Withdrawing = step.Value.Kind == MerchantStepKind.Name ? step.Value.Text : null;

        return step;
    }

    //a pick on a list of the player's items whose slots changed since it came asks for the list again, and waits for it
    private MerchantStep? RequestFresh(MerchantRequest request)
    {
        if (request.IsPick && (Flow.ListShown == request.Kind) && AsksAgain(request.Kind))
            Flow.OnListClosed();

        return Flow.Request(request);
    }

    //the item in each of the slots, for a list of the player's items; an empty slot holds none
    private Dictionary<byte, string> ItemsIn(IEnumerable<byte> slots)
    {
        var items = new Dictionary<byte, string>();

        foreach (var slot in slots)
            if (ItemInSlot(slot) is { } item)
                items[slot] = item;

        return items;
    }

    /// <summary>
    ///     A pick that the sender dropped, because its slot no longer holds what the player picked: the Vault waits for no
    ///     answer to it, and the next withdraw or deposit that waited goes. Returns the step to send, or null.
    /// </summary>
    public MerchantStep? OnPickDropped()
    {
        VaultItemSent = false;

        return VaultStep(false, null);
    }

    /// <summary>
    ///     The step to send after a Vault list came: the pick that waited for it, else, when a deposit list opened the Vault
    ///     (<paramref name="opened" />), the request for the withdraw list, so the items show; else the next withdraw or
    ///     deposit that waited; else null.
    /// </summary>
    public MerchantStep? VaultStep(bool opened, MerchantStep? waitedPick)
    {
        if (waitedPick is not null)
            return PickSent(waitedPick);

        if (opened && (Flow.ListShown == MerchantListKind.Deposit))
            return RequestWithdrawList();

        //the next send that waited: a withdraw of an item that the list that came no longer has does not go (more clicks
        //than items), and the sender drops a deposit whose slot no longer holds its item (OnPickDropped)
        while (!VaultBusy && VaultQueue.TryDequeue(out var next))
        {
            if (next.Name is { } item && !VaultHas(item))
                continue;

            if (SendFromVault(next) is { } step)
                return step;
        }

        return null;
    }

    //closes the NPC windows with no close rules: the menu state does not end, and no window is dismissed
    private void CloseQuietly()
    {
        Replacing = true;

        try
        {
            CloseAll();
        } finally
        {
            Replacing = false;
        }
    }

    /// <summary>
    ///     True when a pick of <paramref name="kind" /> can go neither now nor after a request: no request waits, its list
    ///     does not show, and the main menu has no option that opens it (a list of no known kind, after the server's
    ///     follow-up dialogue). The window of such a list closes, because its entries do nothing.
    /// </summary>
    public bool ListEnded(MerchantListKind kind) => !Flow.IsWaiting && !Flow.CanShow(kind);

    /// <summary>Opens <paramref name="window" /> beside the Inventory panel, or the movable inventory when it shows.</summary>
    public void Open(HudWindow window)
    {
        Replacing = true;

        try
        {
            Windows.CloseAll();

            if (!MovableInventoryShows())
                Windows.Open(HudWindows.Inventory);

            Windows.Open(window);
        } finally
        {
            Replacing = false;
        }
    }

    /// <summary>An NPC window closed (the close binding of its panel).</summary>
    public void OnWindowClosed(HudWindow window)
    {
        if (Replacing)
            return;

        if (window == HudWindows.Vault)
            EndVaultSends();

        if (NpcMenuRoute.WindowFor(true, Flow.ListShown) == WindowOf(window))
            Flow.OnListClosed();

        if (SessionShows() || AnyShows)
            return;

        Flow.Reset();
        Dismissed = true;
    }

    /// <summary>
    ///     The player closed the NPC session: the send of the Vault ends, because the player closed the prompt or the answer
    ///     that it waited for (a withdraw closed at "how many?" keeps its row). The sends that wait still go: the Vault asks
    ///     for its withdraw list again, and the next one goes when the list comes. The menu state ends unless an NPC window
    ///     still shows its list. Returns the step to send, or null.
    /// </summary>
    public MerchantStep? OnSessionClosed()
    {
        var queue = VaultQueue.ToArray();
        EndVaultSends();

        if ((queue.Length > 0) && Shows(HudWindows.Vault) && RequestWithdrawList() is { } step)
        {
            foreach (var request in queue)
                VaultQueue.Enqueue(request);

            return step;
        }

        if (!AnyShows)
            Flow.Reset();

        return null;
    }

    private static NpcMenuWindow WindowOf(HudWindow window)
        => window == HudWindows.Merchant ? NpcMenuWindow.Merchant
            : window == HudWindows.Vault ? NpcMenuWindow.Vault
            : window == HudWindows.NpcList ? NpcMenuWindow.NpcList
            : NpcMenuWindow.Session;
}
