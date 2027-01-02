#region
using Brigid.Controls.Components;
using Brigid.Extensions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     A primitive, asset-free selectable tab: a centered label in a framed box that shows a highlighted fill, border and
///     text when <see cref="IsSelected" />. <see cref="TabStrip" /> uses it, and so do the class filters of
///     <c>WorldListControl</c> and the categories of <c>BankShopPanel</c>, so tab columns look the same on every
///     from-scratch panel. It has no hover look. The <see cref="Hovered" /> and <see cref="Unhovered" /> events let a
///     host show a tooltip, for example the bank and shop category name. A tab can show an icon in place of its text
///     (<see cref="IconRole" />).
///     <para>
///         A themed tab draws the <see cref="ThemeRoles.TabNormal" /> or <see cref="ThemeRoles.TabSelected" /> part, its
///         text in <see cref="ThemeRoles.Text" /> or <see cref="ThemeRoles.TextSelected" />. With no part, it draws the flat
///         <see cref="DialogPalette" /> box, its idle border in <see cref="ThemeRoles.Border" /> and its selected border in
///         <see cref="ThemeRoles.TextSelected" />.
///     </para>
/// </summary>
public sealed class SelectableTab : UIPanel
{
    //2px horizontal inset keeps a long label (set through SetText) off the 1px border
    private const int LABEL_INSET = 2;
    private const int ICON_INSET = 3;

    private readonly UILabel Label;
    private readonly RoleIcon Icon;

    public event ClickedHandler? Clicked;

    /// <summary>The same left click as <see cref="Clicked" />, with its event, for a host that reads the modifier keys.</summary>
    public event Action<MouseEvent>? ClickedWith;

    /// <summary>
    ///     Raised on a right click at a screen point, so that a host can open a menu for the tab there. With no handler, a
    ///     right click does nothing.
    /// </summary>
    public event Action<int, int>? RightClicked;
    public event Action? Hovered;
    public event Action? Unhovered;

    /// <summary>
    ///     True when the tab has news that its host wants the player to see, for example a chat tab with a message that
    ///     came while another tab was selected: the label of a tab that is not selected shows in
    ///     <see cref="ThemeRoles.TextTitle" />.
    /// </summary>
    public bool IsMarked
    {
        get;
        set
        {
            field = value;
            RefreshVisual();
        }
    }

    /// <summary>The icon role that the tab shows at its centre, or null for none. A tab with an icon has no text.</summary>
    public string? IconRole
    {
        get => Icon.Role;
        set => Icon.Role = value;
    }

    public bool IsSelected
    {
        get;
        set
        {
            field = value;
            RefreshVisual();
        }
    }

    /// <param name="text">The label.</param>
    /// <param name="width">The width of the box.</param>
    /// <param name="tier">The height of the box and the size of the label.</param>
    public SelectableTab(string text, int width, ButtonTier tier)
        : this(text, width, tier.Height, tier.TextSize) { }

    /// <summary>A tab with a height that is not a tier, for the icon tabs of the retail layouts only.</summary>
    internal static SelectableTab WithFreeHeight(string name, string text, int width, int height)
        => new(text, width, height, TextSize.Normal) { Name = name };

    private SelectableTab(string text, int width, int height, TextSize textSize)
    {
        Width = width;
        Height = height;
        BackgroundColor = DialogPalette.TabIdleFill;
        BorderColor = DialogPalette.FrameBorder;

        Label = new UILabel
        {
            Name = "label",
            X = LABEL_INSET,
            Y = 0,
            Width = width - 2 * LABEL_INSET,
            Height = height,
            Text = text,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            CentersCapitals = true,
            FontStyle = FontStyle.Button,
            FitMargin = 0,
            ShrinkToFit = false,
            TextSize = textSize,
            IsHitTestVisible = false
        };

        AddChild(Label);

        Icon = new RoleIcon { Name = "icon" };
        AddChild(Icon);
        PlaceIcon();
        RefreshVisual();
    }

    public void SetText(string text) => Label.Text = text;

    /// <summary>The width of <paramref name="text" /> at the size and spacing that the tab draws its label.</summary>
    internal int MeasureLabel(string text) => Label.MeasureText(text);

    /// <summary>The colour that the label draws, for the tests.</summary>
    internal Color LabelColorForTests
    {
        get
        {
            Label.ApplyForegroundRole();

            return Label.DrawnForegroundColor;
        }
    }

    //the label fills the tab, also when a host sizes the tab to its text after it is made
    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);

        Label.Width = bounds.Width - 2 * LABEL_INSET;
        Label.Height = bounds.Height;
        PlaceIcon();
    }

    private void PlaceIcon()
    {
        var size = Math.Max(0, Math.Min(Width, Height) - 2 * ICON_INSET);
        Icon.SetBounds(new Rectangle(0, 0, Width, Height).Center(size, size));
    }

    //the flat border is part of the look: the outline when idle, the selection accent when selected
    protected internal override Color? DrawnBorderColor
        => BorderColor is null ? null
            : IsSelected ? ThemeColor(ThemeRoles.TextSelected)
            : ThemeColor(ThemeRoles.Border);

    /// <summary>The theme part of the face now. Internal for the tests.</summary>
    internal string FaceRole
        => !Enabled && ButtonLook.FadesDisabled(this) ? ThemeRoles.ButtonDisabled
            : IsSelected ? ThemeRoles.TabSelected : ThemeRoles.TabNormal;

    //a selected tab with no tab.selected part uses tab.normal; with no theme the tab keeps its flat look
    protected override void DrawChrome(SpriteBatch spriteBatch, Rectangle bounds)
    {
        if (TryDrawThemePart(spriteBatch, FaceRole, bounds, ThemeRoles.TabNormal))
            return;

        base.DrawChrome(spriteBatch, bounds);
    }

    /// <summary>Enables or greys out the tab: a disabled tab takes no click and shows its label in the disabled colour.</summary>
    public void SetEnabled(bool enabled)
    {
        if (Enabled == enabled)
            return;

        Enabled = enabled;
        RefreshVisual();
    }

    /// <summary>The colour role of the label now. Internal for the tests.</summary>
    internal string LabelRole { get; private set; } = ThemeRoles.Text;

    private void RefreshVisual()
    {
        BackgroundColor = IsSelected ? DialogPalette.TabSelectedFill : DialogPalette.TabIdleFill;
        //the label takes the theme colour at draw time, because the tab takes the theme from its parent. A disabled tab
        //is grey before all, and a selected tab shows no mark
        LabelRole = !Enabled ? ThemeRoles.TextDisabled
            : IsSelected ? ThemeRoles.TextSelected
            : IsMarked ? ThemeRoles.TextTitle
            : ThemeRoles.Text;
        Label.SetForegroundRole(LabelRole);
        Label.OnButton = Icon.OnButton = ButtonFaceStates.Of(Enabled, IsSelected, hovered: false);
    }

    public override void OnMouseEnter() => Hovered?.Invoke();

    public override void OnMouseLeave() => Unhovered?.Invoke();

    public override void OnClick(ClickEvent e)
    {
        if ((e.Button == MouseButton.Right) && RightClicked is { } rightClicked)
        {
            rightClicked(e.ScreenX, e.ScreenY);
            e.Handled = true;

            return;
        }

        if (e.Button != MouseButton.Left)
            return;

        Clicked?.Invoke();
        ClickedWith?.Invoke(e);
        e.Handled = true;
    }
}
