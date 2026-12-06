namespace Brigid.Systems;

/// <summary>
///     Where an NPC menu shows, and what a double click on an inventory item does while it shows (BRIG-198). On the new HUD
///     a shop's buy or sell list shows in the Merchant window, and a bank's withdraw or deposit list in the Vault window;
///     every other menu, and every menu on a classic HUD, shows in the NPC session. The NPC list window joins here in the
///     next phase.
/// </summary>
internal static class NpcMenuRoute
{
    /// <summary>The window of a menu whose list kind is <paramref name="listShown" /> (null for no list).</summary>
    public static NpcMenuWindow WindowFor(bool newHud, MerchantListKind? listShown)
        => !newHud ? NpcMenuWindow.Session
            : listShown switch
            {
                MerchantListKind.Buy or MerchantListKind.Sell => NpcMenuWindow.Merchant,
                MerchantListKind.Withdraw or MerchantListKind.Deposit => NpcMenuWindow.Vault,
                _ => NpcMenuWindow.Session
            };

    /// <summary>
    ///     What a double click on an inventory item does: sell it while the Merchant window shows its Sell tab, deposit it
    ///     while the Vault window shows, else use it.
    /// </summary>
    public static InventoryDoubleClick DoubleClickOf(bool merchantOpen, MerchantListKind shownTab, bool vaultOpen)
        => merchantOpen && (shownTab == MerchantListKind.Sell) ? InventoryDoubleClick.Sell
            : vaultOpen ? InventoryDoubleClick.Deposit
            : InventoryDoubleClick.Use;

    /// <summary>
    ///     True when an offer of an item that waited for its list (a sell or a deposit) can go: the slot still holds the item
    ///     that the player offered. A swap during the wait would otherwise offer another item, and the server's offer does not
    ///     name it.
    /// </summary>
    public static bool WaitedOfferStillFits(string? offeredItem, string? itemInSlotNow)
        => string.Equals(offeredItem, itemInSlotNow, StringComparison.Ordinal);
}

/// <summary>The window that shows an NPC menu (<see cref="NpcMenuRoute" />).</summary>
public enum NpcMenuWindow
{
    /// <summary>No window: a list of an NPC window that the player closed (<c>NpcWindowSwitch</c>).</summary>
    None,

    /// <summary>The NPC session (the classic dialogue, until BRIG-201).</summary>
    Session,

    /// <summary>The Merchant window of the new HUD.</summary>
    Merchant,

    /// <summary>The Vault window of the new HUD.</summary>
    Vault
}

/// <summary>What a double click on an inventory item does (<see cref="NpcMenuRoute.DoubleClickOf" />).</summary>
public enum InventoryDoubleClick
{
    Use,
    Sell,
    Deposit
}
