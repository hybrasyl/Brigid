namespace Brigid.Systems;

/// <summary>
///     Where an NPC menu shows, and what a double click on an inventory item does while it shows (BRIG-198). On the new HUD
///     a shop's buy or sell list shows in the Merchant window; every other menu, and every menu on a classic HUD, shows in
///     the NPC session. The Vault and the NPC list windows join here in the next phases.
/// </summary>
internal static class NpcMenuRoute
{
    /// <summary>The window of a menu whose list kind is <paramref name="listShown" /> (null for no list).</summary>
    public static NpcMenuWindow WindowFor(bool newHud, MerchantListKind? listShown)
        => newHud && listShown is MerchantListKind.Buy or MerchantListKind.Sell ? NpcMenuWindow.Merchant : NpcMenuWindow.Session;

    /// <summary>True when a double click on an inventory item sells it: the Merchant window shows its Sell tab.</summary>
    public static bool SellsOnDoubleClick(bool merchantOpen, MerchantListKind shownTab) => merchantOpen && (shownTab == MerchantListKind.Sell);

    /// <summary>
    ///     True when a sell that waited for the sell list can go: the slot still holds the item that the player dropped. A
    ///     swap during the wait would otherwise sell another item, and the server's offer does not name it.
    /// </summary>
    public static bool WaitedSellStillFits(string? droppedItem, string? itemInSlotNow)
        => string.Equals(droppedItem, itemInSlotNow, StringComparison.Ordinal);
}

/// <summary>The window that shows an NPC menu (<see cref="NpcMenuRoute" />).</summary>
public enum NpcMenuWindow
{
    /// <summary>The NPC session (the classic dialogue, until BRIG-201).</summary>
    Session,

    /// <summary>The Merchant window of the new HUD.</summary>
    Merchant
}
