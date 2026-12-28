#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>
///     A meter of the bottom area of the new HUD (BRIG-148): the health, mana or experience bar. It is a
///     <see cref="ProgressBarControl" /> with the track and fill roles of its meter, a literal flat fill colour (the colour
///     carries meaning), and an optional label at the left and value at the right. Its flat track is
///     <see cref="DialogPalette.MeterTrack" />, with a border in the <see cref="ThemeRoles.Divider" /> colour. A meter does
///     not take the mouse, unless its owner sets <see cref="UIElement.IsHitTestVisible" /> for a tooltip.
/// </summary>
internal sealed class HudMeter : ProgressBarControl
{
    private readonly UILabel LabelText;
    private readonly UILabel ValueText;

    public HudMeter(string name, Rectangle bounds, string trackRole, string fillRole, Color flatFill)
        : base(trackRole, fillRole, flatFill, DialogPalette.MeterTrack, ThemeRoles.Divider)
    {
        Name = name;

        LabelText = AddText("label", HorizontalAlignment.Left);
        ValueText = AddText("value", HorizontalAlignment.Right);
        SetBounds(bounds);
    }

    //the texts fill the meter: a group frame makes its meter with no size and sizes it later
    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);
        LabelText.SetBounds(new Rectangle(0, 0, Width, Height));
        ValueText.SetBounds(new Rectangle(0, 0, Width, Height));
    }

    /// <summary>The text at the left of the meter.</summary>
    public string Label
    {
        get => LabelText.Text;
        set => LabelText.Text = value;
    }

    /// <summary>The text at the right of the meter.</summary>
    public string Value
    {
        get => ValueText.Text;
        set => ValueText.Text = value;
    }

    /// <summary>The mouse came over the meter, while it takes the mouse.</summary>
    public event Action<HudMeter>? Entered;

    /// <summary>The mouse left the meter.</summary>
    public event Action? Left;

    public override void OnMouseEnter() => Entered?.Invoke(this);

    public override void OnMouseLeave() => Left?.Invoke();

    /// <summary>Sets the fill to <paramref name="current" /> of <paramref name="max" />; a maximum of 0 gives an empty meter.</summary>
    public void SetFill(uint current, uint max) => SetFill(FractionOf(current, max));

    /// <summary><paramref name="current" /> of <paramref name="max" />, clamped to 0 to 1; 0 for a maximum of 0.</summary>
    internal static float FractionOf(uint current, uint max) => max == 0 ? 0 : Math.Min(1f, (float)((double)current / max));

    private UILabel AddText(string name, HorizontalAlignment alignment)
    {
        var label = new UILabel
        {
            Name = name,
            HorizontalAlignment = alignment,
            VerticalAlignment = VerticalAlignment.Center,
            CentersCapitals = true,
            PaddingLeft = 4,
            PaddingRight = 4,
            IsHitTestVisible = false
        };

        label.SetForegroundRole(ThemeRoles.Text);
        AddChild(label);

        return label;
    }
}
