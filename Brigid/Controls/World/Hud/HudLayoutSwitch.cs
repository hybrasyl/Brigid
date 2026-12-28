#region
using Brigid.Definitions;
#endregion

namespace Brigid.Controls.World.Hud;

/// <summary>
///     The rules of the HUD layouts (BRIG-156 D-E9, D-E13). On a retail server the world opens on the layout that the player
///     used last, and Shift+/ steps New, Regular, Mini and New. On every other server only New shows, also with a saved
///     retail layout. <c>MainHudControl.Layout</c> holds the layout that shows.
/// </summary>
internal static class HudLayoutSwitch
{
    /// <summary>The layout that the world opens on.</summary>
    public static HudLayout Start(bool retail, HudLayout saved) => retail ? saved : HudLayout.New;

    /// <summary>The layout after <paramref name="layout" />.</summary>
    public static HudLayout Next(bool retail, HudLayout layout)
        => (retail, layout) switch
        {
            (true, HudLayout.New)     => HudLayout.Regular,
            (true, HudLayout.Regular) => HudLayout.Mini,
            _                         => HudLayout.New
        };
}
