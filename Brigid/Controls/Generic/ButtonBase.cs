#region
using Brigid.Controls.Components;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     The base of the primitive buttons (<see cref="TextButton" />, <see cref="IconButton" />): the hover and the pressed
///     state from the mouse, and the button part of the theme for the state. The order of the states is disabled, then
///     pressed, then hover; a state that the theme leaves out uses <see cref="ThemeRoles.ButtonNormal" />, and with no theme
///     the button keeps its flat look. A subclass handles the click. A button with <see cref="TooltipLines" /> shows them
///     through the first <see cref="ITooltipHost" /> above it while the pointer is on it; a press hides them, because the
///     click acts.
/// </summary>
public abstract class ButtonBase : UIPanel
{
    //the mouse is over the button
    private bool PointerOver;

    /// <summary>True while the mouse is over the button, or while it has the keyboard focus: both show the hover look.</summary>
    protected bool Hovered => PointerOver || HasKeyFocus;

    /// <summary>True while the button has the keyboard focus of its <see cref="ButtonFocus" />.</summary>
    public bool HasKeyFocus { get; private set; }

    /// <summary>True while the left button is down on the button.</summary>
    protected bool Pressed { get; private set; }

    /// <summary>True when the button shows the pressed look: by default while it is pressed.</summary>
    protected virtual bool ShowsPressed => Pressed;

    /// <summary>True for a button that takes every mouse press, so that no press goes on to the world under it.</summary>
    protected virtual bool TakesEveryPress => false;

    private string StateRole
        => !Enabled ? ThemeRoles.ButtonDisabled
            : ShowsPressed ? ThemeRoles.ButtonPressed
            : Hovered ? ThemeRoles.ButtonHover : ThemeRoles.ButtonNormal;

    /// <summary>A left click on the button while it is enabled, or a call of <see cref="PerformClick" />.</summary>
    public event ClickedHandler? Clicked;

    /// <summary>Raises <see cref="Clicked" /> as a left click does. A disabled button does nothing.</summary>
    public void PerformClick()
    {
        if (Enabled)
            Clicked?.Invoke();
    }

    /// <summary>
    ///     Gives the keyboard focus to the button or takes it away. The button shows it with the hover look and a border in
    ///     the colour of selected text, so it differs from a button under the pointer, and shows its tooltip.
    /// </summary>
    internal void SetKeyFocus(bool value)
    {
        if (HasKeyFocus == value)
            return;

        HasKeyFocus = value;
        OnStateChanged();

        if (value)
            ShowTooltip();
        else if (!PointerOver)
            HideTooltip();
    }

    /// <summary>Clicks the button from the keyboard. The tooltip goes, as at a press of the mouse.</summary>
    internal void PressByKey()
    {
        HideTooltip();
        PerformClick();
    }

    /// <summary>Enables or disables the button. A subclass whose look does not follow <see cref="UIElement.Enabled" /> at its draw refreshes it here.</summary>
    public virtual void SetEnabled(bool value) => Enabled = value;

    /// <summary>The hover or the pressed state changed.</summary>
    protected virtual void OnStateChanged() { }

    /// <summary>
    ///     The tooltip of the button, read while it shows (so a line that names a key follows a rebinding), or null for none.
    ///     <see cref="ButtonTooltip.Text(string)" /> makes a one-line tooltip. A host shows it; a button with no host above it
    ///     shows none.
    /// </summary>
    public Func<IReadOnlyList<TooltipLine>>? TooltipLines { get; set; }

    //the host that shows the tooltip of this button: the one found at the enter, so a button that leaves the tree while it
    //is hovered still hides its tooltip
    private ITooltipHost? ShownBy;

    /// <summary>Shows the tooltip of the button: the host calls it when the tooltip of the focused button can come back.</summary>
    internal void ShowTooltip()
    {
        if (TooltipLines is not { } lines)
            return;

        ShownBy = ITooltipHost.Above(this);
        ShownBy?.ShowTooltip(this, lines);
    }

    private void HideTooltip()
    {
        ShownBy?.HideTooltip(this);
        ShownBy = null;
    }

    protected override void DrawChrome(SpriteBatch spriteBatch, Rectangle bounds)
    {
        if (!TryDrawThemePart(spriteBatch, StateRole, bounds, ThemeRoles.ButtonNormal))
            base.DrawChrome(spriteBatch, bounds);

        if (HasKeyFocus && Enabled)
            DrawBorderClipped(spriteBatch, bounds, ThemeColor(ThemeRoles.TextSelected));
    }

    /// <summary>
    ///     Shows the hover or the pressed look with no mouse, for the primitive gallery. The button then takes no mouse
    ///     input, so that the mouse does not set the state again.
    /// </summary>
    internal void ShowState(bool hovered, bool pressed)
    {
        IsHitTestVisible = false;
        PointerOver = hovered;
        Pressed = pressed;
        OnStateChanged();
    }

    public override void OnMouseEnter()
    {
        PointerOver = true;
        OnStateChanged();

        ShowTooltip();
    }

    public override void OnMouseLeave()
    {
        PointerOver = false;
        Pressed = false;
        OnStateChanged();

        //the focus still shows, and an icon has no other name
        if (!HasKeyFocus)
            HideTooltip();
    }

    public override void OnMouseDown(MouseDownEvent e)
    {
        if (e.Button != MouseButton.Left)
        {
            if (TakesEveryPress)
                e.Handled = true;

            return;
        }

        Pressed = true;
        OnStateChanged();
        e.Handled = true;

        //the click acts: it can open a window over the button or close the panel under the pointer
        HideTooltip();
    }

    public override void OnMouseUp(MouseUpEvent e)
    {
        if (e.Button != MouseButton.Left)
            return;

        Pressed = false;
        OnStateChanged();
    }
}
