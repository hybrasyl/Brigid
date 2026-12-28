#region
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.ViewModel;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>
///     The rules of the Trade window of the new HUD (BRIG-199), pure of the network: one exchange window shows an open
///     exchange, the Trade window on New and the classic exchange window on a retail layout.
///     <list type="bullet">
///         <item>
///             The start of an exchange opens the Trade window, centred at the top of the world. The window is part of the
///             new HUD, so it shows only with it; it opens also on a retail layout, so that a switch to the new HUD shows it.
///         </item>
///         <item>
///             While the new HUD shows, the movable inventory opens under the Trade window (<see cref="MovableInventorySwitch.OpenForTrade" />),
///             one time in each exchange: at the start, or at the first switch to the new HUD. The close of the exchange closes
///             the Trade window and puts the inventory back (<see cref="MovableInventorySwitch.EndTrade" />).
///         </item>
///         <item>
///             On a retail layout the classic window shows the exchange instead: at the start and at a change to that layout. A
///             switch to the new HUD hides it and shows the state again in the Trade window (<see cref="HudChanged" />),
///             because a request in the classic window raises no exchange event. The classic window hides itself when the
///             exchange closes. The Inventory tab opens at its normal size, one time in each exchange, because the player
///             drags the items from there.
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
    private readonly Action ShowClassic;
    private readonly Action HideClassic;
    private readonly Action OpenInventoryTab;
    private readonly Func<bool> MainHudShows;
    private readonly Func<byte, bool> SlotHeld;
    private bool InventoryHeld;
    private bool InventoryTabOpened;

    /// <summary>The other player accepted and waits for the player's answer, so a hidden HUD shows.</summary>
    public event Action? AnswerNeeded;

    /// <param name="state">The exchange.</param>
    /// <param name="window">The Trade window, with <paramref name="content" /> in it.</param>
    /// <param name="content">The inside of the Trade window.</param>
    /// <param name="inventory">The rules of the movable inventory.</param>
    /// <param name="showClassic">Shows the open exchange in the classic window, when it does not show yet.</param>
    /// <param name="hideClassic">Hides the classic window.</param>
    /// <param name="openInventoryTab">Shows the Inventory tab of the retail layouts at its normal size.</param>
    /// <param name="mainHudShows">True while the new HUD shows.</param>
    /// <param name="slotHeld">True for an inventory slot that an unanswered swap holds.</param>
    public TradeWindowSwitch(
        Exchange state,
        HudFloatingWindow window,
        TradeWindowControl content,
        MovableInventorySwitch inventory,
        Action showClassic,
        Action hideClassic,
        Action openInventoryTab,
        Func<bool> mainHudShows,
        Func<byte, bool> slotHeld)
    {
        State = state;
        Window = window;
        Content = content;
        Inventory = inventory;
        ShowClassic = showClassic;
        HideClassic = hideClassic;
        OpenInventoryTab = openInventoryTab;
        MainHudShows = mainHudShows;
        SlotHeld = slotHeld;

        State.Started += Open;
        State.Closed += Close;
        State.Accepted += OnAccepted;
    }

    public void Dispose()
    {
        State.Started -= Open;
        State.Closed -= Close;
        State.Accepted -= OnAccepted;
    }

    /// <summary>
    ///     The HUD changed: on the new HUD the classic window hides, and the Trade window shows the state again and holds the
    ///     inventory if it does not yet; on a retail layout the classic window shows an open exchange.
    /// </summary>
    public void HudChanged()
    {
        if (!MainHudShows())
        {
            if (State.IsActive)
                ShowOnRetail();

            return;
        }

        HideClassic();

        if (!State.IsActive)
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
        InventoryTabOpened = false;

        if (MainHudShows())
            HoldInventory();
        else
            ShowOnRetail();
    }

    private void Close(string? message)
    {
        Window.Visible = false;
        InventoryHeld = false;
        Inventory.EndTrade();
    }

    private void OnAccepted(bool rightSide)
    {
        if (rightSide && !State.ShowsMyAccept)
            AnswerNeeded?.Invoke();
    }

    private void ShowOnRetail()
    {
        ShowClassic();

        if (InventoryTabOpened)
            return;

        InventoryTabOpened = true;
        OpenInventoryTab();
    }

    private void HoldInventory()
    {
        if (InventoryHeld)
            return;

        InventoryHeld = true;
        Inventory.OpenForTrade(Window.Bounds);
    }
}
