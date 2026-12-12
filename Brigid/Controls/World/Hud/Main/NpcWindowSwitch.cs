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
///         <item>A sell or a deposit that waits for its list goes only while its slot holds the item that the player
///         offered.</item>
///         <item>A withdraw or a deposit that the Vault sent makes the next dialogue close ask for the withdraw list again,
///         because Hybrasyl ends one that went through with a close (<c>SendCloseDialog</c>). A retail server answers it with
///         the NPC's main menu: the Vault keeps that menu (<see cref="NpcMenuWindow.Kept" />, the dialogue does not show) and
///         asks for the withdraw list again. Any other options menu (a refusal) ends the refresh.</item>
///         <item>
///             A retail sell list shows in the NPC list window, as retail shows it in a list like the learn and forget lists,
///             not in the Merchant window (<see cref="MerchantFlow.SellsInWindow" />).
///         </item>
///         <item>A deposit list that opens the Vault asks for the withdraw list, when no pick waits, so the items show.</item>
///     </list>
/// </summary>
internal sealed class NpcWindowSwitch
{
    private readonly HudWindowHost Windows;
    private readonly Func<bool> SessionShows;
    private readonly Func<bool> MovableInventoryShows;
    private readonly Func<byte, string?> ItemInSlot;
    private (byte Slot, string Item)? PendingOffer;
    private bool Replacing;
    private bool Dismissed;
    private bool Kept;
    private uint? LastSource;

    /// <param name="windows">The windows of the new HUD.</param>
    /// <param name="flow">The menu state of the NPC.</param>
    /// <param name="sessionShows">True while the NPC session (the classic dialogue) shows.</param>
    /// <param name="movableInventoryShows">True while the movable inventory window shows.</param>
    /// <param name="itemInSlot">The name of the item in an inventory slot, or null.</param>
    public NpcWindowSwitch(
        HudWindowHost windows,
        MerchantFlow flow,
        Func<bool> sessionShows,
        Func<bool> movableInventoryShows,
        Func<byte, string?> itemInSlot)
    {
        Windows = windows;
        Flow = flow;
        SessionShows = sessionShows;
        MovableInventoryShows = movableInventoryShows;
        ItemInSlot = itemInSlot;
    }

    /// <summary>The menu state of the NPC.</summary>
    public MerchantFlow Flow { get; }

    /// <summary>True when the Vault sent a withdraw or a deposit that a dialogue close has not ended yet.</summary>
    internal bool VaultItemSent { get; private set; }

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

        //a list closed at one NPC says nothing about the next NPC; the windows of the last NPC close, because their lists
        //and picks belong to it and a pick would go to the new NPC. Their close keeps the new NPC's menu state
        if (SourceChanged)
        {
            Dismissed = false;
            CloseQuietly();
            PendingOffer = null;
            VaultItemSent = false;
        }

        var waited = KeepWaitedOffer(Flow.OnMenu(source, type, pursuit, options, args, slots));
        Kept = false;

        //retail answers a withdraw or a deposit of the Vault with the NPC's main menu: the Vault keeps it, and its list
        //comes again with the new counts
        if (Flow.LastWasMainMenu && !SourceChanged && VaultItemSent && Shows(HudWindows.Vault))
        {
            Kept = true;
            VaultItemSent = false;
            Dismissed = false;

            return Flow.Request(MerchantRequest.Show(MerchantListKind.Withdraw));
        }

        if (type is MenuType.Menu or MenuType.MenuWithArgs)
        {
            Dismissed = false;
            VaultItemSent = false;
        }

        return waited;
    }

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

        //an NPC that talks again (a dialogue that does not close) can send a list next, which shows
        if (!closed)
            Dismissed = false;

        if (!closed || !VaultItemSent || !Shows(HudWindows.Vault))
            return null;

        VaultItemSent = false;

        return Flow.Request(MerchantRequest.Show(MerchantListKind.Withdraw));
    }

    /// <summary>True when the list of <paramref name="kind" /> shows and does not name <paramref name="slot" />: the NPC does not take that item.</summary>
    public bool Refuses(MerchantListKind kind, byte slot) => (Flow.ListShown == kind) && !Flow.ListNamesSlot(slot);

    /// <summary>A sell or a deposit of an inventory slot: the pick when its list shows, else the option that opens the list.</summary>
    public MerchantStep? Offer(MerchantListKind kind, byte slot)
    {
        var step = Flow.Request(MerchantRequest.PickSlot(kind, slot));
        PendingOffer = step is { Kind: MerchantStepKind.Option } ? (slot, ItemInSlot(slot) ?? string.Empty) : null;

        if ((kind == MerchantListKind.Deposit) && step is not null)
            VaultItemSent = true;

        return step;
    }

    /// <summary>A withdraw of a vault item by its name; nothing while the Vault does not show.</summary>
    public MerchantStep? Withdraw(string name)
    {
        if (!Shows(HudWindows.Vault))
            return null;

        var step = Flow.Request(MerchantRequest.PickName(MerchantListKind.Withdraw, name));

        if (step is not null)
            VaultItemSent = true;

        return step;
    }

    /// <summary>
    ///     The step to send after a Vault list came: the pick that waited for it, else, when a deposit list opened the Vault
    ///     (<paramref name="opened" />), the request for the withdraw list, so the items show; else null.
    /// </summary>
    public MerchantStep? VaultStep(bool opened, MerchantStep? waitedPick)
        => waitedPick
           ?? (opened && (Flow.ListShown == MerchantListKind.Deposit) ? Flow.Request(MerchantRequest.Show(MerchantListKind.Withdraw)) : null);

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
            VaultItemSent = false;

        if (NpcMenuRoute.WindowFor(true, Flow.ListShown) == WindowOf(window))
            Flow.OnListClosed();

        if (SessionShows() || AnyShows)
            return;

        Flow.Reset();
        PendingOffer = null;
        Dismissed = true;
    }

    /// <summary>The player closed the NPC session: the menu state ends unless an NPC window still shows its list.</summary>
    public void OnSessionClosed()
    {
        if (!AnyShows)
            Flow.Reset();
    }

    private static NpcMenuWindow WindowOf(HudWindow window)
        => window == HudWindows.Merchant ? NpcMenuWindow.Merchant
            : window == HudWindows.Vault ? NpcMenuWindow.Vault
            : window == HudWindows.NpcList ? NpcMenuWindow.NpcList
            : NpcMenuWindow.Session;

    //an offer that waited for its list goes only when its slot still holds the item that the player offered
    private MerchantStep? KeepWaitedOffer(MerchantStep? waitedPick)
    {
        var pending = PendingOffer;
        PendingOffer = null;

        if ((waitedPick is { Kind: MerchantStepKind.ItemSlot } pick) && (pending is { } offer) && (offer.Slot == pick.SlotNumber)
            && !NpcMenuRoute.WaitedOfferStillFits(offer.Item, ItemInSlot(offer.Slot)))
            return null;

        return waitedPick;
    }
}
