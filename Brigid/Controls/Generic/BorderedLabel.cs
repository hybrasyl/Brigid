#region
using Brigid.Controls.Components;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     A label in a button box: the look of a <see cref="TextButton" />, with no click of its own. It is a label, not a
///     panel, so a click on it goes on to its parent: the dispatcher ends a click at the first panel that it reaches. A list
///     whose rows select and pick (the options of the Dialogue window) uses it for its rows. It draws the theme's button
///     part for its state (<see cref="ThemeRoles.ButtonNormal" />, hover, pressed for <see cref="Selected" />, disabled),
///     else the flat button fill and a 1 px border.
/// </summary>
public class BorderedLabel : UILabel
{
    private const int TEXT_INSET = 4;

    private bool PartDrawn;

    /// <param name="tier">The height of the box and the size of the text.</param>
    public BorderedLabel(ButtonTier tier)
    {
        Height = tier.Height;
        TextSize = tier.TextSize;
        PaddingLeft = TEXT_INSET;
        PaddingRight = TEXT_INSET;
        PaddingTop = 0;
        PaddingBottom = 0;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Center;
        CentersCapitals = true;
        SetForegroundRole(ThemeRoles.Text);
    }

    /// <summary>True while the pointer is on the label.</summary>
    public bool Hovered { get; private set; }

    /// <summary>True when the label shows the pressed look: the host's selection.</summary>
    public bool Selected { get; set; }

    /// <summary>
    ///     True while the keys of the host act on the label: the hover look and a border in the colour of selected text, as a
    ///     button with the keyboard focus (<see cref="ButtonBase.HasKeyFocus" />).
    /// </summary>
    public bool HasKeyFocus { get; set; }

    private bool ShowsHoverLook => Hovered || HasKeyFocus;

    //the state, in the order of the button parts: disabled, then pressed, then hover
    internal string StateRole
        => !Enabled ? ThemeRoles.ButtonDisabled
            : Selected ? ThemeRoles.ButtonPressed
            : ShowsHoverLook ? ThemeRoles.ButtonHover : ThemeRoles.ButtonNormal;

    //the flat look of the state; a drawn theme part replaces it
    protected internal override Color? DrawnBackgroundColor
        => PartDrawn ? null : DialogPalette.ButtonFill(Enabled && Selected, Enabled && ShowsHoverLook);

    protected internal override Color? DrawnBorderColor
        => HasKeyFocus && Enabled ? ThemeColor(ThemeRoles.TextSelected)
            : PartDrawn ? null
            : Enabled ? ThemeColor(ThemeRoles.Border) : ThemeColor(ThemeRoles.Divider);

    /// <summary>Enables or disables the label; a disabled label shows the disabled text and part.</summary>
    public void SetEnabled(bool value)
    {
        Enabled = value;
        SetForegroundRole(value ? ThemeRoles.Text : ThemeRoles.TextDisabled);
    }

    public override void Draw(SpriteBatch spriteBatch)
    {
        if (!Visible)
            return;

        //the clip that the part draws in is the one that this frame's draw uses
        UpdateClipRect();
        PartDrawn = TryDrawThemePart(spriteBatch, StateRole, new Rectangle(ScreenX, ScreenY, Width, Height), ThemeRoles.ButtonNormal);

        base.Draw(spriteBatch);
    }

    public override void OnMouseEnter()
    {
        base.OnMouseEnter();
        Hovered = true;
    }

    public override void OnMouseLeave()
    {
        base.OnMouseLeave();
        Hovered = false;
    }

    public override void ResetInteractionState()
    {
        Hovered = false;
        base.ResetInteractionState();
    }
}
