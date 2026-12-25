#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.ViewModel;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World.Hud.Main.Retail;

/// <summary>What a slot of a skill or spell book holds; no name for an empty slot.</summary>
/// <param name="Cooldown">The part of the cooldown that is left, 0 = ready and 1 = just started.</param>
internal readonly record struct RetailAbility(ushort Sprite, string? Name, float Cooldown);

/// <summary>
///     A page of the skill or the spell book on a retail layout (BRIG-156 D-E12): the Skills, Spells and Tools tabs. It reads
///     the book at each update. The slots 36 and 72 of the wire hold no ability, and a slot past the end of the book does
///     not exist, so both show dimmed and take nothing.
/// </summary>
internal sealed class RetailAbilityGrid : UIPanel
{
    /// <summary>The slots of a page of a book.</summary>
    public const int PAGE = 36;

    private const int ROWS = 3;

    private readonly Func<byte, RetailAbility> Read;
    private readonly Func<ushort, IconTexture?> IconSource;
    private readonly HudTooltip Tooltip;
    private readonly RetailAbilitySlotControl[] Slots;
    private readonly int Columns;
    private readonly int Left;

    /// <param name="page">The page of the book, from 0.</param>
    /// <param name="columns">The cells of a row: 12, or 6 for a half of the Tools tab.</param>
    /// <param name="left">The x of the first cell in the tab area.</param>
    /// <param name="firstKey">The number key of the first cell, from 0; each cell of the first row has the next key.</param>
    private RetailAbilityGrid(
        string name,
        bool isSpell,
        int page,
        int lastSlot,
        Func<byte, RetailAbility> read,
        HudTooltip tooltip,
        ClockWedgeCache wedges,
        int columns,
        int left,
        int firstKey,
        Func<ushort, IconTexture?>? iconSource)
    {
        Name = name;
        IsPassThrough = true;
        Read = read;
        Tooltip = tooltip;
        Columns = columns;
        Left = left;
        IconSource = iconSource ?? (isSpell ? static sprite => UiRenderer.Instance?.GetSpellIcon(sprite) : static sprite => UiRenderer.Instance?.GetSkillIcon(sprite));
        Slots = new RetailAbilitySlotControl[columns * ROWS];

        for (var i = 0; i < Slots.Length; i++)
        {
            var number = page * PAGE + i + 1;
            var slot = new RetailAbilitySlotControl(isSpell, (byte)number, (number % PAGE != 0) && (number <= lastSlot), wedges);
            slot.UseRequested += used => UseRequested?.Invoke(isSpell, used);
            slot.DetailsRequested += asked => DetailsRequested?.Invoke(isSpell, asked);
            slot.SwapRequested += (from, to) => SwapRequested?.Invoke(isSpell, from, to);
            slot.PointerChanged += Point;

            if (i < columns)
                slot.ShowKey(firstKey + i);

            Slots[i] = slot;
            AddChild(slot);
        }

        LayOut(ROWS);
    }

    public static RetailAbilityGrid ForSkills(
        string name,
        SkillBook book,
        int page,
        HudTooltip tooltip,
        ClockWedgeCache wedges,
        bool half = false,
        Func<ushort, IconTexture?>? iconSource = null)
        => new(
            name,
            false,
            page,
            SkillBook.MAX_SLOTS,
            slot => new RetailAbility(book.GetSlot(slot).Sprite, book.GetSlot(slot).Name, book.GetCooldownPercent(slot)),
            tooltip,
            wedges,
            half ? RetailTabLayout.TOOL_COLUMNS : RetailTabLayout.COLUMNS,
            RetailTabLayout.ABILITY_X,
            0,
            iconSource);

    public static RetailAbilityGrid ForSpells(
        string name,
        SpellBook book,
        int page,
        HudTooltip tooltip,
        ClockWedgeCache wedges,
        bool half = false,
        Func<ushort, IconTexture?>? iconSource = null)
        => new(
            name,
            true,
            page,
            SpellBook.MAX_SLOTS,
            slot => new RetailAbility(book.GetSlot(slot).Sprite, book.GetSlot(slot).Name, book.GetCooldownPercent(slot)),
            tooltip,
            wedges,
            half ? RetailTabLayout.TOOL_COLUMNS : RetailTabLayout.COLUMNS,
            half ? RetailTabLayout.TOOL_SPELL_X : RetailTabLayout.ABILITY_X,
            half ? RetailTabLayout.TOOL_COLUMNS : 0,
            iconSource);

    /// <summary>A double click on an ability: whether it is a spell, and its slot.</summary>
    public event Action<bool, byte>? UseRequested;

    /// <summary>A right click on an ability: the world screen opens its castable popup.</summary>
    public event Action<bool, byte>? DetailsRequested;

    /// <summary>An ability of the first slot dropped on the second slot of the same book.</summary>
    public event Action<bool, byte, byte>? SwapRequested;

    internal IReadOnlyList<RetailAbilitySlotControl> SlotList => Slots;

    /// <summary>Shows the first <paramref name="rows" /> rows; a page has three at most.</summary>
    public void LayOut(int rows)
    {
        for (var i = 0; i < Slots.Length; i++)
        {
            Slots[i].Visible = i < rows * Columns;
            Slots[i].SetBounds(RetailTabLayout.AbilityCell(i, Columns, Left, rows));
        }
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        Refresh();
    }

    internal void Refresh()
    {
        foreach (var slot in Slots)
            if (slot.Usable)
                slot.Show(Read(slot.Slot), IconSource);
    }

    //the tooltip reads the slot again while it shows; a slot that empties under the pointer has no line, and hides it
    private void Point(RetailAbilitySlotControl slot, bool entered)
    {
        if (entered && slot.Ability.Name is not null)
            Tooltip.ShowAbove(slot, () => slot.Ability.Name is { } name ? [TooltipLine.Themed(name, ThemeRoles.Text)] : []);
        else
            Tooltip.HideFor(slot);
    }
}

/// <summary>
///     A slot of the skill or the spell book on a retail layout: the icon, the number key and the cooldown swipe, as a slot
///     of the hotbar. A double click uses the ability, a right click asks for its castable popup, and a drag carries an
///     <see cref="AbilityDragPayload" />: a drop on another slot of the same book swaps the two.
/// </summary>
internal sealed class RetailAbilitySlotControl : HudItemSlotControl
{
    private readonly bool IsSpell;
    private readonly ClockWedgeCache Wedges;

    public RetailAbilitySlotControl(bool isSpell, byte slot, bool usable, ClockWedgeCache wedges)
        : base(usable)
    {
        IsSpell = isSpell;
        Slot = slot;
        Wedges = wedges;
        Name = $"slot_{slot}";
    }

    /// <summary>The slot of the book, from 1.</summary>
    public byte Slot { get; }

    /// <summary>What the slot shows.</summary>
    public RetailAbility Ability { get; private set; }

    protected override string SlotRole => ThemeRoles.HudHotbarSlot;

    protected override string? FallbackSlotRole => ThemeRoles.HudInventorySlot;

    public event Action<byte>? UseRequested;
    public event Action<byte>? DetailsRequested;
    public event Action<byte, byte>? SwapRequested;
    public event Action<RetailAbilitySlotControl, bool>? PointerChanged;

    public void Show(RetailAbility ability, Func<ushort, IconTexture?> iconSource)
    {
        var named = Ability.Name;
        Ability = ability;
        SetIcon(ability.Name is null ? null : iconSource(ability.Sprite));

        //another ability under a still pointer: the two clicks of a double click are not on the same one, and the tooltip
        //of an empty slot shows or hides
        if (named == ability.Name)
            return;

        MarkRebound();

        if (PointerOn)
            PointerChanged?.Invoke(this, true);
    }

    public override void OnClick(ClickEvent e)
    {
        if ((e.Button == MouseButton.Right) && Ability.Name is not null)
        {
            DetailsRequested?.Invoke(Slot);
            e.Handled = true;

            return;
        }

        base.OnClick(e);
    }

    public override void OnDoubleClick(DoubleClickEvent e)
    {
        if ((e.Button != MouseButton.Left) || Ability.Name is null)
            return;

        if (Ability.Cooldown <= 0)
            UseRequested?.Invoke(Slot);

        e.Handled = true;
    }

    protected override bool TakesDrop(object? payload) => payload is AbilityDragPayload ability && (ability.IsSpell == IsSpell);

    protected override object? DragPayloadOf(IconTexture icon) => Ability.Cooldown > 0 ? null : new AbilityDragPayload(IsSpell, Slot, icon.Texture);

    //a drop that the slot does not take ends here too, so it does not reach the world
    protected override void HandleDrop(DragDropEvent e)
    {
        if (Usable && e.Payload is AbilityDragPayload ability && (ability.IsSpell == IsSpell) && (ability.Slot != Slot))
            SwapRequested?.Invoke(ability.Slot, Slot);

        e.Handled = true;
    }

    protected override void OnPointer(bool entered) => PointerChanged?.Invoke(this, entered);

    protected override void DrawOverIcon(SpriteBatch spriteBatch, Rectangle bounds)
    {
        if (Ability.Name is null || (Ability.Cooldown <= 0))
            return;

        DrawTexture(
            spriteBatch,
            Wedges.ForLeft(spriteBatch.GraphicsDevice, Ability.Cooldown),
            ClockWedgeCache.SwipePosition(bounds, Icon),
            ClockWedgeCache.SwipeColor);
    }
}
