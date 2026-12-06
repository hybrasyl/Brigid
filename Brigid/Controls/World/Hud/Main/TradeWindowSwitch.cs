#region
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.ViewModel;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>
///     The rules of the Trade window of the new HUD (BRIG-199), pure of the network: one exchange window shows an open
///     exchange, the Trade window on the new HUD and the classic exchange window on the others.
///     <list type="bullet">
///         <item>
///             The start of an exchange opens the Trade window, centred at the top of the world. The window is part of the
///             new HUD, so it shows only with it; it opens also on a classic HUD, so that a switch to the new HUD shows it.
///         </item>
///         <item>
///             While the new HUD shows, the movable inventory opens under the Trade window (<see cref="MovableInventorySwitch.OpenForTrade" />),
///             one time in each exchange: at the start, or at the first switch to the new HUD. The close of the exchange closes
///             the Trade window and puts the inventory back (<see cref="MovableInventorySwitch.EndTrade" />).
///         </item>
///         <item>
///             <see cref="ClassicShows" /> tells the classic window whether it shows. <see cref="HudChanged" /> shows the state
///             again in the Trade window after a switch, because a request in the classic window raises no exchange event.
///         </item>
///         <item>
///             On the new HUD, Escape cancels an open trade (<see cref="Escape" />), and a second Escape while the cancel waits
///             does nothing more, as on the classic window. The gold and count prompts show over the window of the exchange
///             (<see cref="PromptArea" />). An item goes to the exchange only while it takes offers and no swap holds its slot
///             (<see cref="Offers" />).
///         </item>
///     </list>
/// </summary>
internal sealed class TradeWindowSwitch : IDisposable
{
    private readonly Exchange State;
    private readonly HudFloatingWindow Window;
    private readonly TradeWindowControl Content;
    private readonly MovableInventorySwitch Inventory;
    private readonly HudFloatingWindow InventoryWindow;
    private readonly Func<bool> MainHudShows;
    private readonly Func<byte, bool> SlotHeld;
    private bool InventoryHeld;

    /// <param name="state">The exchange.</param>
    /// <param name="window">The Trade window, with <paramref name="content" /> in it.</param>
    /// <param name="content">The inside of the Trade window.</param>
    /// <param name="inventory">The rules of the movable inventory.</param>
    /// <param name="inventoryWindow">The movable inventory window, for its size.</param>
    /// <param name="mainHudShows">True while the new HUD shows.</param>
    /// <param name="slotHeld">True for an inventory slot that an unanswered swap holds.</param>
    public TradeWindowSwitch(
        Exchange state,
        HudFloatingWindow window,
        TradeWindowControl content,
        MovableInventorySwitch inventory,
        HudFloatingWindow inventoryWindow,
        Func<bool> mainHudShows,
        Func<byte, bool> slotHeld)
    {
        State = state;
        Window = window;
        Content = content;
        Inventory = inventory;
        InventoryWindow = inventoryWindow;
        MainHudShows = mainHudShows;
        SlotHeld = slotHeld;

        State.Started += Open;
        State.Closed += Close;
    }

    /// <summary>True when the classic exchange window shows: an exchange is open, and a classic HUD shows.</summary>
    public bool ClassicShows => State.IsActive && !MainHudShows();

    public void Dispose()
    {
        State.Started -= Open;
        State.Closed -= Close;
    }

    /// <summary>The HUD changed: the Trade window shows the state again, and holds the inventory if it does not yet.</summary>
    public void HudChanged()
    {
        if (!MainHudShows() || !State.IsActive)
            return;

        Content.Refresh();
        HoldInventory();
    }

    /// <summary>Escape on the new HUD: true when it went to an open trade, which it cancels.</summary>
    public bool Escape()
    {
        if (!MainHudShows() || !Window.Visible)
            return false;

        Content.Cancel();

        return true;
    }

    /// <summary>The area that the gold and count prompts of the exchange show over: the Trade window, or <paramref name="classic" />.</summary>
    public Rectangle PromptArea(Rectangle classic) => MainHudShows() ? Window.ScreenBounds : classic;

    /// <summary>True when an item of <paramref name="slot" /> goes to the exchange.</summary>
    public bool Offers(byte slot) => State.TakesOffers && !SlotHeld(slot);

    private void Open()
    {
        Window.MoveTo(MainHudLayout.TradePlace(new Point(Window.Width, Window.Height)));
        Window.Visible = true;
        InventoryHeld = false;

        if (MainHudShows())
            HoldInventory();
    }

    private void Close(string? message)
    {
        Window.Visible = false;
        InventoryHeld = false;
        Inventory.EndTrade();
    }

    private void HoldInventory()
    {
        if (InventoryHeld)
            return;

        InventoryHeld = true;
        Inventory.OpenForTrade(MainHudLayout.TradeInventoryPlace(Window.Bounds, new Point(InventoryWindow.Width, InventoryWindow.Height)));
    }
}
