namespace Brigid.Systems;

/// <summary>
///     Where an NPC menu shows, and what a double click on an inventory item does while it shows (BRIG-198). On the new HUD
///     a shop's buy or sell list shows in the Merchant window, a bank's withdraw or deposit list in the Vault window, and
///     every other list (learn, forget, repair, or another item list) in the NPC list window; a menu that is not a list,
///     and every menu on a classic HUD, shows in the NPC session.
/// </summary>
internal static class NpcMenuRoute
{
    /// <summary>
    ///     The window of a menu whose list kind is <paramref name="listShown" /> (null for no list). Each kind is named, so a
    ///     new kind shows in the session until someone gives it a window.
    /// </summary>
    public static NpcMenuWindow WindowFor(bool newHud, MerchantListKind? listShown)
        => !newHud ? NpcMenuWindow.Session
            : listShown switch
            {
                MerchantListKind.Buy or MerchantListKind.Sell => NpcMenuWindow.Merchant,
                MerchantListKind.Withdraw or MerchantListKind.Deposit => NpcMenuWindow.Vault,
                MerchantListKind.LearnSkill or MerchantListKind.LearnSpell or MerchantListKind.ForgetSkill or MerchantListKind.ForgetSpell
                    or MerchantListKind.Repair or MerchantListKind.Other => NpcMenuWindow.NpcList,
                _ => NpcMenuWindow.Session
            };

    /// <summary>
    ///     What a double click on an inventory item does: sell it while the Merchant window shows its Sell tab, deposit it
    ///     while the Vault window shows, pick it while the NPC list window shows a list of the player's items (a repair),
    ///     else use it.
    /// </summary>
    public static InventoryDoubleClick DoubleClickOf(bool merchantOpen, MerchantListKind shownTab, bool vaultOpen, bool listTakesItems = false)
        => merchantOpen && (shownTab == MerchantListKind.Sell) ? InventoryDoubleClick.Sell
            : vaultOpen ? InventoryDoubleClick.Deposit
            : listTakesItems ? InventoryDoubleClick.Pick
            : InventoryDoubleClick.Use;

    /// <summary>
    ///     True when the dialogue shows in the Dialogue window (BRIG-201): on the new HUD, for a text, options, a prompt, the
    ///     Protected prompt, or a list of the player's items (a retail sell). Else it shows in the classic NPC session, which
    ///     also shows the NPC's items and the other lists.
    /// </summary>
    public static bool DialogueInWindow(bool newHud, NpcDialogue dialogue)
        => newHud
           && (dialogue.State is NpcDialogueState.Text or NpcDialogueState.Options or NpcDialogueState.Prompt or NpcDialogueState.Protected
               || ((dialogue.State == NpcDialogueState.List) && (dialogue.CurrentMenuType == Chaos.DarkAges.Definitions.MenuType.ShowPlayerItems)));

    /// <summary>
    ///     True when the dialogue shows in the Gold modal (BRIG-203): on the new HUD, for a menu's text entry that asks for
    ///     gold to deposit or withdraw (<paramref name="goldEntry" />, <see cref="MerchantFlow.GoldEntryShown" />). The
    ///     modal's OK sends the amount as the prompt's text.
    /// </summary>
    public static bool DialogueInGold(bool newHud, NpcDialogue dialogue, MerchantOption? goldEntry)
        => newHud && goldEntry is not null && (dialogue.State == NpcDialogueState.Prompt) && !dialogue.IsDialogOpcode;

    /// <summary>
    ///     True when a HUD switch moves the open dialogue to the other window: a window of the new HUD (the Dialogue window
    ///     or the Gold modal) shows it and the new HUD is a classic HUD, or the classic session shows and the new HUD is the
    ///     new HUD and its window takes the state. A list of the NPC's items stays in the classic session.
    /// </summary>
    public static bool DialogueMoves(bool newHud, bool windowShows, bool sessionShows, NpcDialogue dialogue)
        => dialogue.IsOpen && ((windowShows && !newHud) || (sessionShows && DialogueInWindow(newHud, dialogue)));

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

    /// <summary>
    ///     No window, and the dialogue hides: the Vault keeps the NPC's main menu that answered its withdraw or deposit on a
    ///     retail server (<c>NpcWindowSwitch</c>).
    /// </summary>
    Kept,

    /// <summary>The NPC session (the classic dialogue, until BRIG-201).</summary>
    Session,

    /// <summary>The Merchant window of the new HUD.</summary>
    Merchant,

    /// <summary>The Vault window of the new HUD.</summary>
    Vault,

    /// <summary>The NPC list window of the new HUD.</summary>
    NpcList
}

/// <summary>What a double click on an inventory item does (<see cref="NpcMenuRoute.DoubleClickOf" />).</summary>
public enum InventoryDoubleClick
{
    Use,
    Sell,
    Deposit,
    Pick
}
