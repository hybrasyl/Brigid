#region
using Brigid.Controls.Components;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     A primitive, asset-free text button: a filled/bordered box with a centered label and hover / pressed / disabled
///     states. Shared by the from-scratch panels (<see cref="World.Popups.Dialog.BankShopPanel" />,
///     <see cref="World.Popups.WorldList.WorldListControl" />) so the pager / OK / Close affordances read identically
///     across the modernized dialog surfaces.
/// </summary>
public sealed class TextButton : ButtonBase
{
    private static readonly Color IdleFill = DialogPalette.ButtonIdleFill;
    private static readonly Color HoverFill = DialogPalette.ButtonHoverFill;
    private static readonly Color PressFill = DialogPalette.ButtonPressFill;

    private readonly UILabel Label;

    //when non-Regular (e.g. FontStyle.Icon for the ↺ reset glyph), the label is drawn by this control through the
    //styled TextRenderer path instead of the plain UILabel, so the glyph resolves to the symbol face. See Draw.
    private readonly FontStyle LabelStyle;

    //optional accent for the label (e.g. a conflict warning); null = the default white/disabled behavior.
    private Color? TextColorOverride;

    public event ClickedHandler? Clicked;

    /// <summary>
    ///     A right click, for a host that gives the button a second action. With no handler, a right click does nothing. A
    ///     disabled button takes the right click with no action.
    /// </summary>
    public event ClickedHandler? RightClicked;

    public TextButton(string text, int width, int height, FontStyle labelStyle = FontStyle.Regular)
    {
        Width = width;
        Height = height;
        BorderColor = DialogPalette.FrameBorder;
        LabelStyle = labelStyle;

        Label = new UILabel
        {
            X = 0,
            Y = 0,
            Width = width,
            Height = height,
            Text = text,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            ForegroundColor = LegendColors.White,
            ShrinkToFit = false,
            IsHitTestVisible = false,
            //a styled label is drawn by this control instead (the plain label can't select the symbol face)
            Visible = labelStyle == FontStyle.Regular
        };

        AddChild(Label);
        RefreshVisual();
    }

    public override void Draw(SpriteBatch spriteBatch)
    {
        //the theme can come from a parent, which can change after construction, so the colours are resolved per draw
        RefreshVisual();

        base.Draw(spriteBatch);

        if (LabelStyle == FontStyle.Regular)
            return;

        var text = Label.Text;

        if (string.IsNullOrEmpty(text))
            return;

        //centre the styled glyph in the button using the styled width; band-centred vertically like a normal label.
        //clip to this element's ClipRect (refreshed by base.Draw) so a partially-scrolled row trims the glyph.
        //the label is hidden, so it does not apply its colour role itself
        Label.ApplyForegroundRole();
        var color = Label.DrawnForegroundColor;
        var textWidth = TextRenderer.MeasureWidth(text, LabelStyle);
        var x = ScreenX + (Width - textWidth) / 2;
        var y = ScreenY + TextDrop + (Height - TextRenderer.CHAR_HEIGHT) / 2;

        FontEngine.Instance.DrawLine(spriteBatch, text, new Vector2(x, y), color, ClipRect, style: LabelStyle);
    }

    /// <summary>Places the button; the text keeps the whole button, so a wider button shows a longer text.</summary>
    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);
        PlaceLabel();
    }

    /// <summary>
    ///     Pixels that the text draws lower than the centre of the button. A small button whose text is one glyph uses it: the
    ///     text cell centres the ink of letters with descenders, so a glyph that is high in its face (a caret) touches the top
    ///     border.
    /// </summary>
    public int TextDrop
    {
        get;
        set
        {
            field = value;
            PlaceLabel();
        }
    }

    //the label has the button's size, moved down by the drop; the button's clip trims the part under its bottom
    private void PlaceLabel()
    {
        Label.Y = TextDrop;
        Label.Width = Width;
        Label.Height = Height;
    }

    //the flat border is part of the look: the outline, or the divider colour while disabled
    protected internal override Color? DrawnBorderColor
        => BorderColor is null ? null : Enabled ? ThemeColor(ThemeRoles.Border) : ThemeColor(ThemeRoles.Divider);

    //Enabled has no change hook on UIElement, so callers flip state through here to refresh the visual
    public void SetEnabled(bool value)
    {
        Enabled = value;
        RefreshVisual();
    }

    public void SetText(string text) => Label.Text = text;

    /// <summary>The text of the button.</summary>
    public string Text => Label.Text;

    /// <summary>
    ///     Shows the text in the disabled text colour while the button stays enabled: a disabled button gets no hover, so
    ///     it shows no tooltip, and a dimmed button keeps its tooltip to say why a click does nothing.
    /// </summary>
    public void SetDimmed(bool dimmed)
    {
        Dimmed = dimmed;
        RefreshVisual();
    }

    /// <summary>True while the text shows in the disabled text colour (<see cref="SetDimmed" />).</summary>
    public bool Dimmed { get; private set; }

    /// <summary>Tints the label (null restores the default white / disabled-grey behavior).</summary>
    public void SetTextColor(Color? color)
    {
        TextColorOverride = color;
        RefreshVisual();
    }

    private void RefreshVisual()
    {
        BackgroundColor = Enabled ? Pressed ? PressFill : Hovered ? HoverFill : IdleFill : IdleFill;
        if (!Enabled || Dimmed)
            Label.SetForegroundRole(ThemeRoles.TextDisabled);
        else if (TextColorOverride is { } overrideColor)
            Label.ForegroundColor = overrideColor;
        else
            Label.SetForegroundRole(ThemeRoles.Text);
    }

    protected override void OnStateChanged() => RefreshVisual();

    public override void OnClick(ClickEvent e)
    {
        if (e.Button == MouseButton.Right)
        {
            if (RightClicked is null)
                return;

            if (Enabled)
                RightClicked.Invoke();

            e.Handled = true;

            return;
        }

        if (e.Button != MouseButton.Left)
            return;

        PerformClick();
        e.Handled = true;
    }

    /// <summary>Raises <see cref="Clicked" /> as a left click does. A disabled button does nothing.</summary>
    public void PerformClick()
    {
        if (Enabled)
            Clicked?.Invoke();
    }
}
