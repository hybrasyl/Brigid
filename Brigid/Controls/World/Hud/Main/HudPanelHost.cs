#region
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>The sizes of a window of the new HUD (BRIG-127 D30, D45).</summary>
internal enum HudPanelSize
{
    /// <summary>Half of the world area: <see cref="MainHudLayout.CompactLeft" /> or <see cref="MainHudLayout.CompactRight" />.</summary>
    Compact,

    /// <summary>The world area: <see cref="MainHudLayout.LargePanel" />.</summary>
    Large,

    /// <summary>
    ///     A large panel with a maximize (D45, the (H) kind): it opens at <see cref="MainHudLayout.LargePanel" />, and its
    ///     maximize button changes it to the full screen (<see cref="MainHudLayout.Screen" />), over the bars and the window
    ///     row of the HUD, and back. The floating windows, the toasts and the tooltip of the HUD stay above it.
    /// </summary>
    LargeMaximizable
}

/// <summary>
///     Which window panels of the new HUD are open, and where (BRIG-127 D30). One open compact panel is on the right; a
///     second opens on the left; a third takes the place of the left one. A large panel closes the compact panels, and a
///     compact panel closes the large panel. When the right panel closes, the left panel moves to the right.
///     <see cref="SwapSides" /> changes the sides of the compact panels (BRIG-150); after a swap of one panel to the left,
///     the next compact panel opens on the right. A (H) panel takes the place of the large panel; it opens at its size, and
///     <see cref="ToggleMaximized" /> changes it to the full screen and back.
/// </summary>
internal sealed class HudPanelHost
{
    public string? Left { get; private set; }
    public string? Right { get; private set; }
    public string? Large { get; private set; }

    /// <summary>True while the panel in the large place fills the screen.</summary>
    public bool Maximized { get; private set; }

    //true while the panel in the large place is a (H) panel, which can fill the screen
    private bool LargeCanMaximize;

    public bool IsOpen(string id) => (Left == id) || (Right == id) || (Large == id);

    /// <summary>Opens the panel of <paramref name="id" />, or closes it when it is open.</summary>
    public void Toggle(string id, HudPanelSize size)
    {
        if (IsOpen(id))
            Close(id);
        else
            Open(id, size);
    }

    /// <summary>Opens the panel of <paramref name="id" />; an open panel stays where it is.</summary>
    public void Open(string id, HudPanelSize size)
    {
        if (IsOpen(id))
            return;

        if (size is HudPanelSize.Large or HudPanelSize.LargeMaximizable)
        {
            (Left, Right) = (null, null);
            SetLarge(id, size);

            return;
        }

        SetLarge(null, size);

        if (Right is null)
            Right = id;
        else
            Left = id;
    }

    /// <summary>
    ///     Puts the left compact panel on the right and the right one on the left, or moves one open compact panel to the
    ///     other side. Returns true when a panel moved; a large panel has no sides.
    /// </summary>
    public bool SwapSides()
    {
        if ((Left ?? Right) is null)
            return false;

        (Left, Right) = (Right, Left);

        return true;
    }

    /// <summary>
    ///     Puts the panel of <paramref name="to" /> in the place of the open panel of <paramref name="from" />, which closes;
    ///     when <paramref name="from" /> is not open, opens <paramref name="to" />. The two panels are of one size.
    /// </summary>
    public void Replace(string from, string to, HudPanelSize size)
    {
        if (IsOpen(to))
            return;

        if (Large == from)
            SetLarge(to, size);
        else if (Left == from)
            Left = to;
        else if (Right == from)
            Right = to;
        else
            Open(to, size);
    }

    /// <summary>
    ///     Changes the open (H) panel of <paramref name="id" /> to the full screen, or back. Returns true when it changed; a
    ///     panel of another kind does not change.
    /// </summary>
    public bool ToggleMaximized(string id)
    {
        if ((Large != id) || !LargeCanMaximize)
            return false;

        Maximized = !Maximized;

        return true;
    }

    public void Close(string id)
    {
        if (Large == id)
            SetLarge(null, HudPanelSize.Large);
        else if (Left == id)
            Left = null;
        else if (Right == id)
            (Right, Left) = (Left, null);
    }

    /// <summary>Closes every panel. Returns true when a panel was open (Escape closes the panels first).</summary>
    public bool CloseAll()
    {
        var any = (Left ?? Right ?? Large) is not null;
        (Left, Right) = (null, null);
        SetLarge(null, HudPanelSize.Large);

        return any;
    }

    //a new panel in the large place, or none, starts at its size
    private void SetLarge(string? id, HudPanelSize size)
    {
        Large = id;
        LargeCanMaximize = (id is not null) && (size == HudPanelSize.LargeMaximizable);
        Maximized = false;
    }

    /// <summary>The place of the panel of <paramref name="id" />, or null when it is not open.</summary>
    public Rectangle? PlaceOf(string id)
        => Large == id ? Maximized ? MainHudLayout.Screen : MainHudLayout.LargePanel
            : Right == id ? MainHudLayout.CompactRight
            : Left == id ? MainHudLayout.CompactLeft : null;
}
