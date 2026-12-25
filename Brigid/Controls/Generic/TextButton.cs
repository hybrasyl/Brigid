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
    private readonly UILabel Label;

    //optional accent for the label (e.g. a conflict warning); null = the default white/disabled behavior.
    private Color? TextColorOverride;

    /// <summary>
    ///     A right click, for a host that gives the button a second action. With no handler, a right click does nothing. A
    ///     disabled button takes the right click with no action.
    /// </summary>
    public event ClickedHandler? RightClicked;

    /// <param name="text">The label.</param>
    /// <param name="width">The width of the box.</param>
    /// <param name="tier">The height of the box and the size of the label.</param>
    public TextButton(string text, int width, ButtonTier tier)
        : this(text, width, tier.Height, tier.TextSize) { }

    /// <summary>
    ///     A button with a height that is not a tier, for the tabs of the Options modal that still have the retail layout. A
    ///     new button takes a <see cref="ButtonTier" />.
    /// </summary>
    internal static TextButton WithFreeHeight(string text, int width, int height) => new(text, width, height, TextSize.Normal);

    private TextButton(string text, int width, int height, TextSize textSize)
    {
        Width = width;
        Height = height;
        BorderColor = DialogPalette.FrameBorder;

        Label = new UILabel
        {
            Text = text,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            CentersCapitals = true,
            ForegroundColor = LegendColors.White,
            ShrinkToFit = false,
            TextSize = textSize,
            IsHitTestVisible = false
        };

        PlaceLabel();
        AddChild(Label);
        RefreshVisual();
    }

    public override void Draw(SpriteBatch spriteBatch)
    {
        //the theme can come from a parent, which can change after construction, so the colours are resolved per draw
        RefreshVisual();

        base.Draw(spriteBatch);
    }

    /// <summary>Places the button; the text keeps the whole button, so a wider button shows a longer text.</summary>
    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);
        PlaceLabel();
    }

    /// <summary>
    ///     Pixels that the text draws lower than its place. A caret in a Small button uses it: the caret is higher than the
    ///     capitals in some faces, so it touches the top border.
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
    public override void SetEnabled(bool value)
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
        BackgroundColor = DialogPalette.ButtonFill(Enabled && Pressed, Enabled && Hovered);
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
}
