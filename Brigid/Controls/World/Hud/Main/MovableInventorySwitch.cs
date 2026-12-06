#region
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>
///     The rules between the Inventory panel and the movable inventory window of the new HUD (BRIG-186): one of the two
///     shows, or neither. The float button of the panel closes the panel and opens the window; the dock button closes the
///     window and opens the panel; X closes the window; the panel that opens in any other way (A, the window button) closes
///     the window. The window opens at its saved place, kept on the screen, or at the centre of the world. The switch holds
///     whether the window is open and where, from the settings that the owner gives it, and raises
///     <see cref="SettingsChanged" /> for the owner to save them. The window is part of the new HUD, so it hides and shows
///     with it; <see cref="Restore" /> opens it at the start when the settings have it open.
/// </summary>
internal sealed class MovableInventorySwitch
{
    private readonly HudWindowHost Windows;
    private readonly HudFloatingWindow Window;

    /// <param name="windows">The windows of the new HUD, which hold the Inventory panel.</param>
    /// <param name="window">The movable inventory window.</param>
    /// <param name="open">True when the saved settings have the window open.</param>
    /// <param name="place">The saved place of the window, or null for the centre of the world.</param>
    public MovableInventorySwitch(HudWindowHost windows, HudFloatingWindow window, bool open, (int X, int Y)? place)
    {
        Windows = windows;
        Window = window;
        RemembersOpen = open;
        Place = place;
        Window.Moved += moved =>
        {
            Place = (moved.X, moved.Y);
            SettingsChanged?.Invoke();
        };
    }

    /// <summary>True while the window is open or hidden with the new HUD; the owner saves it.</summary>
    public bool RemembersOpen { get; private set; }

    /// <summary>The place of the window after its last move, or null for the centre of the world; the owner saves it.</summary>
    public (int X, int Y)? Place { get; private set; }

    /// <summary><see cref="RemembersOpen" /> or <see cref="Place" /> changed: the owner saves them.</summary>
    public event Action? SettingsChanged;

    /// <summary>The window hid: the owner ends its hover and closes the lists over it.</summary>
    public event Action? WindowHidden;

    /// <summary>The window showed: the owner selects the hidden classic inventory, as the panel does.</summary>
    public event Action? WindowShown;

    /// <summary>The float button of the panel: the panel closes, and the window opens and is remembered open.</summary>
    public void Float()
    {
        Windows.Close(HudWindows.Inventory);
        Show();
        RemembersOpen = true;
        SettingsChanged?.Invoke();
    }

    /// <summary>The dock button of the window: the window closes, and the panel opens in its place.</summary>
    public void Dock()
    {
        if (!Close())
            return;

        Windows.Open(HudWindows.Inventory);
    }

    /// <summary>
    ///     X of the window, or the Inventory panel opened: the window closes and is remembered closed. False when it was
    ///     not open.
    /// </summary>
    public bool Close()
    {
        if (!Window.Visible)
            return false;

        Window.Visible = false;
        WindowHidden?.Invoke();
        RemembersOpen = false;
        SettingsChanged?.Invoke();

        return true;
    }

    /// <summary>
    ///     At the start: the window opens when the settings have it open and the panel is closed. It raises no
    ///     <see cref="WindowShown" />, because the new HUD may not show yet.
    /// </summary>
    public void Restore()
    {
        if (RemembersOpen && !Window.Visible && !Windows.PanelFor(HudWindows.Inventory).Visible)
            Show(raiseShown: false);
    }

    /// <summary>The place of a window of <paramref name="size" />: the saved place, else the centre of the world area.</summary>
    public static Point PlaceFor((int X, int Y)? saved, Point size)
        => saved is { } place
            ? new Point(place.X, place.Y)
            : new Point(MainHudLayout.World.Center.X - size.X / 2, MainHudLayout.World.Center.Y - size.Y / 2);

    private void Show(bool raiseShown = true)
    {
        Window.MoveTo(PlaceFor(Place, new Point(Window.Width, Window.Height)));
        Window.Visible = true;

        if (raiseShown)
            WindowShown?.Invoke();
    }
}
