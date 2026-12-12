#region
using Brigid.Controls.Components;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     A primitive button that shows an icon role (<see cref="RoleIcon" />) on the button parts of the theme, else on the
///     flat button look of <see cref="TextButton" />. A selected button (its window is open) shows the pressed part, and a
///     disabled button dims its icon. It
///     raises a left click and a right click, and shows its <see cref="ButtonBase.TooltipLines" /> through its host. It
///     takes every press and every click, so none goes on to the world under it.
/// </summary>
public sealed class IconButton : ButtonBase
{
    //the space between the edge of the button and its icon
    private const int ICON_INSET = 2;

    private readonly RoleIcon Icon;

    public IconButton(string role, Rectangle bounds)
    {
        BorderColor = DialogPalette.FrameBorder;

        Icon = new RoleIcon { Name = "icon", Role = role };
        AddChild(Icon);
        SetBounds(bounds);
    }

    //the icon follows the bounds, so a button that a layout places after its construction shows its icon
    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);
        Icon.SetBounds(new Rectangle(ICON_INSET, ICON_INSET, Math.Max(0, bounds.Width - 2 * ICON_INSET), Math.Max(0, bounds.Height - 2 * ICON_INSET)));
    }

    /// <summary>The icon role that the button shows.</summary>
    public string? Role
    {
        get => Icon.Role;
        set => Icon.Role = value;
    }

    /// <summary>True while the window of the button is open: the button shows the pressed look.</summary>
    public bool IsSelected { get; set; }

    /// <summary>
    ///     True while the window of the button has news (unread mail on the Mail button, BRIG-155): the border shows in yellow,
    ///     the colour of an unread post. The colour carries meaning, so it stays literal.
    /// </summary>
    public bool IsMarked { get; set; }

    public event Action? Clicked;
    public event Action? RightClicked;

    protected override bool ShowsPressed => Enabled && (IsSelected || Pressed);

    protected override bool TakesEveryPress => true;

    protected internal override Color? DrawnBackgroundColor
        => ShowsPressed ? DialogPalette.ButtonPressFill
            : Enabled && Hovered ? DialogPalette.ButtonHoverFill : DialogPalette.ButtonIdleFill;

    //the flat border is part of the look: the outline, or the divider colour while disabled
    protected internal override Color? DrawnBorderColor
        => IsMarked ? DialogPalette.Unread : Enabled ? ThemeColor(ThemeRoles.Border) : ThemeColor(ThemeRoles.Divider);

    //the mark carries meaning, so it shows on the theme's button art too: the yellow border over the part
    protected override void DrawChrome(SpriteBatch spriteBatch, Rectangle bounds)
    {
        base.DrawChrome(spriteBatch, bounds);

        if (IsMarked && IsThemed)
            DrawBorderClipped(spriteBatch, bounds, DialogPalette.Unread);
    }

    //a disabled button dims its icon, as a disabled text button greys its text: the art alone is white in both states
    public override void Draw(SpriteBatch spriteBatch)
    {
        Icon.Tint = IconTint;
        base.Draw(spriteBatch);
    }

    /// <summary>The tint of the icon: none while enabled, the disabled text colour while disabled.</summary>
    internal Color? IconTint => Enabled ? null : ThemeColor(ThemeRoles.TextDisabled);

    public override void OnClick(ClickEvent e)
    {
        e.Handled = true;

        if (!Enabled)
            return;

        if (e.Button == MouseButton.Left)
            Clicked?.Invoke();
        else if (e.Button == MouseButton.Right)
            RightClicked?.Invoke();
    }
}
