#region
using System.Globalization;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Definitions;
using Brigid.Extensions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.Systems.Keybinds;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>
///     The hotbar of the new HUD (BRIG-146, D4, D27, D28), in <see cref="MainHudLayout.Hotbar" />: the page column (an
///     arrow up, the page number, an arrow down) and twelve <see cref="HotbarSlotControl" />s with the keys 1 to 0, - and =.
///     It shows the page of <see cref="ViewModel.Hotbar" /> that shows, and reads the state of each entry at each update.
/// </summary>
/// <remarks>
///     A drop of an ability from the Abilities window or of an item from the Inventory window sets the entry of a slot,
///     in place of the entry there. A drag of a slot to another slot swaps the two entries; a drop of a slot on the hotbar
///     but not on a slot keeps it; a drag of a slot that ends anywhere else clears it, and does nothing more. A left click
///     uses the entry, as its number key does, and a right click on an ability asks for its castable popup. The arrows and
///     the wheel change the page; the page wraps. The tooltip shows the name and the key.
/// </remarks>
internal sealed class HotbarControl : UIPanel
{
    /// <summary>
    ///     The label of the key of slot <paramref name="index" />, from the left: the name of its key of
    ///     <see cref="Keybinds.NumberRowKeys" /> on the layout that is active now (BRIG-83).
    /// </summary>
    public static string KeyLabelOf(int index) => KeybindCatalog.Format(new KeyChord(Keybinds.NumberRowKeys[index]), KeyMatch.Position);

    private readonly Hotbar Model;
    private readonly HudTooltip Tooltip;
    private readonly Func<HotbarEntry, HotbarEntryState, IconTexture?> IconSource;
    private readonly ClockWedgeCache Wedges;

    //the masks of the swipe when no owner gives them; the hotbar disposes only these
    private readonly ClockWedgeCache? OwnedWedges;
    private readonly HotbarSlotControl[] Slots = new HotbarSlotControl[Hotbar.SLOTS];
    private readonly UILabel PageText;

    //the slot under the pointer, and whether its tooltip shows; the entry under the pointer can change with no enter
    //(the wheel changes the page, a drop fills the slot, an entry empties)
    private int? Hovered;
    private bool TooltipShown;
    private int ShownPage = -1;

    /// <param name="model">The hotbar.</param>
    /// <param name="tooltip">The tooltip of the HUD.</param>
    /// <param name="iconSource">The icon of an entry in its state; null for the icons of <see cref="UiRenderer" />.</param>
    /// <param name="wedges">The masks of the swipe at the size of an ability icon, which the owner disposes; null for masks of its own.</param>
    public HotbarControl(
        Hotbar model,
        HudTooltip tooltip,
        Func<HotbarEntry, HotbarEntryState, IconTexture?>? iconSource = null,
        ClockWedgeCache? wedges = null)
    {
        Model = model;
        Wedges = wedges ?? (OwnedWedges = new ClockWedgeCache(MainHudLayout.HOTBAR_SLOT));
        Tooltip = tooltip;
        IconSource = iconSource ?? IconOf;
        Name = "hotbar";
        SetBounds(MainHudLayout.Hotbar);

        var pageUp = new IconButton(ThemeRoles.IconHotbarPageUp, MainHudLayout.HotbarPageUp) { Name = "page_up", TooltipLines = ButtonTooltip.Text("Next page") };
        pageUp.Clicked += () => Model.SetPage(Model.Page + 1);
        AddChild(pageUp);

        PageText = HudText.Label("page", ThemeRoles.Text, HorizontalAlignment.Center);
        PageText.SetBounds(MainHudLayout.HotbarPageNumber);
        AddChild(PageText);

        var pageDown = new IconButton(ThemeRoles.IconHotbarPageDown, MainHudLayout.HotbarPageDown) { Name = "page_down", TooltipLines = ButtonTooltip.Text("Previous page") };
        pageDown.Clicked += () => Model.SetPage(Model.Page - 1);
        AddChild(pageDown);

        for (var i = 0; i < Hotbar.SLOTS; i++)
        {
            var slot = new HotbarSlotControl(i, Wedges, () => Model.Page);
            slot.SetBounds(MainHudLayout.HotbarSlot(i));
            slot.UseRequested += Use;
            slot.DetailsRequested += ShowDetails;
            slot.DropRequested += Drop;
            slot.DragEnded += EndDrag;
            slot.PointerChanged += Point;
            Slots[i] = slot;
            AddChild(slot);
        }

        Refresh();
    }

    /// <summary>A click or a number key on an entry: the world screen uses it.</summary>
    public event Action<HotbarEntry>? UseRequested;

    /// <summary>A right click on an ability: the world screen opens its castable popup.</summary>
    public event Action<HotbarEntry>? DetailsRequested;

    internal string PageShown => PageText.Text;

    internal HotbarSlotControl SlotAt(int index) => Slots[index];

    /// <summary>Uses the entry of slot <paramref name="index" /> of the page that shows; an empty slot does nothing.</summary>
    public void Use(int index)
    {
        if (Model.Get(index) is { } entry)
            UseRequested?.Invoke(entry);
    }

    //the slots first, then the entries, so the draw of this frame shows the hotbar of this frame
    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        Refresh();
    }

    //the wheel changes the page, as the arrows do: up is the next page
    public override void OnMouseScroll(MouseScrollEvent e)
    {
        Model.SetPage(Model.Page + Math.Sign(e.Delta));
        e.Handled = true;
    }

    //a drop of a slot on the hotbar but not on a slot (a gap, the page column) keeps the slot: a near miss does not clear it
    public override void OnDragDrop(DragDropEvent e)
    {
        if (e.Payload is HotbarDragPayload)
            e.Handled = true;
    }

    public override void Dispose()
    {
        OwnedWedges?.Dispose();
        base.Dispose();
    }

    //a drag of a slot that ends off the hotbar (on the world or on a window) clears the slot; a drop on the hotbar, a near
    //miss in a gap of it, and a drop that a modal blocked keep it
    private void EndDrag(DragEndEvent e)
    {
        if (!e.Cancelled && e.Payload is HotbarDragPayload outgoing && !this.Holds(e.DropTarget))
            Model.Clear(outgoing.Page, outgoing.Index);
    }


    //each slot shows the entry of the page that shows, in its state now; the tooltip follows the entry under the pointer
    private void Refresh()
    {
        if (ShownPage != Model.Page)
        {
            ShownPage = Model.Page;
            PageText.Text = (Model.Page + 1).ToString(CultureInfo.InvariantCulture);
        }

        for (var i = 0; i < Hotbar.SLOTS; i++)
            if (Model.Get(i) is { } entry)
                Slots[i].Show(entry, Model.StateOf(entry), IconSource);
            else
                Slots[i].Show(null, default, IconSource);

        var showTooltip = Hovered is { } hovered && (Model.Get(hovered) is not null);

        if (showTooltip == TooltipShown)
            return;

        TooltipShown = showTooltip;

        if (showTooltip)
            Tooltip.ShowAbove(Slots[Hovered!.Value], () => Lines(Hovered ?? 0));
        else
            Tooltip.Hide();
    }

    private void ShowDetails(int index)
    {
        if (Model.Get(index) is { Kind: not HotbarKind.Item } entry)
            DetailsRequested?.Invoke(entry);
    }

    //a drop from a window sets the entry; a drop from a hotbar slot swaps the two, also from another page
    private void Drop(int index, object? payload)
    {
        switch (payload)
        {
            case AbilityDragPayload ability when (ability.IsSpell ? Model.EntryForSpell(ability.Slot) : Model.EntryForSkill(ability.Slot)) is { } entry:
                Model.Set(Model.Page, index, entry);

                break;

            case ItemDragPayload item when Model.EntryForItem(item.Slot) is { } entry:
                Model.Set(Model.Page, index, entry);

                break;

            case HotbarDragPayload slot:
                Model.Move(slot.Page, slot.Index, Model.Page, index);

                break;
        }
    }

    private void Point(int index, bool entered)
    {
        if (entered)
            Hovered = index;
        else if (Hovered == index)
            Hovered = null;

        Refresh();
    }

    //the name and the key; an item that the inventory does not have has a line for it
    private IReadOnlyList<TooltipLine> Lines(int index)
    {
        if (Model.Get(index) is not { } entry)
            return [];

        List<TooltipLine> lines = [TooltipLine.Themed(entry.Name, ThemeRoles.Text)];

        if ((entry.Kind == HotbarKind.Item) && Model.StateOf(entry).IsGone)
            lines.Add(TooltipLine.Themed("None in the inventory", ThemeRoles.TextDisabled));

        lines.Add(TooltipLine.Themed($"Key: {KeyLabelOf(index)}", ThemeRoles.TextDisabled));

        return lines;
    }

    private static IconTexture? IconOf(HotbarEntry entry, HotbarEntryState state)
        => UiRenderer.Instance is not { } renderer
            ? null
            : entry.Kind switch
            {
                HotbarKind.Skill => renderer.GetSkillIcon(state.Sprite),
                HotbarKind.Spell => renderer.GetSpellIcon(state.Sprite),
                _                => HudItemSlotControl.ItemIcon(state.Sprite, state.Color)
            };
}

/// <summary>
///     A slot of the hotbar (BRIG-146): the <see cref="ThemeRoles.HudHotbarSlot" /> part (else the inventory slot part),
///     the icon of the entry, its key at the top left, the count of an item at the bottom right, and the cooldown swipe
///     of an ability. The slot shows dimmed while its ability or item is gone. It reports its input to the hotbar.
/// </summary>
internal sealed class HotbarSlotControl : HudItemSlotControl
{
    private const int TEXT_HEIGHT = 12;

    //the key label stays clear of the rim of the slot art, at the left and at the top
    private const int KEY_INSET = 4;
    private const int KEY_TOP = 2;

    private readonly ClockWedgeCache Wedges;
    private readonly Func<int> CurrentPage;
    private readonly UILabel KeyText;

    //the slot reads the icon again only when the kind, the sprite or the colour changes; it keeps a read that found no
    //icon too, because the renderer does not cache such a read
    private (HotbarKind Kind, ushort Sprite, DisplayColor Color)? IconKey;

    private readonly KeyLabelStamp KeysNamed = new();

    public HotbarSlotControl(int index, ClockWedgeCache wedges, Func<int> currentPage)
        : base(true, showsCount: true)
    {
        Index = index;
        Wedges = wedges;
        CurrentPage = currentPage;
        Name = $"slot_{index}";

        KeyText = HudText.Label("key", ThemeRoles.Text);
        KeyText.Text = HotbarControl.KeyLabelOf(index);
        AddChild(KeyText);
    }

    /// <summary>The index of the slot, from 0.</summary>
    public int Index { get; }

    /// <summary>The entry that the slot shows, or null.</summary>
    public HotbarEntry? Entry { get; private set; }

    /// <summary>The state of the entry when the slot read it.</summary>
    public HotbarEntryState State { get; private set; }

    internal string KeyShown => KeyText.Text;

    /// <summary>The place of the key label, in the slot.</summary>
    internal Rectangle KeyBounds => KeyText.Bounds;

    internal bool ShowsDimmed => Dimmed;

    protected override string SlotRole => ThemeRoles.HudHotbarSlot;

    protected override string? FallbackSlotRole => ThemeRoles.HudInventorySlot;

    protected override bool Dimmed => Entry is not null && State.IsGone;

    /// <summary>A left click on an entry.</summary>
    public event Action<int>? UseRequested;

    /// <summary>A right click on an entry.</summary>
    public event Action<int>? DetailsRequested;

    /// <summary>A drop on the slot: the index and the payload.</summary>
    public event Action<int, object?>? DropRequested;

    /// <summary>A drag of this slot ended.</summary>
    public event Action<DragEndEvent>? DragEnded;

    /// <summary>The pointer came on the slot (true) or went off it (false).</summary>
    public event Action<int, bool>? PointerChanged;

    /// <summary>Shows <paramref name="entry" /> in <paramref name="state" />, or an empty slot for null.</summary>
    /// <param name="iconSource">The icon of an entry in its state, read only when the icon changes.</param>
    public void Show(HotbarEntry? entry, HotbarEntryState state, Func<HotbarEntry, HotbarEntryState, IconTexture?> iconSource)
    {
        if (KeysNamed.Changed)
        {
            KeyText.Text = HotbarControl.KeyLabelOf(Index);
            KeysNamed.Mark();
        }

        Entry = entry;
        State = state;

        (HotbarKind, ushort, DisplayColor)? key = entry is null ? null : (entry.Kind, state.Sprite, state.Color);

        if (key != IconKey)
        {
            IconKey = key;
            SetIcon(entry is null ? null : iconSource(entry, state));
        }

        ShowCount(entry?.Kind == HotbarKind.Item ? state.Count : 0);
    }

    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);
        KeyText.SetBounds(new Rectangle(KEY_INSET, KEY_TOP, bounds.Width - KEY_INSET, TEXT_HEIGHT));
    }

    //a click on an empty slot does nothing, and does not reach the world under the hotbar
    public override void OnClick(ClickEvent e)
    {
        if (Entry is null)
        {
            base.OnClick(e);

            return;
        }

        if (e.Button == MouseButton.Left)
            UseRequested?.Invoke(Index);
        else if (e.Button == MouseButton.Right)
            DetailsRequested?.Invoke(Index);
        else
            return;

        e.Handled = true;
    }

    public override void OnDragEnd(DragEndEvent e) => DragEnded?.Invoke(e);

    protected override bool TakesDrop(object? payload) => payload is AbilityDragPayload or ItemDragPayload or HotbarDragPayload;

    protected override object DragPayloadOf(IconTexture icon) => new HotbarDragPayload(CurrentPage(), Index, icon.Texture);

    //every drop on a slot ends here: one that the slot does not take changes nothing, and does not reach the world
    protected override void HandleDrop(DragDropEvent e)
    {
        DropRequested?.Invoke(Index, e.Payload);
        e.Handled = true;
    }

    protected override void OnPointer(bool entered) => PointerChanged?.Invoke(Index, entered);

    protected override void DrawOverIcon(SpriteBatch spriteBatch, Rectangle bounds)
    {
        if ((Entry is null) || (State.Cooldown <= 0))
            return;

        DrawTexture(spriteBatch, Wedges.ForLeft(spriteBatch.GraphicsDevice, State.Cooldown), ClockWedgeCache.SwipePosition(bounds, Icon), ClockWedgeCache.SwipeColor);
    }
}
