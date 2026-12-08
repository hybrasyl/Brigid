#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Rendering;
using Brigid.Systems.Keybinds;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>
///     The one tooltip of the new HUD: under a box of the top bar, over a control of the bottom area, or at the pointer (an
///     item, a row of a window). It builds its lines again at each update while it shows, so a value that changes under the
///     mouse (the latency, the clock) stays current, and it places itself again, so a new face or window size keeps it on
///     the screen and a tooltip at the pointer follows the pointer.
/// </summary>
internal sealed class HudTooltip : TooltipFrame
{
    private UIElement? Anchor;
    private Placement Place;
    private Func<IReadOnlyList<TooltipLine>>? Source;
    //the lines that the frame holds; null after a new show, so its first lines always go in
    private IReadOnlyList<TooltipLine>? Shown;

    public HudTooltip()
        : base(MainHudLayout.TOOLTIP_TEXT_WIDTH)
    {
        Name = "hud_tooltip";
        ZIndex = 1;
    }

    /// <summary>Shows the lines of <paramref name="lines" /> under <paramref name="anchor" />.</summary>
    public void ShowBelow(UIElement anchor, Func<IReadOnlyList<TooltipLine>> lines) => Show(anchor, lines, Placement.Below);

    /// <summary>Shows the lines of <paramref name="lines" /> over <paramref name="anchor" />.</summary>
    public void ShowAbove(UIElement anchor, Func<IReadOnlyList<TooltipLine>> lines) => Show(anchor, lines, Placement.Above);

    /// <summary>
    ///     Shows the lines of <paramref name="lines" /> at the pointer, for <paramref name="anchor" />, the element under the
    ///     pointer. <see cref="HideFor" /> with the same anchor hides it.
    /// </summary>
    public void ShowAtPointer(UIElement anchor, Func<IReadOnlyList<TooltipLine>> lines) => Show(anchor, lines, Placement.Pointer);

    /// <summary>
    ///     Hides the tooltip when it shows for <paramref name="anchor" />; a tooltip that another element showed since stays.
    /// </summary>
    public void HideFor(UIElement anchor)
    {
        if (Anchor == anchor)
            Hide();
    }

    /// <summary>True while the host draws the tooltip itself, after the focused chat input.</summary>
    internal bool HoldDraw { get; set; }

    //no lines draw no frame: a source can have nothing to say for a while (an activity line that fits its width)
    public override void Draw(Microsoft.Xna.Framework.Graphics.SpriteBatch spriteBatch)
    {
        if (!HoldDraw && Shown is { Count: > 0 })
            base.Draw(spriteBatch);
    }

    public void Hide()
    {
        Visible = false;
        Anchor = null;
        Source = null;
    }

    public override void Update(GameTime gameTime)
    {
        if (Visible && Source is not null)
            Refresh();

        base.Update(gameTime);
    }

    private void Show(UIElement anchor, Func<IReadOnlyList<TooltipLine>> lines, Placement place)
    {
        (Anchor, Source, Place) = (anchor, lines, place);
        Shown = null;
        Refresh();
        Visible = true;
    }

    //a change of the lines fits the frame again; the place follows the frame and the anchor
    private void Refresh()
    {
        var lines = Source!();

        if ((Shown is null) || !lines.SequenceEqual(Shown))
        {
            Shown = lines;
            SetLines(lines);
        }

        var anchor = Anchor!.ScreenBounds;

        (X, Y) = Place switch
        {
            Placement.Below => TooltipPlacement.Below(anchor, Width, Height, MainHudLayout.TOOLTIP_GAP),
            Placement.Above => TooltipPlacement.Above(anchor, Width, Height, MainHudLayout.TOOLTIP_GAP),
            _ => TooltipPlacement.CursorAnchored(PointerX(), PointerY(), Width, Height)
        };
    }

    /// <summary>
    ///     The line under a tooltip that names a key, as "Key: F", in the disabled text role; null while the command has no
    ///     key. The key is read at each call, so a rebinding shows at once.
    /// </summary>
    public static TooltipLine? KeyLine(CommandId? command, string? fixedKey = null)
        => (command is { } id ? KeybindCatalog.KeyText(id) : fixedKey) is { } key ? TooltipLine.Themed($"Key: {key}", ThemeRoles.TextDisabled) : null;

    /// <summary>A button tooltip of a text and the key of <paramref name="command" />, as the window buttons show them.</summary>
    public static Func<IReadOnlyList<TooltipLine>> WithKey(Func<string> text, CommandId command)
        => () => KeyLine(command) is { } key ? [TooltipLine.Themed(text(), ThemeRoles.Text), key] : [TooltipLine.Themed(text(), ThemeRoles.Text)];

    /// <summary>The pointer that a tooltip at the pointer follows; the input buffer's, or a test's.</summary>
    internal Func<int> PointerX { get; set; } = () => InputBuffer.MouseX;

    /// <inheritdoc cref="PointerX" />
    internal Func<int> PointerY { get; set; } = () => InputBuffer.MouseY;

    private enum Placement
    {
        Below,
        Above,
        Pointer
    }
}
