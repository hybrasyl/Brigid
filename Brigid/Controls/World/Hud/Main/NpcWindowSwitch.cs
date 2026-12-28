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
///         its answer and the list after it goes when that list comes, in order. A refusal drops the ones that wait, and a
///         chat line names them.</item>
///         <item>The time limits run each frame (<see cref="Tick" />). A refresh with no list for
///         <see cref="REFRESH_WAIT_MS" /> ends, and the sends that wait go on: an empty retail bank sends no withdraw list.
///         A withdraw list that comes after that shows, and does not end the request that waits. A send with no answer for
///         <see cref="VAULT_WAIT_MS" />, or a list that does not come for a send, ends the sends that wait, and a chat line
///         says so.</item>
///         <item>A click on an NPC is a new request: a list that it brings shows, also after the player closed a list.</item>
///         <item>
///             A retail sell list shows in the NPC list window, as retail shows it in a list like the learn and forget lists,
///             not in the Merchant window (<see cref="MerchantFlow.SellsInWindow" />).
///         </item>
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

    /// <summary>
    ///     The longest time that the Vault waits for its withdraw list again before the next send goes. A retail bank with no
    ///     items sends no list.
    /// </summary>
    public const long REFRESH_WAIT_MS = 2000;

    private readonly Func<long> Clock;
    private readonly HudWindowHost Windows;
    private readonly Func<bool> SessionShows;
    private readonly Func<bool> MovableInventoryShows;
    private readonly Func<byte, string?> ItemInSlot;
    private readonly Func<string, bool> VaultHas;
    private readonly Action<string> Notice;

    //the withdraws and deposits that the player asked for while the Vault waited, in order
    private readonly Queue<MerchantRequest> VaultQueue = new();
    private long? VaultWaitSince;

    //the item of the withdraw or deposit that the Vault sent last, or whose list it asked for, or the gold; the chat line
    //of a send that ends with no answer names it
    private string? Sending;

    //what the Vault waits for: the answer to a send (a pick or a gold option), its withdraw list again, or the list of a
    //withdraw or deposit whose pick waits for it
    private enum VaultWait { None, Sent, Refresh, ListAsked }

    private VaultWait Wait;

    //true after a refresh ended with no list: a withdraw list that comes now answers it
    private bool LateRefresh;
    private string? Withdrawing;
    private string? Withdrawn;
    private bool Replacing;
    private bool Dismissed;
    private bool Kept;
    private uint? LastSource;

    //true while the buy list that a tab asked for has no answer
    private bool BuyAsked;

    //the entity that the player clicked last, until the next menu
    private uint? Clicked;

    /// <param name="windows">The windows of the new HUD.</param>
    /// <param name="flow">The menu state of the NPC.</param>
    /// <param name="sessionShows">True while the dialogue of the NPC shows.</param>
    /// <param name="movableInventoryShows">True while the movable inventory window shows.</param>
    /// <param name="itemInSlot">The name of the item in an inventory slot, or null.</param>
    /// <param name="clock">The time in milliseconds; null for a monotonic clock.</param>
    /// <param name="vaultHas">True when the Vault's withdraw list has an item of the name; null for a list that has all.</param>
    /// <param name="notice">Shows a chat line to the player: the sends that did not go or got no answer; null for none.</param>
    public NpcWindowSwitch(
        HudWindowHost windows,
        MerchantFlow flow,
        Func<bool> sessionShows,
        Func<bool> movableInventoryShows,
        Func<byte, string?> itemInSlot,
        Func<long>? clock = null,
        Func<string, bool>? vaultHas = null,
        Action<string>? notice = null)
    {
        Clock = clock ?? (() => Environment.TickCount64);
        VaultHas = vaultHas ?? (_ => true);
        Notice = notice ?? (_ => { });
        Windows = windows;
        Flow = flow;
        SessionShows = sessionShows;
        MovableInventoryShows = movableInventoryShows;
        ItemInSlot = itemInSlot;
    }

    /// <summary>The menu state of the NPC.</summary>
    public MerchantFlow Flow { get; }

    /// <summary>True when the Vault sent a pick or a gold option that a dialogue close has not ended yet.</summary>
    internal bool VaultItemSent => Wait == VaultWait.Sent;

    /// <summary>True when the Vault asked for its withdraw list again and the list has not come.</summary>
    internal bool VaultRefreshing => Wait == VaultWait.Refresh;

    /// <summary>
    ///     True while the Vault waits for an answer: a send of it, its list again, a list that a request waits for, or the
    ///     answer to a pick outside the Vault. The time limits end the wait in <see cref="Tick" />, so that the sends that
    ///     wait go in their order.
    /// </summary>
    public bool VaultBusy => (Wait != VaultWait.None) || Flow.IsWaiting || Flow.PickWaits;

    /// <summary>
    ///     The time limits of the Vault; the owner calls it each frame. Returns the step to send, or null. A refresh with no
    ///     list for <see cref="REFRESH_WAIT_MS" /> ends, and the next send that waits goes. A send with no answer for
    ///     <see cref="VAULT_WAIT_MS" />, or an option whose list does not come in <see cref="MerchantFlow.WAIT_MS" />, ends with
    ///     the sends that wait, and a chat line says so. When the Vault waits for nothing and sends wait (a dialogue answered
    ///     the refresh, a pick outside the Vault got its answer), the next one goes.
    /// </summary>
    public MerchantStep? Tick()
    {
        //a retail vendor with no stock sends nothing for its buy list
        if (BuyAsked && !Flow.IsWaiting)
        {
            BuyAsked = false;
            Notice(NpcDialogue.NO_STOCK_NOTICE);
        }

        //the refresh waits in the menu state, for REFRESH_WAIT_MS at most
        if ((Wait == VaultWait.Refresh) && !Flow.IsWaiting)
        {
            Wait = VaultWait.None;
            LateRefresh = true;
        }

        //the send went, and its answer did not come: it can have gone through. A list that does not come ends with the
        //wait of the menu state
        if ((Wait == VaultWait.Sent) && WaitedFor(VAULT_WAIT_MS))
            DropVaultSends($"No reply for {Sending}. Check your inventory before you try again.", false);
        else if ((Wait == VaultWait.ListAsked) && !Flow.IsWaiting)
            DropVaultSends(null, true);

        return (Wait == VaultWait.None) && (VaultQueue.Count > 0) ? VaultStep(false, null) : null;
    }

    private void ResetFlow()
    {
        Flow.Reset();
        BuyAsked = false;
    }

    private bool WaitedFor(long ms) => VaultWaitSince is { } since && (Clock() - since >= ms);

    /// <summary>The number of withdraws and deposits that wait for the Vault. Internal for the tests.</summary>
    internal int VaultQueued => VaultQueue.Count;

    /// <summary>
    ///     A tab of an NPC window asks for its list. A buy list that does not come gives a chat line (<see cref="Tick" />).
    ///     Returns the step to send, or null.
    /// </summary>
    public MerchantStep? RequestList(MerchantListKind kind)
    {
        var step = Flow.Request(MerchantRequest.Show(kind));

        if (step is not null)
            BuyAsked = kind == MerchantListKind.Buy;

        return step;
    }

    /// <summary>True when the last menu came from another NPC than the menu before it.</summary>
    public bool SourceChanged { get; private set; }

    /// <summary>True while any NPC window shows.</summary>
    public bool AnyShows => HudWindows.NpcWindows.Any(Shows);

    public bool Shows(HudWindow window) => Windows.PanelFor(window).Visible;

    /// <summary>Closes every NPC window (a map change, a change to a retail layout); each close runs its close rules.</summary>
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

        if (Clicked == source)
            Dismissed = false;

        Clicked = null;

        //the withdraw list of a refresh that ended with no list: it shows, and the request that waits and its time
        //limit stay, because it is not their answer
        if (LateRefresh && !SourceChanged && Flow.OnLateList(type, pursuit, MerchantListKind.Withdraw))
        {
            LateRefresh = false;
            Kept = false;

            return null;
        }

        BuyAsked = false;

        //a list does not answer a send; a prompt, a dialogue or a menu does
        var listAsked = EndWaitForAnswer(!MerchantFlow.IsList(type));

        //a list closed at one NPC says nothing about the next NPC; the windows of the last NPC close, because their lists
        //and picks belong to it and a pick would go to the new NPC. Their close keeps the new NPC's menu state
        if (SourceChanged)
        {
            Dismissed = false;
            CloseQuietly();
            DropVaultSends(null, listAsked);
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

        //a refusal: the server's text tells the player about the send that it answers, and a chat line names the sends
        //that waited, and the pick whose list did not come
        if (type is MenuType.Menu or MenuType.MenuWithArgs)
        {
            Dismissed = false;
            DropVaultSends(null, listAsked);
        }

        //the list of another kind, or a list that does not take the pick, in place of the list of a send
        else if (listAsked && waited is null)
            DropVaultSends(null, true);

        return waited;
    }

    /// <summary>
    ///     The player clicked the entity <paramref name="id" />: a new request, so the next menu that comes from it shows. A
    ///     late list of another NPC does not.
    /// </summary>
    public void OnEntityClicked(uint id) => Clicked = id;

    /// <summary>The window that shows the menu that came last; <see cref="NpcMenuWindow.None" /> for a list that the player closed.</summary>
    public NpcMenuWindow WindowFor(bool newHud)
    {
        if (Kept && newHud)
            return NpcMenuWindow.Kept;

        var window = NpcMenuRoute.WindowFor(newHud, Flow.ListShown);

        //a retail sell list shows in the NPC list window
        if ((window == NpcMenuWindow.Merchant) && (Flow.ListShown == MerchantListKind.Sell) && !Flow.SellsInWindow)
            window = NpcMenuWindow.NpcList;

        return Dismissed && (window != NpcMenuWindow.Session) ? NpcMenuWindow.None : window;
    }

    /// <summary>The player picked an option of a menu in the dialogue.</summary>
    public void OnOptionPicked(string? text)
    {
        Dismissed = false;

        if (text is not null)
            Flow.OnOptionPicked(text);
    }

    /// <summary>A dialogue (0x30) from the NPC: returns the request for the withdraw list again, or null.</summary>
    public MerchantStep? OnDialogue(bool closed)
    {
        BuyAsked = false;
        Flow.OnDialog();
        Clicked = null;
        var listAsked = EndWaitForAnswer(true);

        //a dialogue in place of the list of a send (a refusal): the pick did not go, and nor do the sends that wait
        if (listAsked)
            DropVaultSends(null, true);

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
        Wait = VaultWait.None;
        Withdrawn = Withdrawing;
        Withdrawing = null;

        return RequestWithdrawList();
    }

    private MerchantStep? RequestWithdrawList()
    {
        var step = Flow.Request(MerchantRequest.Show(MerchantListKind.Withdraw), REFRESH_WAIT_MS);

        if (step is not null)
            Wait = VaultWait.Refresh;

        return step;
    }

    //an answer of the NPC ends the wait for a list, and an answer that can answer a send (answersSend: not a list) ends
    //the time limit of the send, because a prompt for the amount can show for longer; the send itself waits for its
    //close. Returns true when a pick waited for its list
    private bool EndWaitForAnswer(bool answersSend)
    {
        var listAsked = Wait == VaultWait.ListAsked;

        if (Wait is VaultWait.Refresh or VaultWait.ListAsked)
            Wait = VaultWait.None;

        if (answersSend || (Wait != VaultWait.Sent))
            VaultWaitSince = null;

        LateRefresh = false;

        return listAsked;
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
        EndWaitForAnswer(true);
        Wait = VaultWait.None;
        Sending = null;
        Withdrawing = null;
        Withdrawn = null;
        VaultQueue.Clear();
    }

    //the sends of the Vault end with no word from the server: one chat line gives the reason (lead), and names the sends
    //that did not go, with the current one when its pick did not go
    private void DropVaultSends(string? lead, bool withCurrent)
    {
        var dropped = new List<string>();

        if (withCurrent && Sending is { } current)
            dropped.Add(current);

        dropped.AddRange(VaultQueue.Select(NameOf));
        EndVaultSends();

        var notSent = dropped.Count > 0 ? $"Not sent: {string.Join(", ", dropped)}." : null;
        var line = string.Join(" ", new[] { lead, notSent }.OfType<string>());

        if (line.Length > 0)
            Notice(line);
    }

    //the name of the item of a withdraw or a deposit
    private static string NameOf(MerchantRequest request) => request.Name ?? request.Item ?? "an item";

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

        if (step is not null)
        {
            Wait = VaultWait.Sent;
            VaultWaitSince = Clock();
            Sending = "the gold";
        }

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

        Sending = NameOf(request);

        return PickSent(RequestFresh(request));
    }

    //a pick of the Vault that goes waits for its answer; an option that opens the list waits in the menu state, and its
    //pick goes from VaultStep when the list comes
    private MerchantStep? PickSent(MerchantStep? step)
    {
        if (step is { Kind: MerchantStepKind.Option })
        {
            Wait = VaultWait.ListAsked;

            return step;
        }

        if (step is null)
            return null;

        //a pick by name from the Vault is a withdraw
        Wait = VaultWait.Sent;
        VaultWaitSince = Clock();
        Withdrawing = step.Value.Kind == MerchantStepKind.Name ? step.Value.Text : null;

        return step;
    }

    /// <summary>
    ///     A pick outside the Vault (a buy, or a pick on the NPC list window): the pick when its list shows, else the option
    ///     that opens the list. While another pick waits for its answer it does not go, and a chat line says so.
    /// </summary>
    public MerchantStep? Pick(MerchantRequest request) => RequestFresh(request);

    //a pick on a list of the player's items whose slots changed since it came asks for the list again, and waits for it.
    //A pick does not go while another pick waits for its answer (a Vault send waits in its queue before this)
    private MerchantStep? RequestFresh(MerchantRequest request)
    {
        if (request.IsPick && Flow.PickWaits)
        {
            Notice("Wait for the answer to the last pick.");

            return null;
        }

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
        Flow.OnPickDropped();
        Sending = null;

        if (Wait == VaultWait.Sent)
            Wait = VaultWait.None;

        return VaultStep(false, null);
    }

    /// <summary>
    ///     The step to send after a Vault list came: the pick that waited for it, else, when a deposit list opened the Vault
    ///     (<paramref name="opened" />), the request for the withdraw list, so the items show; else the next withdraw or
    ///     deposit that waited; else null.
    /// </summary>
    public MerchantStep? VaultStep(bool opened, MerchantStep? waitedPick)
    {
        //a withdraw goes only when the list has the item (more clicks than items), also one that waited for this list; a
        //chat line names the ones that do not go. The sender drops a deposit whose slot no longer holds its item
        //(OnPickDropped)
        List<string>? gone = null;

        if (waitedPick is { } pick)
        {
            var withdrawn = pick.Kind == MerchantStepKind.Name ? pick.Text : null;

            if (ListHas(withdrawn))
                return PickSent(pick);

            (gone ??= []).Add(withdrawn!);
            Sending = null;
        }
        else if (opened && (Flow.ListShown == MerchantListKind.Deposit))
            return RequestWithdrawList();

        //the next send that waited
        MerchantStep? step = null;

        while ((step is null) && !VaultBusy && VaultQueue.TryDequeue(out var next))
        {
            if (ListHas(next.Name))
                step = SendFromVault(next);
            else
                (gone ??= []).Add(next.Name!);
        }

        if (gone is not null)
            Notice($"Not in the vault: {string.Join(", ", gone)}.");

        return step;
    }

    //true when the withdraw list has the item of a withdraw; a deposit (no name) needs nothing of it
    private bool ListHas(string? withdrawn) => withdrawn is null || VaultHas(withdrawn);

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

        ResetFlow();
        Dismissed = true;
    }

    /// <summary>
    ///     The player closed the dialogue: the send of the Vault ends, because the player closed the prompt or the answer
    ///     that it waited for (a withdraw closed at "how many?" keeps its row). The sends that wait still go: the Vault asks
    ///     for its withdraw list again, and the next one goes when the list comes. A list that the Vault waits for still comes,
    ///     so its wait stays. The menu state ends unless an NPC window still shows its list. Returns the step to send, or null.
    /// </summary>
    public MerchantStep? OnSessionClosed()
    {
        var vaultShows = Shows(HudWindows.Vault);

        if (vaultShows && (Wait is VaultWait.ListAsked or VaultWait.Refresh))
            return null;

        var queue = VaultQueue.ToArray();
        EndVaultSends();

        //the sends that wait go after the list; when the list cannot be asked for now, Tick sends them
        if (vaultShows)
        {
            foreach (var request in queue)
                VaultQueue.Enqueue(request);

            return queue.Length > 0 ? RequestWithdrawList() : null;
        }

        if (!AnyShows)
            ResetFlow();

        return null;
    }

    private static NpcMenuWindow WindowOf(HudWindow window)
        => window == HudWindows.Merchant ? NpcMenuWindow.Merchant
            : window == HudWindows.Vault ? NpcMenuWindow.Vault
            : window == HudWindows.NpcList ? NpcMenuWindow.NpcList
            : NpcMenuWindow.Session;
}
