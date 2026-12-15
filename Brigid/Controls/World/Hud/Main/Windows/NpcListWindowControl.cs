#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.Systems;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using DALib.Networking.Packets.Server;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     The content of the NPC list window of the new HUD (BRIG-198, the trainer wireframe), a compact panel beside the
///     Inventory panel. It shows every NPC list that is not a shop or a bank list, in two columns of rows (the icon and the
///     name), with a slim scroll bar and the wheel:
///     <list type="bullet">
///         <item>Learn (a skill or spell list): the Skill, Spell and Trait tabs; a tab asks for its list
///         (<see cref="TabRequested" />), changes when the list comes, and greys out while the NPC does not offer it. Trait
///         stays greyed out until traits exist (HS-1517), where the Abilities window's Traits tab shows a line, because
///         here a tab is a request to the NPC. An entry that the player knows shows greyed out and takes no double
///         click.</item>
///         <item>Forget (the player's own skill or spell book): the same tabs, which ask for the forget lists.</item>
///         <item>Items (any other item list, for example a repair): no tabs. A retail sell list has the Buy and Sell tabs; Buy
///         asks for the buy list, which the Merchant window shows. For a list of the player's items, an item of the
///         inventory dropped on the window offers that slot (<see cref="ItemDropped" />).</item>
///     </list>
///     A double click on an entry raises <see cref="Picked" /> with the request of the pick, made from the window's own list
///     kind (<see cref="NpcListContent.RequestFor" />). The window builds its entries with <see cref="NpcListContent" />
///     from the list and from the books and the inventory, again when one of them changes, so a forgotten or a learned
///     ability shows at once. An entry of the player's items whose slot now holds another item leaves the list.
/// </summary>
internal sealed class NpcListWindowControl : HudWindowContent
{
    //the kinds of the Skill, Spell and Trait tabs in each mode; Trait has none until traits exist (HS-1517)
    private static readonly MerchantListKind?[] LearnTabs = [MerchantListKind.LearnSkill, MerchantListKind.LearnSpell, null];
    private static readonly MerchantListKind?[] ForgetTabs = [MerchantListKind.ForgetSkill, MerchantListKind.ForgetSpell, null];

    //the Buy and Sell tabs of a retail sell list: Buy asks for the buy list, which the Merchant window shows
    private static readonly MerchantListKind?[] SellTabs = [MerchantListKind.Buy, MerchantListKind.Sell];

    private readonly Func<MerchantListKind, bool> CanShow;
    private readonly SkillBook Skills;
    private readonly SpellBook Spells;
    private readonly Inventory Items;
    private readonly NpcListIcons Icons;
    private readonly TabStrip Tabs;
    private readonly TabStrip ShopTabs;
    private readonly UILabel Header;
    private readonly UILabel EmptyHint;
    private readonly ScrollModel Scroll = new();
    private readonly HudScrollBar Bar;
    private readonly List<NpcListRow> Rows = [];
    private readonly List<NpcListEntry> Entries = [];
    private readonly Dictionary<byte, string> ListedItems = [];
    private NpcMenu? Body;
    private MenuType Type;
    private NpcListLayout? Layout;
    private bool Dirty;

    /// <param name="canShow">True when the NPC offers the list of a tab now (<see cref="MerchantFlow.CanShow" />).</param>
    /// <param name="skills">The skill book, which a forget list and the known learn entries read.</param>
    /// <param name="spells">The spell book.</param>
    /// <param name="items">The inventory, which a list of the player's items reads.</param>
    /// <param name="icons">The icon sources; null for those of <see cref="UiRenderer" />.</param>
    public NpcListWindowControl(
        Func<MerchantListKind, bool> canShow,
        SkillBook skills,
        SpellBook spells,
        Inventory items,
        NpcListIcons? icons = null)
    {
        Name = "npc_list_window";
        CanShow = canShow;
        Skills = skills;
        Spells = spells;
        Items = items;
        Icons = icons ?? NpcListIcons.Renderer;

        Tabs = new TabStrip(["Skill", "Spell", "Trait"], MainHudLayout.MERCHANT_TAB_WIDTH, MainHudLayout.MERCHANT_TAB_HEIGHT) { Name = "tabs" };
        Tabs.TabClicked += OnTabClicked;
        AddChild(Tabs);

        ShopTabs = new TabStrip(["Buy", "Sell"], MainHudLayout.MERCHANT_TAB_WIDTH, MainHudLayout.MERCHANT_TAB_HEIGHT) { Name = "shop_tabs" };
        ShopTabs.TabClicked += OnTabClicked;
        AddChild(ShopTabs);

        Header = HudText.Label("header", ThemeRoles.TextTitle);
        AddChild(Header);

        Bar = HudScrollBar.ForWindow(Scroll, "list_bar");
        AddChild(Bar);

        EmptyHint = HudText.Label("empty_hint", ThemeRoles.TextDisabled, HorizontalAlignment.Center);
        AddChild(EmptyHint);

        Scroll.Changed += _ => PlaceRows();
        Skills.SlotChanged += MarkDirty;
        Skills.Cleared += MarkDirty;
        Spells.SlotChanged += MarkDirty;
        Spells.Cleared += MarkDirty;
        Items.SlotChanged += MarkDirty;
        Items.Cleared += MarkDirty;
        ShowMode();
    }

    /// <summary>A tab: the world screen asks the NPC for its list.</summary>
    public event Action<MerchantListKind>? TabRequested;

    /// <summary>A double click on an entry: the world screen makes the request of the pick.</summary>
    public event Action<MerchantRequest>? Picked;

    /// <summary>An item of the inventory dropped on a list of the player's items: the world screen offers that slot.</summary>
    public event Action<byte>? ItemDropped;

    /// <summary>The kind of the list that shows.</summary>
    public MerchantListKind ShownKind { get; private set; } = MerchantListKind.Other;

    /// <summary>The pursuit of the list that shows.</summary>
    public ushort ShownPursuit { get; private set; }

    /// <summary>The mode of the list that shows.</summary>
    public NpcListMode Mode => NpcListContent.ModeOf(ShownKind);

    /// <summary>True when the list that shows is a list of the player's items, which takes an item from the inventory.</summary>
    public bool TakesInventoryItems => Type == MenuType.ShowPlayerItems;

    internal IReadOnlyList<NpcListEntry> ShownEntries => Entries;

    internal IReadOnlyList<NpcListRow> RowControls => Rows;

    internal TabStrip TabStrip => Tabs;

    internal TabStrip ShopTabStrip => ShopTabs;

    internal string HeaderShown => Header.Text;

    internal string EmptyHintShown => EmptyHint.Visible ? EmptyHint.Text : string.Empty;

    internal int FirstLineShown => Scroll.Offset;

    /// <summary>
    ///     A list came: it shows in its mode. With <paramref name="keepPlace" /> (the same list again,
    ///     <see cref="IsSameList" />) the scroll stays.
    /// </summary>
    public void Show(MerchantListKind kind, ushort pursuit, NpcMenu? body, MenuType type, bool keepPlace = false)
    {
        ShownKind = kind;
        ShownPursuit = pursuit;
        Body = body;
        Type = type;

        var line = Scroll.Offset;
        Rebuild(listCame: true);

        if (keepPlace)
            Scroll.ScrollTo(line);
        else
            Scroll.ScrollToStart();

        ShowMode();
    }

    /// <summary>True when a list of <paramref name="kind" /> with <paramref name="pursuit" /> is the list that shows.</summary>
    public bool IsSameList(MerchantListKind kind, ushort pursuit) => (kind == ShownKind) && (pursuit == ShownPursuit);

    /// <summary>The pointer is no longer on a row: the window closed under it.</summary>
    public void ClearHover()
    {
        foreach (var row in Rows)
            row.ClearHover();
    }

    //an item of the inventory dropped on a list of the player's items offers it
    public override void OnDragDrop(DragDropEvent e)
    {
        if (!TakesInventoryItems || (e.Payload is not ItemDragPayload item))
            return;

        ItemDropped?.Invoke(item.Slot);
        e.Handled = true;
    }

    public override void OnMouseScroll(MouseScrollEvent e)
    {
        if (!e.Handled && Scroll.WheelNotch(e.Delta))
            e.Handled = true;

        base.OnMouseScroll(e);
    }

    public override void Update(GameTime gameTime)
    {
        if (Dirty)
        {
            var line = Scroll.Offset;
            Rebuild(listCame: false);
            Scroll.ScrollTo(line);
        }

        //a tab whose list the NPC does not offer now is greyed out; the tab that shows stays as it is
        if (TabKinds is { } kinds)
            for (var i = 0; i < kinds.Length; i++)
                ShownTabs.SetTabEnabled(i, kinds[i] is { } kind && ((kind == ShownKind) || CanShow(kind)));

        base.Update(gameTime);
    }

    public override void Dispose()
    {
        Skills.SlotChanged -= MarkDirty;
        Skills.Cleared -= MarkDirty;
        Spells.SlotChanged -= MarkDirty;
        Spells.Cleared -= MarkDirty;
        Items.SlotChanged -= MarkDirty;
        Items.Cleared -= MarkDirty;

        base.Dispose();
    }

    protected override void LayOut(int width, int height)
    {
        var layout = MainHudLayout.NpcListIn(width, height);
        Layout = layout;

        Place(Tabs, layout.Tabs);
        Place(ShopTabs, layout.Tabs);
        Header.SetBounds(layout.Header);
        Bar.SetBounds(layout.Bar);
        EmptyHint.SetBounds(MainHudLayout.HintIn(layout.List));

        while (Rows.Count < layout.RowsShown * MainHudLayout.NPC_LIST_COLUMNS)
        {
            var row = new NpcListRow { Name = $"entry_{Rows.Count}" };
            row.Picked += entry => Picked?.Invoke(NpcListContent.RequestFor(ShownKind, TakesInventoryItems, entry));
            Rows.Add(row);
            AddChild(row);
        }

        for (var i = 0; i < Rows.Count; i++)
            Rows[i].SetBounds(layout.RowAt(i));

        ApplyMetrics();
        PlaceRows();
    }

    private MerchantListKind?[]? TabKinds
        => Mode switch
        {
            NpcListMode.Learn => LearnTabs,
            NpcListMode.Forget => ForgetTabs,
            _ when ShownKind == MerchantListKind.Sell => SellTabs,
            _ => null
        };

    //the strip of the tabs that show: Buy and Sell for a sell list, else Skill, Spell and Trait
    private TabStrip ShownTabs => ShownKind == MerchantListKind.Sell ? ShopTabs : Tabs;

    private void OnTabClicked(int index)
    {
        if (TabKinds is { } kinds && (index < kinds.Length) && kinds[index] is { } kind)
            TabRequested?.Invoke(kind);
    }

    private void MarkDirty() => Dirty = true;

    private void MarkDirty(byte slot) => Dirty = true;

    //the entries of the list; the items that a list of the player's items names are kept when it comes, and an entry whose
    //slot holds another item after a move leaves the list, so a pick does not offer an item that the server did not name
    private void Rebuild(bool listCame)
    {
        Dirty = false;
        Entries.Clear();

        var built = NpcListContent.Build(Body, Type, Skills, Spells, Items, Icons);

        if (listCame)
        {
            ListedItems.Clear();

            foreach (var entry in built)
                if (entry.Item is { } item)
                    ListedItems[entry.Slot] = item;
        }

        Entries.AddRange(TakesInventoryItems ? built.Where(entry => ListedItems.GetValueOrDefault(entry.Slot) == entry.Item) : built);

        ApplyMetrics();
        PlaceRows();
        EmptyHint.Visible = Entries.Count == 0;
    }

    private void ApplyMetrics()
    {
        if (Layout is { } layout)
            Scroll.SetMetrics((Entries.Count + MainHudLayout.NPC_LIST_COLUMNS - 1) / MainHudLayout.NPC_LIST_COLUMNS, layout.RowsShown);
    }

    //the tabs show for the learn and forget lists and for a sell list, with the tab of the list that shows selected; the
    //heading and the empty line name the mode
    private void ShowMode()
    {
        Tabs.Visible = (TabKinds is not null) && (ShownTabs == Tabs);
        ShopTabs.Visible = (TabKinds is not null) && (ShownTabs == ShopTabs);

        if (TabKinds is { } kinds)
            ShownTabs.SetSelected(Array.IndexOf(kinds, ShownKind));

        (Header.Text, EmptyHint.Text) = Mode switch
        {
            NpcListMode.Learn => ("Learn", "Nothing to learn here."),
            NpcListMode.Forget => ("Forget", "Nothing to forget."),
            _ when ShownKind == MerchantListKind.Sell => ("Sell", "Nothing to sell."),
            _ => ("Items", "No items.")
        };
    }

    //the entries fill each line from the left, from the first line that the scroll shows
    private void PlaceRows()
    {
        var first = Scroll.Offset * MainHudLayout.NPC_LIST_COLUMNS;

        for (var i = 0; i < Rows.Count; i++)
        {
            var index = first + i;
            Rows[i].Show(index < Entries.Count ? Entries[index] : null);
        }
    }
}
