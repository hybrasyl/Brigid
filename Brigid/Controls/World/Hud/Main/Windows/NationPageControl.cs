#region
using Brigid.Controls.Components;
using Brigid.Rendering;
using Brigid.ViewModel;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     The Nation tab of the Community window (BRIG-221): the emblem and the name of the player's nation, from
///     <see cref="SelfProfile" />. On a Hybrasyl server it also has the rows Standing and Home Inn, which are empty until the
///     server sends them (HS-1750, HS-1749); a retail server has neither. The area below is kept for later content.
/// </summary>
internal sealed class NationPageControl : UIPanel
{
    private readonly SelfProfile Profile;
    private readonly Func<byte, Texture2D?> BadgeOf;
    private readonly HudBox EmblemBox;
    private readonly UIImage Emblem;
    private readonly UILabel NationName;
    private readonly (UILabel Label, HudBox Value)[] Rows;

    /// <param name="profile">The player's own profile.</param>
    /// <param name="hybrasyl">True on a Hybrasyl server, which has the Standing and Home Inn rows.</param>
    /// <param name="badgeOf">The badge of a nation id, or null when no art has it; the default reads the UI renderer.</param>
    public NationPageControl(SelfProfile profile, bool hybrasyl, Func<byte, Texture2D?>? badgeOf = null)
    {
        Name = "nation";
        IsPassThrough = true;
        Profile = profile;
        BadgeOf = badgeOf ?? (id => UiRenderer.Instance?.GetNationBadge(id));

        EmblemBox = new HudBox("emblem_box", Rectangle.Empty);
        AddChild(EmblemBox);
        Emblem = new UIImage { Name = "emblem", ScaleToFit = true, IsHitTestVisible = false };
        EmblemBox.AddChild(Emblem);

        NationName = HudText.Label("nation_name", ThemeRoles.TextTitle);
        AddChild(NationName);

        Rows = hybrasyl ? [AddRow("standing", "Standing"), AddRow("home_inn", "Home Inn")] : [];

        Profile.Changed += ShowNation;
        ShowNation();
    }

    internal string NameShown => NationName.Text;

    internal UIImage EmblemImage => Emblem;

    /// <summary>Places the parts at the rectangles of <paramref name="layout" />.</summary>
    public void Place(NationLayout layout)
    {
        EmblemBox.SetBounds(layout.Emblem);
        Emblem.SetBounds(new Rectangle(1, 1, layout.Emblem.Width - 2, layout.Emblem.Height - 2));
        NationName.SetBounds(layout.Name);

        for (var i = 0; i < Rows.Length; i++)
        {
            var down = new Point(0, i * MainHudLayout.NATION_ROW);
            Rows[i].Label.SetBounds(new Rectangle(layout.Label.Location + down, layout.Label.Size));
            Rows[i].Value.SetBounds(new Rectangle(layout.Value.Location + down, layout.Value.Size));
        }
    }

    //the page asks for its badge at each update while it shows, so a pack image that could not be read shows later
    public override void Update(GameTime gameTime)
    {
        Emblem.Texture = BadgeOf(Profile.NationId);
        base.Update(gameTime);
    }

    public override void Dispose()
    {
        Profile.Changed -= ShowNation;
        base.Dispose();
    }

    private (UILabel Label, HudBox Value) AddRow(string name, string text)
    {
        var label = HudText.Label($"{name}_label", ThemeRoles.Text);
        label.Text = text;
        AddChild(label);

        var value = new HudBox(name, Rectangle.Empty);
        AddChild(value);

        return (label, value);
    }

    private void ShowNation() => NationName.Text = Profile.NationName;
}
