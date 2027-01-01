#region
using System.Globalization;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Systems.Keybinds;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     The base of a slot of the new HUD that shows an icon (the Inventory slot of BRIG-150, the Equipment slot of BRIG-151,
///     the hotbar slot of BRIG-146) and of the retail layouts (the ability slots of BRIG-156): the slot part (else a dark box with a border), the icon or the empty-slot art of the
///     subclass, the count of a stack for a subclass that shows one, the key of a slot that has one, what the subclass draws over the icon
///     (<see cref="DrawOverIcon" />), the dim (<see cref="Dimmed" />, by default a slot that takes nothing), and the border
///     of a drop target while a drag that the slot takes is over it. By default a single click does nothing and does not reach the world under the slot; a left drag of an icon carries the
///     payload of the subclass, and a subclass with no payload starts no drag. The icon is a cached texture of <see cref="UiRenderer" />; the slot does not own it.
/// </summary>
internal abstract class HudItemSlotControl : UIPanel
{
    private const float DIM = 0.6f;
    private const int COUNT_HEIGHT = 12;

    //the key label stays clear of the rim of the slot art, at the left and at the top
    private const int KEY_INSET = 4;
    private const int KEY_TOP = 2;
    private const int KEY_HEIGHT = 12;

    private readonly UILabel? CountText;
    private bool IsDropTarget;
    private uint ShownCount;

    private readonly KeyLabelStamp KeysNamed = new();
    private UILabel? KeyText;
    private int? KeyIndex;

    /// <summary>True while the pointer is on the slot; a hide of the slot or its window ends it.</summary>
    public bool PointerOn { get; private set; }

    /// <param name="usable">False for a slot that takes nothing: it shows dimmed, with no item, and takes no drop.</param>
    /// <param name="showsCount">True for a slot that shows the count of a stack at the bottom right (<see cref="ShowCount" />).</param>
    protected HudItemSlotControl(bool usable, bool showsCount = false)
    {
        Usable = usable;

        if (!showsCount)
            return;

        CountText = HudText.Label("count", ThemeRoles.Text, HorizontalAlignment.Right);
        AddChild(CountText);
    }

    /// <summary>False for a slot that takes nothing: it shows dimmed, with no item, and takes no drop.</summary>
    public bool Usable { get; }

    /// <summary>The icon that the slot shows, or null for an empty slot.</summary>
    public IconTexture? Icon { get; private set; }

    internal bool ShowsDropTarget => IsDropTarget;

    /// <summary>The count that the slot shows, or an empty string.</summary>
    internal string CountShown => CountText?.Text ?? string.Empty;

    /// <summary>The key that the slot shows, or an empty string.</summary>
    internal string KeyShown => KeyText?.Text ?? string.Empty;

    /// <summary>The place of the key label, in the slot.</summary>
    internal Rectangle KeyBounds => KeyText?.Bounds ?? Rectangle.Empty;

    /// <summary>The slot part of the theme.</summary>
    protected abstract string SlotRole { get; }

    /// <summary>The part that the theme draws when it has no <see cref="SlotRole" />, or null.</summary>
    protected virtual string? FallbackSlotRole => null;

    /// <summary>The icon of an item sprite in a colour, from <see cref="UiRenderer" />; null before the renderer exists.</summary>
    public static IconTexture? ItemIcon(ushort sprite, DisplayColor color) => UiRenderer.Instance?.GetItemIcon(sprite, color);

    /// <summary>The icon of a spell or a skill sprite, from <see cref="UiRenderer" />; null before the renderer exists.</summary>
    public static IconTexture? AbilityIcon(bool isSpell, ushort sprite)
        => isSpell ? UiRenderer.Instance?.GetSpellIcon(sprite) : UiRenderer.Instance?.GetSkillIcon(sprite);

    /// <summary>Covers the part <paramref name="left" /> of the cooldown (0 = ready, 1 = just started) with the clock swipe.</summary>
    protected void DrawCooldown(SpriteBatch spriteBatch, Rectangle bounds, ClockWedgeCache wedges, float left)
    {
        if (left > 0)
            DrawTexture(spriteBatch, wedges.ForLeft(spriteBatch.GraphicsDevice, left), ClockWedgeCache.SwipePosition(bounds, Icon), ClockWedgeCache.SwipeColor);
    }

    /// <summary>Shows <paramref name="icon" />, or an empty slot for null; a slot that takes nothing shows none.</summary>
    protected void SetIcon(IconTexture? icon) => Icon = Usable ? icon : null;

    /// <summary>Shows <paramref name="count" /> at the bottom right; a count of 1 or less does not show.</summary>
    protected void ShowCount(uint count)
    {
        if ((CountText is null) || (count == ShownCount))
            return;

        ShownCount = count;
        CountText.Text = count > 1 ? count.ToString(CultureInfo.InvariantCulture) : string.Empty;
    }

    /// <summary>Shows the key of slot <paramref name="index" /> (<see cref="HudText.ShowSlotKey" />) at the top left.</summary>
    internal void ShowKey(int index)
    {
        KeyIndex = index;

        if (KeyText is null)
        {
            KeyText = HudText.Label("key", ThemeRoles.Text);
            AddChild(KeyText);
            PlaceKey(Width);
        }

        HudText.ShowSlotKey(KeyText, index);
        KeysNamed.Mark();
    }

    /// <summary>The tooltip line of the key that the slot shows, or null for a slot with no key.</summary>
    internal TooltipLine? KeyLine => KeyIndex is { } index ? HudTooltip.KeyLine(Keybinds.SlotCommands[index]) : null;

    /// <summary>Names the key again after a change of the keyboard layout or of the key.</summary>
    protected void RefreshKey()
    {
        if (KeyIndex is { } index && KeysNamed.Changed)
            ShowKey(index);
    }

    private void PlaceKey(int width) => KeyText?.SetBounds(new Rectangle(KEY_INSET, KEY_TOP, Math.Max(0, width - KEY_INSET), KEY_HEIGHT));

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        RefreshKey();
    }

    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);
        PlaceKey(bounds.Width);
        CountText?.SetBounds(CountIn(bounds.Width, bounds.Height));
    }

    /// <summary>The place of the count in a slot of this size: by default the bottom right.</summary>
    protected virtual Rectangle CountIn(int width, int height) => new(0, height - COUNT_HEIGHT, width - 1, COUNT_HEIGHT);

    /// <summary>True for a drag that this slot takes: the slot shows the drop border while the drag is over it.</summary>
    protected abstract bool TakesDrop(object? payload);

    /// <summary>The payload of a left drag of the slot that shows <paramref name="icon" />, or null for a slot that starts no drag (the default).</summary>
    protected virtual object? DragPayloadOf(IconTexture icon) => null;

    /// <summary>A drop on the slot. The drop border ends before it.</summary>
    protected abstract void HandleDrop(DragDropEvent e);

    /// <summary>The pointer came on the slot (true) or went off it (false).</summary>
    protected abstract void OnPointer(bool entered);

    /// <summary>Draws the art of an empty slot; none by default.</summary>
    protected virtual void DrawEmpty(SpriteBatch spriteBatch, Rectangle bounds) { }

    /// <summary>Draws over the icon, under the dim (the cooldown of a hotbar slot); nothing by default.</summary>
    protected virtual void DrawOverIcon(SpriteBatch spriteBatch, Rectangle bounds) { }

    /// <summary>True when the slot shows dimmed: by default a slot that takes nothing.</summary>
    protected virtual bool Dimmed => !Usable;

    //a single click does nothing, and does not reach the world under the slot
    public override void OnClick(ClickEvent e)
    {
        if (e.Button == MouseButton.Left)
            e.Handled = true;
    }

    public override void OnDragStart(DragStartEvent e)
    {
        if ((e.Button == MouseButton.Left) && Icon is { } icon)
            e.Payload = DragPayloadOf(icon);
    }

    public override void OnDragMove(DragMoveEvent e) => IsDropTarget = Usable && TakesDrop(e.Payload);

    //the dispatcher sends the leave when the drag moves off the slot and when it ends, also with no drop
    public override void OnDragLeave() => IsDropTarget = false;

    public override void OnDragDrop(DragDropEvent e)
    {
        IsDropTarget = false;
        HandleDrop(e);
    }

    public override void OnMouseEnter()
    {
        base.OnMouseEnter();
        PointerOn = true;
        OnPointer(true);
    }

    public override void OnMouseLeave()
    {
        base.OnMouseLeave();
        PointerOn = false;
        IsDropTarget = false;
        OnPointer(false);
    }

    public override void ResetInteractionState()
    {
        PointerOn = false;
        IsDropTarget = false;
        base.ResetInteractionState();
    }

    protected override void DrawChrome(SpriteBatch spriteBatch, Rectangle bounds)
    {
        DrawFace(spriteBatch, bounds);
        DrawOverIcon(spriteBatch, bounds);

        //the dim goes over the icon and the outline, so a slot that takes nothing, or a gone hotbar entry, reads as dimmed
        if (Dimmed)
            DrawRectClipped(spriteBatch, bounds, Color.Black * DIM);

        if (IsDropTarget)
            DrawBorderClipped(spriteBatch, bounds, ThemeColor(ThemeRoles.TextSelected));
    }

    /// <summary>Draws the slot under the dim and the drop border: by default the box with the icon, or the empty art.</summary>
    protected virtual void DrawFace(SpriteBatch spriteBatch, Rectangle bounds)
    {
        DrawSlotBox(spriteBatch, bounds, SlotRole, FallbackSlotRole);

        if (Icon is { } icon)
            DrawTexture(spriteBatch, icon.Texture, icon.PositionIn(bounds), Color.White);
        else
            DrawEmpty(spriteBatch, bounds);
    }
}
