#region
using Brigid.Controls.Components;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>
///     The parts of the HUD that show on a retail layout only (BRIG-156 D-E10): the frame around the world and the bottom
///     area. <see cref="Place" /> puts them at the rectangles of Regular or Mini. The world screen gives each value to
///     <see cref="MainHudControl" />, which passes it on to the parts of each layout.
/// </summary>
internal sealed class RetailHudControl : UIPanel
{
    private readonly HudBarPanel TopEdge;
    private readonly HudBarPanel LeftEdge;
    private readonly HudBarPanel RightEdge;
    private readonly HudBarPanel BottomBar;

    public RetailHudControl()
    {
        Name = "retail_layout";
        Width = ChaosGame.VIRTUAL_WIDTH;
        Height = ChaosGame.VIRTUAL_HEIGHT;

        //the world area passes the mouse to the world; each surface takes it
        IsPassThrough = true;
        Visible = false;

        TopEdge = AddSurface(ThemeRoles.HudTopBar, "retail_top_edge");
        LeftEdge = AddSurface(ThemeRoles.HudSideEdge, "retail_left_edge");
        RightEdge = AddSurface(ThemeRoles.HudSideEdge, "retail_right_edge");
        BottomBar = AddSurface(ThemeRoles.HudBottomBar, "retail_bottom_bar");
    }

    private HudBarPanel AddSurface(string role, string name)
    {
        var surface = new HudBarPanel(role, Rectangle.Empty) { Name = name };
        AddChild(surface);

        return surface;
    }

    /// <summary>Puts each part at its place in <paramref name="rects" />.</summary>
    public void Place(RetailHudRects rects)
    {
        TopEdge.SetBounds(rects.TopEdge);
        LeftEdge.SetBounds(rects.LeftEdge);
        RightEdge.SetBounds(rects.RightEdge);
        BottomBar.SetBounds(rects.BottomArea);
    }
}
