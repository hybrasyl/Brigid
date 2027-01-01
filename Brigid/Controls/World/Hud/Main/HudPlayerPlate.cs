#region
using Brigid.Controls.Components;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>
///     The player plate of the new HUD (BRIG-148): a box in the <see cref="ThemeRoles.HudBox" /> part with the head of the
///     player's aisling at the left (<see cref="Rendering.AislingRenderer.RenderHead" />), and two lines: the name in the
///     title colour, and the level and the class, as "(41) - Priest". Before the class arrives (the self profile), the
///     second line shows the level only. With the thick border of a theme, the
///     second line has the tiny text size, so both lines are clear of the border. A left click raises <see cref="HudBox.Clicked" />.
/// </summary>
internal sealed class HudPlayerPlate : HudBox
{
    private readonly UIImage Icon;
    private readonly UILabel NameText;
    private readonly UILabel DetailText;
    private byte Level;
    private string ClassName = string.Empty;

    //the head that shows: the appearance with the parts that the head does not draw taken out
    private AislingAppearance? Shown;

    public HudPlayerPlate()
        : base("player_plate", MainHudLayout.PlayerPlate)
    {
        Icon = new UIImage
        {
            Name = "icon",
            IsHitTestVisible = false
        };
        Icon.SetBounds(MainHudLayout.PlateIcon);
        AddChild(Icon);

        NameText = AddLabel("name", MainHudLayout.PlateName, HorizontalAlignment.Left, ThemeRoles.TextTitle);
        DetailText = AddLabel("detail", MainHudLayout.PlateDetail, HorizontalAlignment.Left);
        PlaceLines();
    }

    /// <summary>
    ///     Places the two lines for the border of the theme that is active now. Internal for the tests; the draw calls it,
    ///     because a theme can change or read late.
    /// </summary>
    internal void PlaceLines()
    {
        var thick = TryGetThemeBorder(ThemeRoles.HudBox, out var border) && MainHudLayout.PlateBorderIsThick(border);

        NameText.SetBounds(thick ? MainHudLayout.PlateName : MainHudLayout.PlateNameFlat);
        DetailText.SetBounds(thick ? MainHudLayout.PlateDetail : MainHudLayout.PlateDetailFlat);
        DetailText.TextSize = thick ? TextSize.Tiny : TextSize.Normal;
    }

    public override void Draw(SpriteBatch spriteBatch)
    {
        PlaceLines();
        base.Draw(spriteBatch);
    }

    /// <summary>The name of the player.</summary>
    public string PlayerName => NameText.Text;

    /// <summary>The second line: the level and the class.</summary>
    public string Detail => DetailText.Text;

    /// <summary>The head of the aisling, or null while no appearance gave one.</summary>
    public Texture2D? HeadTexture => Icon.Texture;

    public void SetName(string name) => NameText.Text = name;

    public void SetLevel(byte level)
    {
        Level = level;
        ShowDetail();
    }

    public void SetClass(string className)
    {
        ClassName = className.Trim();
        ShowDetail();
    }

    /// <summary>
    ///     Shows the head of <paramref name="appearance" />, from <paramref name="render" />. The server sends the appearance
    ///     again at each map change and each weapon swap, so a head that shows already is not rendered again.
    /// </summary>
    public void ShowHead(in AislingAppearance appearance, Func<AislingAppearance, Texture2D?> render)
    {
        var head = AislingRenderer.HeadAppearance(in appearance);

        if (Shown == head)
            return;

        SetIcon(render(head));
        Shown = Icon.Texture is null ? null : head;
    }

    /// <summary>Shows no head.</summary>
    public void ClearHead()
    {
        SetIcon(null);
        Shown = null;
    }

    //the plate owns the icon
    private void SetIcon(Texture2D? icon)
    {
        if (ReferenceEquals(icon, Icon.Texture))
            return;

        Icon.Texture?.Dispose();
        Icon.Texture = icon;
    }

    /// <summary>The second line of the plate: the level in brackets, and the class after it when the class is known.</summary>
    internal static string DetailOf(byte level, string className) => className.Length == 0 ? $"({level})" : $"({level}) - {className}";

    private void ShowDetail() => DetailText.Text = DetailOf(Level, ClassName);
}
