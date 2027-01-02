#region
using Brigid.Controls.Generic;
using Brigid.Extensions;
using Brigid.Models;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>
///     The layout rectangles of the new HUD and its windows, in virtual px on the 640 × 480 screen (BRIG-127 D28, D36,
///     D37; the HUD layer of the HUD mockup in <c>loures</c>). The HUD, its panel host, the windows and the tests read the
///     positions here; a primitive or a row places its own parts.
/// </summary>
internal static class MainHudLayout
{
    /// <summary>The distance from the world edge to a panel, and between the two compact panels.</summary>
    public const int PANEL_INSET = 4;

    private const int SCREEN_WIDTH = ChaosGame.VIRTUAL_WIDTH;
    private const int SCREEN_HEIGHT = ChaosGame.VIRTUAL_HEIGHT;

    /// <summary>The middle of the screen: a button tooltip shows under a button above it, and over a button under it.</summary>
    public const int SCREEN_MIDDLE = SCREEN_HEIGHT / 2;
    private const int TOP_BAR_HEIGHT = 24;
    private const int EDGE = 4;
    private const int WORLD_HEIGHT = 347;

    public static readonly Rectangle TopBar = new(0, 0, SCREEN_WIDTH, TOP_BAR_HEIGHT);

    //the boxes of the top bar, from the left (D15, D17, D8)
    private const int BOX_TOP = 4;
    private const int BOX_HEIGHT = 17;
    private const int BOX_PAD = 2;
    private const int BOX_ICON = 13;
    private const int SECURE_ICON = 11;

    private const int BOX_GAP = 3;

    //each box starts after the one before it; the zone box takes the width that the others leave
    public static readonly Rectangle ServerBox = new(EDGE, BOX_TOP, 100, BOX_HEIGHT);
    public static readonly Rectangle GoldBox = After(ServerBox, 62);
    public static readonly Rectangle ClockBox = new(SCREEN_WIDTH - EDGE - 65, BOX_TOP, 65, BOX_HEIGHT);
    public static readonly Rectangle WeightBox = Before(ClockBox, 62);
    public static readonly Rectangle MailBox = Before(WeightBox, 34);
    public static readonly Rectangle ZoneBox = new(GoldBox.Right + BOX_GAP, BOX_TOP, MailBox.Left - BOX_GAP - (GoldBox.Right + BOX_GAP), BOX_HEIGHT);

    /// <summary>The width of a line of a HUD tooltip, and the space between a tooltip and its control.</summary>
    public const int TOOLTIP_TEXT_WIDTH = 220;

    public const int TOOLTIP_GAP = 3;

    private static Rectangle After(Rectangle box, int width) => new(box.Right + BOX_GAP, BOX_TOP, width, BOX_HEIGHT);

    private static Rectangle Before(Rectangle box, int width) => new(box.Left - BOX_GAP - width, BOX_TOP, width, BOX_HEIGHT);

    /// <summary>The place of icon <paramref name="index" /> from the left of a box, in the box.</summary>
    public static Rectangle BoxIconAt(int index) => new(BOX_PAD + index * (BOX_ICON + BOX_PAD), BOX_PAD, BOX_ICON, BOX_ICON);

    //the face centres its full ink (capitals and descenders) in the 12 px text cell. Most top bar text has no descender,
    //so the text area starts 1 px lower, to put the letters at the middle of the box
    private const int BOX_TEXT_DROP = 1;

    /// <summary>The text of a box, in the box: after its icon, or the full box less the padding.</summary>
    public static Rectangle BoxTextIn(Rectangle box, bool withIcon = true)
    {
        var left = withIcon ? 2 * BOX_PAD + BOX_ICON : 2 * BOX_PAD;

        return new Rectangle(left, BOX_TEXT_DROP, box.Width - left - 2 * BOX_PAD, box.Height - BOX_TEXT_DROP);
    }

    /// <summary>The TLS icon at the right of the server box, in the box.</summary>
    public static Rectangle SecureIconIn(Rectangle box)
        => new(box.Width - BOX_PAD - SECURE_ICON, (box.Height - SECURE_ICON) / 2, SECURE_ICON, SECURE_ICON);

    /// <summary>The server name, between the latency icon and the TLS icon, in the box.</summary>
    public static Rectangle ServerNameIn(Rectangle box)
    {
        var text = BoxTextIn(box);

        return text with { Width = text.Width - SECURE_ICON };
    }

    /// <summary>The game world: the viewport of the camera. The HUD draws nothing over it but the panels and the chat box.</summary>
    public static readonly Rectangle World = new(EDGE, TOP_BAR_HEIGHT, SCREEN_WIDTH - 2 * EDGE, WORLD_HEIGHT);

    public static readonly Rectangle LeftEdge = new(0, World.Top, EDGE, World.Height);
    public static readonly Rectangle RightEdge = new(World.Right, World.Top, EDGE, World.Height);
    public static readonly Rectangle BottomArea = new(0, World.Bottom, SCREEN_WIDTH, SCREEN_HEIGHT - World.Bottom);

    /// <summary>The full screen: the place of a maximized (H) panel (BRIG-153, D45).</summary>
    public static readonly Rectangle Screen = new(0, 0, SCREEN_WIDTH, SCREEN_HEIGHT);

    /// <summary>A large panel: the world area less the inset.</summary>
    public static readonly Rectangle LargePanel = new(
        World.X + PANEL_INSET,
        World.Y + PANEL_INSET,
        World.Width - 2 * PANEL_INSET,
        World.Height - 2 * PANEL_INSET);

    private static readonly int CompactWidth = (LargePanel.Width - PANEL_INSET) / 2;

    /// <summary>The compact panel on the left, where a second compact panel opens.</summary>
    public static readonly Rectangle CompactLeft = new(LargePanel.X, LargePanel.Y, CompactWidth, LargePanel.Height);

    /// <summary>The compact panel on the right, where one open compact panel is.</summary>
    public static readonly Rectangle CompactRight = new(LargePanel.Right - CompactWidth, LargePanel.Y, CompactWidth, LargePanel.Height);

    /// <summary>
    ///     The part of <paramref name="world" /> at the left of the right compact panel, for a popup that takes a drag from
    ///     the Inventory panel.
    /// </summary>
    public static Rectangle BesideRightPanel(Rectangle world) => world with { Width = CompactRight.X - world.X };

    //the Abilities window (BRIG-149, the approved wireframe), in the content of its panel: the tabs at the left of the
    //first line and the page arrows with the page number at its right; the filters of the Abilities tab on the second
    //line; then two columns of eight rows. The window lays out from the size of its content, and the rows come closer
    //when the height is short
    public const int ABILITY_TAB_WIDTH = 82;
    private const int ABILITY_TAB_HEIGHT = ButtonTiers.NORMAL;
    public const int ABILITY_ICON = 32;
    private const int ABILITY_FILTER_TOP = ABILITY_TAB_HEIGHT + 2;
    private const int ABILITY_LIST_TOP = ABILITY_FILTER_TOP + 18;
    public const int ABILITY_ARROW = ButtonTiers.SMALL;
    private const int ABILITY_PAGE_NUMBER = 34;

    /// <summary>The parts of the Abilities window in a content of <paramref name="width" /> by <paramref name="height" />.</summary>
    public static AbilitiesLayout AbilitiesIn(int width, int height)
    {
        var next = new Rectangle(width - ABILITY_ARROW, (ABILITY_TAB_HEIGHT - ABILITY_ARROW) / 2, ABILITY_ARROW, ABILITY_ARROW);
        var number = new Rectangle(next.X - ABILITY_PAGE_NUMBER, 0, ABILITY_PAGE_NUMBER, ABILITY_TAB_HEIGHT);
        var previous = next with { X = number.X - ABILITY_ARROW };
        var unlearnedBox = new Rectangle(0, ABILITY_FILTER_TOP + 1, 14, 14);
        var unlearnedLabel = new Rectangle(unlearnedBox.Right + 3, ABILITY_FILTER_TOP, 60, 16);
        var learnedBox = unlearnedBox with { X = unlearnedLabel.Right + 6 };
        var learnedLabel = unlearnedLabel with { X = learnedBox.Right + 3, Width = 52 };

        //eight rows of 33 px as in the wireframe, else as close as the height needs, and never under the icon
        var pitch = Math.Clamp((height - ABILITY_LIST_TOP) / Windows.AbilityList.ROWS, ABILITY_ICON, ABILITY_ICON + 1);

        return new AbilitiesLayout(
            new Rectangle(0, 0, 2 * ABILITY_TAB_WIDTH + 4, ABILITY_TAB_HEIGHT),
            previous,
            number,
            next,
            unlearnedBox,
            unlearnedLabel,
            learnedBox,
            learnedLabel,
            new Rectangle(0, ABILITY_FILTER_TOP, width, height - ABILITY_FILTER_TOP),
            ABILITY_LIST_TOP,
            pitch,
            width / 2);
    }

    //the Inventory window (BRIG-186, the wireframe of 2026-11-18), in the content of its panel: one row with Q and the
    //currency button at the left, the icon of the weight and the box of the weight, the box of the gold and the gold bag, and C, H and E at the right; then
    //a grid of 8 by 8 slots of 32 px that fills the rest of the content, at the widest pitch that fits
    public const int INVENTORY_COLUMNS = 8;
    public const int INVENTORY_ROWS = 8;
    public const int INVENTORY_SLOT = 32;

    /// <summary>The pitch of the item grids that scroll (the movable inventory, the Merchant's Sell grid, the Vault's icon view, the Trade window): a 32 px slot and a 1 px gap.</summary>
    public const int ITEM_GRID_PITCH = 33;
    public const int INVENTORY_BUTTON_WIDTH = 18;
    public const int INVENTORY_BUTTON_HEIGHT = ButtonTiers.SMALL;
    private const int INVENTORY_LINE = 16;
    private const int INVENTORY_LINE_GAP = 2;
    private const int INVENTORY_GRID_TOP = INVENTORY_LINE + INVENTORY_LINE_GAP;
    private const int INVENTORY_BUTTON_GAP = 2;
    private const int INVENTORY_GAP = 6;

    //the weight and the gold are each in a sunk box, with this space between its end and its text
    private const int INVENTORY_BOX_PAD = 3;
    private const int INVENTORY_BOX_GAP = 3;
    //the widest gold, 4,294,967,295, in the widest face at the largest scale is 84 px; the weight takes the rest
    public const int INVENTORY_GOLD_WIDTH = 84;

    //the box of the gold at the right end, as wide as the widest gold, then the icon of the weight at the left end and its
    //box in the space that is left
    private static InventoryLine InventoryLineIn(int left, int right, int y)
    {
        var goldBox = new Rectangle(right - INVENTORY_GOLD_WIDTH - 2 * INVENTORY_BOX_PAD, y, INVENTORY_GOLD_WIDTH + 2 * INVENTORY_BOX_PAD, INVENTORY_LINE);
        var weightIcon = new Rectangle(left, y + (INVENTORY_LINE - INVENTORY_BUTTON_HEIGHT) / 2, INVENTORY_BUTTON_WIDTH, INVENTORY_BUTTON_HEIGHT);
        var weightLeft = weightIcon.Right + INVENTORY_BUTTON_GAP;
        var weightBox = new Rectangle(weightLeft, y, Math.Max(0, goldBox.X - INVENTORY_BOX_GAP - weightLeft), INVENTORY_LINE);

        return new InventoryLine(
            weightIcon,
            weightBox,
            weightBox with { X = weightBox.X + INVENTORY_BOX_PAD, Width = Math.Max(0, weightBox.Width - 2 * INVENTORY_BOX_PAD) },
            goldBox,
            new Rectangle(goldBox.X + INVENTORY_BOX_PAD, y, INVENTORY_GOLD_WIDTH, INVENTORY_LINE));
    }

    /// <summary>The parts of the Inventory window in a content of <paramref name="width" /> by <paramref name="height" />.</summary>
    public static InventoryLayout InventoryIn(int width, int height)
    {
        var buttonY = (INVENTORY_LINE - INVENTORY_BUTTON_HEIGHT) / 2;
        var questItems = new Rectangle(0, buttonY, INVENTORY_BUTTON_WIDTH, INVENTORY_BUTTON_HEIGHT);
        var currency = questItems with { X = questItems.Right + INVENTORY_BUTTON_GAP };

        var end = questItems with { X = width - INVENTORY_BUTTON_WIDTH };
        var home = end with { X = end.X - INVENTORY_BUTTON_GAP - INVENTORY_BUTTON_WIDTH };
        var compact = home with { X = home.X - INVENTORY_BUTTON_GAP - INVENTORY_BUTTON_WIDTH };

        var goldBag = compact with { X = compact.X - INVENTORY_BUTTON_GAP - INVENTORY_BUTTON_WIDTH };
        var line = InventoryLineIn(currency.Right + INVENTORY_BOX_GAP, goldBag.X - INVENTORY_BUTTON_GAP, 0);

        //the grid is one gap narrower than its pitches: the last slot has no gap after it
        var gridHeight = height - INVENTORY_GRID_TOP;
        var fitAcross = (width - INVENTORY_SLOT) / (INVENTORY_COLUMNS - 1);
        var fitDown = (gridHeight - INVENTORY_SLOT) / (INVENTORY_ROWS - 1);
        var pitch = Math.Max(INVENTORY_SLOT, Math.Min(fitAcross, fitDown));
        var gridWidth = (INVENTORY_COLUMNS - 1) * pitch + INVENTORY_SLOT;
        var gridLeft = Math.Max(0, (width - gridWidth) / 2);

        return new InventoryLayout(
            questItems, currency, line, goldBag, compact, home, end, gridLeft, INVENTORY_GRID_TOP, pitch,
            new Rectangle(width - MOVABLE_INVENTORY_SCROLL_WIDTH, INVENTORY_GRID_TOP, MOVABLE_INVENTORY_SCROLL_WIDTH, gridHeight),
            INVENTORY_ROWS,
            Rectangle.Empty,
            new Rectangle(0, INVENTORY_GRID_TOP, width - MOVABLE_INVENTORY_SCROLL_WIDTH - MOVABLE_INVENTORY_SCROLL_GAP, gridHeight));
    }

    //the Merchant window (BRIG-198, the Merchant (Buy) and (Sell) layers), in the content of its panel: the Buy and Sell
    //tabs; for Buy, the category column (tabs) and the stock rows of 17 px (icon, name, price), each with a slim bar; for
    //Sell, the grid of the items that the player sold to the merchant
    public const int MERCHANT_ROW = 17;
    public const int MERCHANT_CATEGORY_ROW = ButtonTiers.NORMAL;
    public const int MERCHANT_TAB_WIDTH = 56;
    private const int MERCHANT_TAB_HEIGHT = ButtonTiers.SMALL;
    private const int MERCHANT_TAB_GAP = 4;
    private const int MERCHANT_HEADER_TOP = MERCHANT_TAB_HEIGHT + 4;
    private const int MERCHANT_HEADER = 14;
    private const int MERCHANT_LIST_TOP = MERCHANT_HEADER_TOP + MERCHANT_HEADER + 2;
    private const int MERCHANT_CATEGORY_WIDTH = 80;
    private const int MERCHANT_BAR = 8;
    private const int MERCHANT_BAR_GAP = 2;
    private const int MERCHANT_COLUMN_GAP = 4;
    public const int MERCHANT_SOLD_COLUMNS = 8;
    public const int MERCHANT_SOLD_PITCH = ITEM_GRID_PITCH;

    /// <summary>The line of a list's empty text, such as "Nothing to learn here.": one row at the middle of <paramref name="list" />.</summary>
    public static Rectangle HintIn(Rectangle list) => new(list.X, list.Y + list.Height / 2 - MERCHANT_ROW / 2, list.Width, MERCHANT_ROW);

    /// <summary>The parts of the Merchant window in a content of <paramref name="width" /> by <paramref name="height" />.</summary>
    public static MerchantLayout MerchantIn(int width, int height)
    {
        var buy = new Rectangle(0, 0, MERCHANT_TAB_WIDTH, MERCHANT_TAB_HEIGHT);
        var sell = buy with { X = buy.Right + MERCHANT_TAB_GAP };
        var listHeight = height - MERCHANT_LIST_TOP;
        var browser = BrowserIn(width, height, MERCHANT_HEADER_TOP, MERCHANT_LIST_TOP);
        var soldHeader = new Rectangle(0, MERCHANT_HEADER_TOP, width, MERCHANT_HEADER);

        var soldWidth = (MERCHANT_SOLD_COLUMNS - 1) * MERCHANT_SOLD_PITCH + INVENTORY_SLOT;
        var soldLeft = Math.Max(0, (width - soldWidth) / 2);
        var soldRows = Math.Max(1, (listHeight - INVENTORY_SLOT) / MERCHANT_SOLD_PITCH + 1);

        return new MerchantLayout(
            buy,
            sell,
            browser,
            soldHeader,
            soldLeft,
            MERCHANT_LIST_TOP,
            soldRows,
            new Rectangle(0, MERCHANT_LIST_TOP + listHeight / 2 - MERCHANT_HEADER / 2, width, MERCHANT_HEADER));
    }

    //the Vault window (BRIG-198, the Bank list and icon views), in the content of its panel: the filter field and the
    //gold in the vault on the first line; then the category column and the items, as rows of 17 px or a grid of item
    //slots, each with a slim scroll bar
    private const int VAULT_LINE = MERCHANT_ROW;
    public const int VAULT_GOLD_WIDTH = 96;
    private const int VAULT_GAP = 4;
    private const int VAULT_HEADER_TOP = VAULT_LINE + 2;
    private const int VAULT_LIST_TOP = VAULT_HEADER_TOP + MERCHANT_HEADER + 2;

    /// <summary>The parts of the Vault window in a content of <paramref name="width" /> by <paramref name="height" />.</summary>
    public static VaultLayout VaultIn(int width, int height)
    {
        var gold = new Rectangle(width - VAULT_GOLD_WIDTH, 0, VAULT_GOLD_WIDTH, VAULT_LINE);
        var filter = new Rectangle(0, 0, Math.Max(0, gold.X - VAULT_GAP), VAULT_LINE);

        return new VaultLayout(filter, gold, BrowserIn(width, height, VAULT_HEADER_TOP, VAULT_LIST_TOP));
    }

    //the NPC list window (BRIG-198, the trainer wireframe), in the content of its panel: the Skill, Spell and Trait tabs,
    //the heading, and two columns of rows (a 32 px icon and the name) at a 38 px pitch, with a slim scroll bar
    public const int NPC_LIST_COLUMNS = 2;
    public const int NPC_LIST_ROW = 32;
    public const int NPC_LIST_PITCH = 38;
    private const int NPC_LIST_COLUMN_GAP = 4;

    /// <summary>The width of a tab in a compact window with at most three tabs.</summary>
    public const int WIDE_TAB_WIDTH = 96;
    public const int WIDE_TAB_GAP = 4;

    //the Community window (BRIG-154), from the layer "(A/B) Quest Log and Social": the tabs, the row of the Friends, Family
    //and Ignore buttons, the status drop-down, the filter row, and the world list down to the bottom
    public const int COMMUNITY_TAB_WIDTH = 73;
    public const int COMMUNITY_TAB_GAP = 2;
    private const int COMMUNITY_TAB_HEIGHT = ButtonTiers.NORMAL;
    public const int COMMUNITY_GAP = 4;
    public const int COMMUNITY_BUTTON_WIDTH = 74;
    private const int COMMUNITY_BUTTON_ROW = ButtonTiers.NORMAL;
    public const int COMMUNITY_STATUS_ROW = 16;
    public const int COMMUNITY_FILTER_ROW = ButtonTiers.NORMAL;
    public const int COMMUNITY_STATUS_WIDTH = 144;
    public const int COMMUNITY_CLASS_WIDTH = 120;
    public const int COMMUNITY_LEVEL_WIDTH = 30;
    public const int COMMUNITY_DASH_WIDTH = 14;
    public const int COMMUNITY_CLEAR_WIDTH = 24;
    public const int COMMUNITY_LIST_ROW = 14;

    /// <summary>The parts of the Community window in a content of <paramref name="width" /> by <paramref name="height" />.</summary>
    public static CommunityLayout CommunityIn(int width, int height)
    {
        var tabs = new Rectangle(0, 0, 4 * COMMUNITY_TAB_WIDTH + 3 * COMMUNITY_TAB_GAP, COMMUNITY_TAB_HEIGHT);
        var page = new Rectangle(0, tabs.Bottom + COMMUNITY_GAP, width, height - tabs.Bottom - COMMUNITY_GAP);

        var buttonsY = page.Y;
        Rectangle Button(int index) => new(index * (COMMUNITY_BUTTON_WIDTH + COMMUNITY_GAP), buttonsY, COMMUNITY_BUTTON_WIDTH, COMMUNITY_BUTTON_ROW);

        var status = new Rectangle(0, buttonsY + COMMUNITY_BUTTON_ROW + COMMUNITY_GAP, COMMUNITY_STATUS_WIDTH, COMMUNITY_STATUS_ROW);

        var filterY = status.Bottom + COMMUNITY_GAP;
        var classFilter = new Rectangle(0, filterY, COMMUNITY_CLASS_WIDTH, COMMUNITY_FILTER_ROW);
        var lowest = new Rectangle(classFilter.Right + 2 * COMMUNITY_GAP, filterY, COMMUNITY_LEVEL_WIDTH, COMMUNITY_FILTER_ROW);
        var dash = new Rectangle(lowest.Right, filterY, COMMUNITY_DASH_WIDTH, COMMUNITY_FILTER_ROW);
        var highest = new Rectangle(dash.Right, filterY, COMMUNITY_LEVEL_WIDTH, COMMUNITY_FILTER_ROW);
        var clear = new Rectangle(highest.Right + 2 * COMMUNITY_GAP, filterY, COMMUNITY_CLEAR_WIDTH, COMMUNITY_FILTER_ROW);
        var apply = new Rectangle(clear.Right + COMMUNITY_GAP, filterY, width - clear.Right - COMMUNITY_GAP, COMMUNITY_FILTER_ROW);

        var listTop = filterY + COMMUNITY_FILTER_ROW + COMMUNITY_GAP;
        var list = new Rectangle(0, listTop, width, height - listTop);

        return new CommunityLayout(tabs, page, [Button(0), Button(1), Button(2)], status, classFilter, lowest, dash, highest, clear, apply, list, NationIn(page));
    }

    //the Nation tab (BRIG-221), from the layer "(A/B) Quest Log and Nation": the emblem at the top left, and beside it the
    //name of the nation and the rows Standing and Home Inn
    private const int NATION_EMBLEM = 80;
    private const int NATION_LABEL_WIDTH = 65;
    private const int NATION_FIELD = 16;
    public const int NATION_ROW = 22;

    private static NationLayout NationIn(Rectangle page)
    {
        var emblem = new Rectangle(page.X, page.Y, NATION_EMBLEM, NATION_EMBLEM);
        var left = emblem.Right + COMMUNITY_GAP;
        var valueLeft = left + NATION_LABEL_WIDTH + COMMUNITY_GAP;

        return new NationLayout(
            emblem,
            new Rectangle(left, page.Y, page.Right - left, NATION_FIELD),
            new Rectangle(left, page.Y + NATION_ROW, NATION_LABEL_WIDTH, NATION_FIELD),
            new Rectangle(valueLeft, page.Y + NATION_ROW, page.Right - valueLeft, NATION_FIELD));
    }

    /// <summary>The parts of the NPC list window in a content of <paramref name="width" /> by <paramref name="height" />.</summary>
    public static NpcListLayout NpcListIn(int width, int height)
    {
        var tabs = new Rectangle(0, 0, 3 * MERCHANT_TAB_WIDTH + 2 * MERCHANT_TAB_GAP, MERCHANT_TAB_HEIGHT);
        var header = new Rectangle(0, MERCHANT_HEADER_TOP, width, MERCHANT_HEADER);
        var listHeight = height - MERCHANT_LIST_TOP;
        var bar = new Rectangle(width - MERCHANT_BAR, MERCHANT_LIST_TOP, MERCHANT_BAR, listHeight);
        var list = new Rectangle(0, MERCHANT_LIST_TOP, bar.X - MERCHANT_BAR_GAP, listHeight);
        var columnWidth = (list.Width - (NPC_LIST_COLUMNS - 1) * NPC_LIST_COLUMN_GAP) / NPC_LIST_COLUMNS;
        var rows = Math.Max(1, (listHeight - NPC_LIST_ROW) / NPC_LIST_PITCH + 1);

        return new NpcListLayout(tabs, header, list, bar, columnWidth + NPC_LIST_COLUMN_GAP, columnWidth, rows);
    }

    //the category column and the entries of an NPC's item list, from the headings at headerTop and the lists at listTop
    private static StockBrowserParts BrowserIn(int width, int height, int headerTop, int listTop)
    {
        var listHeight = height - listTop;
        var categoryList = new Rectangle(0, listTop, MERCHANT_CATEGORY_WIDTH, listHeight);
        var categoryBar = new Rectangle(categoryList.Right + MERCHANT_BAR_GAP, listTop, MERCHANT_BAR, listHeight);
        var itemBar = new Rectangle(width - MERCHANT_BAR, listTop, MERCHANT_BAR, listHeight);
        var itemLeft = categoryBar.Right + MERCHANT_COLUMN_GAP;
        var itemList = new Rectangle(itemLeft, listTop, itemBar.X - MERCHANT_BAR_GAP - itemLeft, listHeight);

        return new StockBrowserParts(
            new Rectangle(0, headerTop, categoryBar.Right, MERCHANT_HEADER),
            new Rectangle(itemLeft, headerTop, width - itemLeft, MERCHANT_HEADER),
            categoryList,
            categoryBar,
            itemList,
            itemBar);
    }

    //the movable inventory window (BRIG-186, the wireframe of 2026-11-18), in the inside of its frame, title row included:
    //the window's X and dock button at the left end of the title row, then Q and the currency button, the title in the
    //middle, and the view button (BRIG-220), C, H and E at the right; a grid of 8 columns with 4 rows showing at a 33 px pitch, and the slim scroll bar
    //beside it; and a bottom line with the weight icon and the weight, the gold and the gold bag under the grid
    public const int MOVABLE_INVENTORY_ROWS_SHOWN = 4;
    public const int MOVABLE_INVENTORY_PITCH = ITEM_GRID_PITCH;
    public const int MOVABLE_INVENTORY_SCROLL_WIDTH = 8;
    private const int MOVABLE_INVENTORY_SCROLL_GAP = 3;
    private const int MOVABLE_INVENTORY_GRID_WIDTH = (INVENTORY_COLUMNS - 1) * MOVABLE_INVENTORY_PITCH + INVENTORY_SLOT;
    private const int MOVABLE_INVENTORY_GRID_HEIGHT = (MOVABLE_INVENTORY_ROWS_SHOWN - 1) * MOVABLE_INVENTORY_PITCH + INVENTORY_SLOT;
    private const int MOVABLE_INVENTORY_WINDOW_BUTTONS = 2 * HudFloatingWindow.TITLE_BUTTON_SIZE + INVENTORY_BUTTON_GAP;

    /// <summary>The size of the inside of the movable inventory window, title row included.</summary>
    public static readonly Point MovableInventorySize = new(
        MOVABLE_INVENTORY_GRID_WIDTH + MOVABLE_INVENTORY_SCROLL_GAP + MOVABLE_INVENTORY_SCROLL_WIDTH,
        INVENTORY_GRID_TOP + MOVABLE_INVENTORY_GRID_HEIGHT + INVENTORY_LINE_GAP + INVENTORY_LINE);

    /// <summary>The parts of the movable inventory window in an inside of <paramref name="width" /> by <paramref name="height" />.</summary>
    public static InventoryLayout MovableInventoryIn(int width, int height)
    {
        var buttonY = (INVENTORY_LINE - INVENTORY_BUTTON_HEIGHT) / 2;
        var questItems = new Rectangle(MOVABLE_INVENTORY_WINDOW_BUTTONS + INVENTORY_GAP, buttonY, INVENTORY_BUTTON_WIDTH, INVENTORY_BUTTON_HEIGHT);
        var currency = questItems with { X = questItems.Right + INVENTORY_BUTTON_GAP };

        var end = questItems with { X = width - INVENTORY_BUTTON_WIDTH };
        var home = end with { X = end.X - INVENTORY_BUTTON_GAP - INVENTORY_BUTTON_WIDTH };
        var compact = home with { X = home.X - INVENTORY_BUTTON_GAP - INVENTORY_BUTTON_WIDTH };
        var view = compact with { X = compact.X - INVENTORY_BUTTON_GAP - INVENTORY_BUTTON_WIDTH };

        var scrollBar = new Rectangle(
            MOVABLE_INVENTORY_GRID_WIDTH + MOVABLE_INVENTORY_SCROLL_GAP,
            INVENTORY_GRID_TOP,
            MOVABLE_INVENTORY_SCROLL_WIDTH,
            MOVABLE_INVENTORY_GRID_HEIGHT);

        var lineY = height - INVENTORY_LINE;
        var goldBag = new Rectangle(
            MOVABLE_INVENTORY_GRID_WIDTH - INVENTORY_BUTTON_WIDTH,
            lineY + (INVENTORY_LINE - INVENTORY_BUTTON_HEIGHT) / 2,
            INVENTORY_BUTTON_WIDTH,
            INVENTORY_BUTTON_HEIGHT);
        var line = InventoryLineIn(0, goldBag.X - INVENTORY_BUTTON_GAP, lineY);

        return new InventoryLayout(
            questItems,
            currency,
            line,
            goldBag,
            compact,
            home,
            end,
            0,
            INVENTORY_GRID_TOP,
            MOVABLE_INVENTORY_PITCH,
            scrollBar,
            MOVABLE_INVENTORY_ROWS_SHOWN,
            view,
            new Rectangle(0, INVENTORY_GRID_TOP, MOVABLE_INVENTORY_GRID_WIDTH, MOVABLE_INVENTORY_GRID_HEIGHT));
    }

    /// <summary>
    ///     The space that the title of the movable inventory window keeps clear at each end of its title row: the widest
    ///     end, the window's X and dock button with Q and the currency button at the left, or the view button, C, H and E at the right.
    /// </summary>
    public static int MovableInventoryTitleClear
    {
        get
        {
            var layout = MovableInventoryIn(MovableInventorySize.X, MovableInventorySize.Y);

            return Math.Max(layout.Currency.Right, MovableInventorySize.X - layout.View.X) + INVENTORY_GAP;
        }
    }

    //the Trade window (BRIG-199, the wireframe "(T) Trade"), in the inside of its frame, title row included: the title
    //row, then two columns, yours at the left and the other player's at the right. Each column has the name, a grid of 5
    //columns with 4 rows showing at the pitch of the movable inventory and a slim scroll bar beside it, and the gold line.
    //Under your column, Accept and Cancel; under the other column, whether the other player accepted. The Gold button is
    //at the right of your gold line. The window is fixed at the top of the world, and the movable inventory opens under it
    public const int TRADE_COLUMNS = 5;
    public const int TRADE_ROWS_SHOWN = 4;
    public const int TRADE_PITCH = MOVABLE_INVENTORY_PITCH;
    public const int TRADE_BUTTON_WIDTH = 56;
    private const int TRADE_BUTTON_HEIGHT = ButtonTiers.NORMAL;
    public const int TRADE_GOLD_BUTTON_WIDTH = 40;
    private const int TRADE_GOLD_BUTTON_HEIGHT = ButtonTiers.SMALL;
    public const int TRADE_MARK = 16;
    private const int TRADE_GRID_WIDTH = (TRADE_COLUMNS - 1) * TRADE_PITCH + INVENTORY_SLOT;
    private const int TRADE_GRID_HEIGHT = (TRADE_ROWS_SHOWN - 1) * TRADE_PITCH + INVENTORY_SLOT;
    private const int TRADE_COLUMN_WIDTH = TRADE_GRID_WIDTH + MOVABLE_INVENTORY_SCROLL_GAP + MOVABLE_INVENTORY_SCROLL_WIDTH;
    private const int TRADE_NAME_TOP = INVENTORY_GRID_TOP;
    private const int TRADE_GOLD_ICON = 16;
    private const int TRADE_TEXT_GAP = 2;
    private const int TRADE_GRID_TOP = TRADE_NAME_TOP + INVENTORY_LINE + INVENTORY_LINE_GAP;
    private const int TRADE_GOLD_TOP = TRADE_GRID_TOP + TRADE_GRID_HEIGHT + INVENTORY_LINE_GAP;
    private const int TRADE_BUTTON_TOP = TRADE_GOLD_TOP + INVENTORY_LINE + 2 * INVENTORY_LINE_GAP;
    private const int TRADE_WORLD_GAP = 4;

    /// <summary>The size of the inside of the Trade window, title row included.</summary>
    public static readonly Point TradeSize = new(2 * TRADE_COLUMN_WIDTH + INVENTORY_GAP, TRADE_BUTTON_TOP + TRADE_BUTTON_HEIGHT);

    /// <summary>The parts of the Trade window in an inside of <paramref name="width" /> by <paramref name="height" />.</summary>
    public static TradeLayout TradeIn(int width, int height)
    {
        var goldButtonX = TRADE_GRID_WIDTH - TRADE_GOLD_BUTTON_WIDTH;
        var mine = TradeColumnAt(0, goldButtonX - TRADE_TEXT_GAP);
        var theirX = width - TRADE_COLUMN_WIDTH;
        var theirs = TradeColumnAt(theirX, theirX + TRADE_GRID_WIDTH);
        var buttonTop = height - TRADE_BUTTON_HEIGHT;
        var accept = new Rectangle(mine.Grid.X, buttonTop, TRADE_BUTTON_WIDTH, TRADE_BUTTON_HEIGHT);
        var cancel = accept with { X = mine.Grid.Right - TRADE_BUTTON_WIDTH };
        var goldButton = new Rectangle(goldButtonX, TRADE_GOLD_TOP + (INVENTORY_LINE - TRADE_GOLD_BUTTON_HEIGHT) / 2, TRADE_GOLD_BUTTON_WIDTH, TRADE_GOLD_BUTTON_HEIGHT);
        var theirMark = new Rectangle(theirs.Grid.Right - TRADE_MARK, buttonTop + (TRADE_BUTTON_HEIGHT - TRADE_MARK) / 2, TRADE_MARK, TRADE_MARK);
        var theirText = new Rectangle(theirs.Grid.X, buttonTop, theirMark.X - TRADE_TEXT_GAP - theirs.Grid.X, TRADE_BUTTON_HEIGHT);

        return new TradeLayout(mine, theirs, accept, cancel, goldButton, theirMark, theirText);
    }

    /// <summary>The place of a Trade window of <paramref name="size" />: centred at the top of the world.</summary>
    public static Point TradePlace(Point size) => new(World.X + (World.Width - size.X) / 2, World.Y + TRADE_WORLD_GAP);

    /// <summary>
    ///     The place of the movable inventory of <paramref name="inventorySize" /> during a trade: centred under the Trade
    ///     window at <paramref name="trade" />. It can cover the bottom area of the HUD.
    /// </summary>
    public static Point TradeInventoryPlace(Rectangle trade, Point inventorySize)
        => new(trade.Center.X - inventorySize.X / 2, trade.Bottom + TRADE_WORLD_GAP);

    //one column of the Trade window at x: the name over the grid, the grid and its bar, and the gold line with its coin,
    //which ends at goldRight
    private static TradeColumnLayout TradeColumnAt(int x, int goldRight)
    {
        var grid = new Rectangle(x, TRADE_GRID_TOP, TRADE_GRID_WIDTH, TRADE_GRID_HEIGHT);
        var bar = new Rectangle(grid.Right + MOVABLE_INVENTORY_SCROLL_GAP, TRADE_GRID_TOP, MOVABLE_INVENTORY_SCROLL_WIDTH, TRADE_GRID_HEIGHT);
        var goldIcon = new Rectangle(x, TRADE_GOLD_TOP, TRADE_GOLD_ICON, TRADE_GOLD_ICON);
        var gold = new Rectangle(goldIcon.Right + TRADE_TEXT_GAP, TRADE_GOLD_TOP, goldRight - goldIcon.Right - TRADE_TEXT_GAP, INVENTORY_LINE);

        return new TradeColumnLayout(new Rectangle(x, TRADE_NAME_TOP, TRADE_GRID_WIDTH, INVENTORY_LINE), grid, bar, goldIcon, gold);
    }

    /// <summary>The place of the slot at <paramref name="index" /> of a grid at <paramref name="origin" />: across each row of <paramref name="columns" />, from the top left, at <paramref name="pitch" />.</summary>
    public static Rectangle GridSlot(Point origin, int columns, int pitch, int index)
        => new(origin.X + index % columns * pitch, origin.Y + index / columns * pitch, INVENTORY_SLOT, INVENTORY_SLOT);

    //the Equipment window (BRIG-151, the approved wireframe), in the content of its panel: slots of 32 px at a 34 px
    //pitch around the character model (three above it, five at each side, three below it), the bottom row of five under
    //them, and Personal View at the right, the full height. The slots have fixed places: a compact panel has one content
    //size under any theme (D37), and the slots end at 282 px of its 311
    public const int EQUIPMENT_SLOT = 32;
    public const int EQUIPMENT_PITCH = EQUIPMENT_SLOT + 2;
    private const int EQUIPMENT_ROW_GAP = 12;
    private const int EQUIPMENT_STATS_GAP = 8;

    /// <summary>The width of the slots and the model, from the left column to the right column.</summary>
    public const int EQUIPMENT_SLOTS_WIDTH = 5 * EQUIPMENT_PITCH - (EQUIPMENT_PITCH - EQUIPMENT_SLOT);

    /// <summary>The parts of the Equipment window in a content of <paramref name="width" /> by <paramref name="height" />.</summary>
    public static EquipmentLayout EquipmentIn(int width, int height)
    {
        Rectangle At(int column, int row) => new(column * EQUIPMENT_PITCH, row * EQUIPMENT_PITCH, EQUIPMENT_SLOT, EQUIPMENT_SLOT);

        var slots = new List<Rectangle>(Windows.EquipmentSlots.All.Length);

        //above the model, then the left column, then the right column, then below the model
        for (var column = 1; column <= 3; column++)
            slots.Add(At(column, 0));

        for (var row = 1; row <= 5; row++)
            slots.Add(At(0, row));

        for (var row = 1; row <= 5; row++)
            slots.Add(At(4, row));

        for (var column = 1; column <= 3; column++)
            slots.Add(At(column, 6));

        //the bottom row, under the rest with a wider gap
        var bottom = 7 * EQUIPMENT_PITCH + EQUIPMENT_ROW_GAP;

        for (var column = 0; column < 5; column++)
            slots.Add(new Rectangle(column * EQUIPMENT_PITCH, bottom, EQUIPMENT_SLOT, EQUIPMENT_SLOT));

        var model = new Rectangle(EQUIPMENT_PITCH, EQUIPMENT_PITCH, 3 * EQUIPMENT_PITCH - 2, 5 * EQUIPMENT_PITCH - 2);
        var statsLeft = EQUIPMENT_SLOTS_WIDTH + EQUIPMENT_STATS_GAP;
        var stats = new Rectangle(statsLeft, 0, Math.Max(0, width - statsLeft), height);

        return new EquipmentLayout(slots, model, stats);
    }

    //the Details window (BRIG-151, the approved wireframe), in the content of its panel: seven rows of a label and a
    //value at the top left, the portrait at the top right, the profile text the full width under them, and at the bottom
    //the stat raise at the left and the Activity Log at the right. The parts have fixed places: a compact panel has one
    //content size under any theme (D37)
    public const int DETAILS_FIELDS = 7;
    public const int DETAILS_ROW = 16;
    public const int DETAILS_PORTRAIT = 96;

    /// <summary>The profile text box, the full width of a compact content; the profile text editor takes this size.</summary>
    public const int DETAILS_PROFILE_WIDTH = 298;
    public const int DETAILS_PROFILE_HEIGHT = 66;
    public const int DETAILS_ARROW = 14;
    public const int DETAILS_ARROW_GAP = 2;
    public const int DETAILS_STAT_PITCH = 17;
    public const int DETAILS_BOX_PAD = 3;
    public const int DETAILS_STAT_LABEL = 30;
    public const int DETAILS_STAT_VALUE = 38;
    public const int DETAILS_ACTIVITY_LINE = 14;
    public const int DETAILS_CONFIRM_WIDTH = 50;
    private const int DETAILS_CONFIRM_HEIGHT = ButtonTiers.NORMAL;
    private const int DETAILS_LABEL = 58;
    private const int DETAILS_GAP = 4;
    private const int DETAILS_STATS_WIDTH = 104;

    /// <summary>The parts of the Details window in a content of <paramref name="width" /> by <paramref name="height" />.</summary>
    public static DetailsLayout DetailsIn(int width, int height)
    {
        var portrait = new Rectangle(width - DETAILS_PORTRAIT, 0, DETAILS_PORTRAIT, DETAILS_PORTRAIT);
        var valueLeft = DETAILS_LABEL + DETAILS_GAP;
        var valueWidth = portrait.X - DETAILS_GAP - valueLeft;
        var labels = new Rectangle[DETAILS_FIELDS];
        var values = new Rectangle[DETAILS_FIELDS];

        for (var i = 0; i < DETAILS_FIELDS; i++)
        {
            labels[i] = new Rectangle(0, i * DETAILS_ROW, DETAILS_LABEL, DETAILS_ROW);
            values[i] = new Rectangle(valueLeft, i * DETAILS_ROW, valueWidth, DETAILS_ROW);
        }

        var profile = new Rectangle(0, DETAILS_FIELDS * DETAILS_ROW + DETAILS_GAP, DETAILS_PROFILE_WIDTH, DETAILS_PROFILE_HEIGHT);
        var lowerTop = profile.Bottom + 2 * DETAILS_GAP;
        var stats = new Rectangle(0, lowerTop, DETAILS_STATS_WIDTH, height - lowerTop);
        var activity = new Rectangle(stats.Right + 2 * DETAILS_GAP, lowerTop, width - stats.Right - 2 * DETAILS_GAP, height - lowerTop);
        var confirm = new Rectangle(
            stats.Right - DETAILS_BOX_PAD - DETAILS_CONFIRM_WIDTH,
            stats.Bottom - DETAILS_BOX_PAD - DETAILS_CONFIRM_HEIGHT,
            DETAILS_CONFIRM_WIDTH,
            DETAILS_CONFIRM_HEIGHT);
        var remaining = new Rectangle(stats.X + DETAILS_BOX_PAD, confirm.Y, confirm.X - stats.X - 2 * DETAILS_BOX_PAD, DETAILS_CONFIRM_HEIGHT);

        return new DetailsLayout(labels, values, portrait, profile, stats, activity, remaining, confirm);
    }

    //the Inspect window (BRIG-196, the layer "(A/B) Inspect and Reputation"): the slots and the model of the Equipment
    //window at the left, and at the right the portrait, the field rows of Details (a label beside its value) and the
    //profile text under them; the legend and group buttons are in the title row of the panel
    public const int INSPECT_LABEL = 44;
    private const int INSPECT_GAP = 4;

    /// <summary>The parts of the Inspect window in a content of <paramref name="width" /> by <paramref name="height" />.</summary>
    public static InspectLayout InspectIn(int width, int height)
    {
        //the right column is the stats column of the Equipment window
        var equipment = EquipmentIn(width, height);
        var column = equipment.Stats;
        var portrait = new Rectangle(column.Right - DETAILS_PORTRAIT, column.Y, DETAILS_PORTRAIT, DETAILS_PORTRAIT);
        var fieldsTop = portrait.Bottom + INSPECT_GAP;
        var labels = new Rectangle[DETAILS_FIELDS];
        var values = new Rectangle[DETAILS_FIELDS];

        for (var i = 0; i < DETAILS_FIELDS; i++)
        {
            labels[i] = new Rectangle(column.X, fieldsTop + i * DETAILS_ROW, INSPECT_LABEL, DETAILS_ROW);
            values[i] = new Rectangle(column.X + INSPECT_LABEL, fieldsTop + i * DETAILS_ROW, column.Width - INSPECT_LABEL, DETAILS_ROW);
        }

        var profileTop = fieldsTop + DETAILS_FIELDS * DETAILS_ROW + INSPECT_GAP;
        var profile = new Rectangle(column.X, profileTop, column.Width, column.Bottom - profileTop);
        return new InspectLayout(equipment.Slots, equipment.Model, portrait, labels, values, profile);
    }

    //the group unit frames (BRIG-200, the layers "(G) Group (1-4 Group mates)" and "(G) Group (5-9 Group mates)") at the
    //top left of the world, under the panels: a frame for each of 1 to 4 mates, or a grid of 3 × 3 small frames for 5 or
    //more, each with the name and the health bar, and under them the row of the fold button at the left and + at the
    //right. A folded box has the row only. The frames are on the 12 px text grid, so they are larger than the frames of
    //the wireframe. Retail sends no mana of a mate, so a frame has no mana bar until a server sends it
    public const int GROUP_FULL_FRAMES = 4;
    public const int GROUP_GRID_COLUMNS = 3;
    public const int GROUP_GRID_CELLS = 9;
    public const int GROUP_FOLD_WIDTH = 18;
    public const int GROUP_ADD_WIDTH = 14;
    private const int GROUP_BUTTON_HEIGHT = ButtonTiers.SMALL;
    private const int GROUP_PAD = 2;
    private const int GROUP_GAP = 2;
    private const int GROUP_LINE = TextRenderer.CHAR_HEIGHT;
    private const int GROUP_FRAME_HEIGHT = 2 * GROUP_LINE + 2;
    private const int GROUP_FRAME_WIDTH = 110;
    private const int GROUP_CELL_WIDTH = 50;

    /// <summary>The top left of the group unit frames: the top left of the world.</summary>
    public static readonly Point GroupFramesAt = World.Location;

    /// <summary>
    ///     The parts of the group unit frames for <paramref name="mates" /> mates: full frames for 1 to 4, the grid for 5 or
    ///     more (its last cell shows "+N" past 9), and the row only when folded.
    /// </summary>
    public static GroupFramesLayout GroupFramesIn(int mates, bool folded)
    {
        var grid = mates > GROUP_FULL_FRAMES;
        var cells = folded ? 0 : Math.Min(mates, grid ? GROUP_GRID_CELLS : GROUP_FULL_FRAMES);
        var frameWidth = grid ? GROUP_CELL_WIDTH : GROUP_FRAME_WIDTH;
        var columns = grid ? GROUP_GRID_COLUMNS : 1;
        var width = 2 * GROUP_PAD + columns * frameWidth + (columns - 1) * GROUP_GAP;

        var frames = new Rectangle[cells];

        for (var i = 0; i < cells; i++)
            frames[i] = new Rectangle(
                GROUP_PAD + i % columns * (frameWidth + GROUP_GAP),
                GROUP_PAD + i / columns * (GROUP_FRAME_HEIGHT + GROUP_GAP),
                frameWidth,
                GROUP_FRAME_HEIGHT);

        var rowY = cells == 0 ? GROUP_PAD : frames[^1].Bottom + GROUP_GAP;
        var fold = new Rectangle(GROUP_PAD, rowY, GROUP_FOLD_WIDTH, GROUP_BUTTON_HEIGHT);
        var add = new Rectangle(width - GROUP_PAD - GROUP_ADD_WIDTH, rowY, GROUP_ADD_WIDTH, GROUP_BUTTON_HEIGHT);

        return new GroupFramesLayout(new Rectangle(GroupFramesAt, new Point(width, fold.Bottom + GROUP_PAD)), frames, fold, add, grid);
    }

    /// <summary>The name line of a frame of <paramref name="width" />, relative to the frame.</summary>
    public static Rectangle GroupFrameName(int width) => new(GROUP_PAD, 0, width - 2 * GROUP_PAD, GROUP_LINE);

    /// <summary>The health bar of a frame of <paramref name="width" />, relative to the frame.</summary>
    public static Rectangle GroupFrameHealth(int width) => new(GROUP_PAD, GROUP_LINE + 1, width - 2 * GROUP_PAD, GROUP_LINE);

    //the Group Recruitment window (BRIG-200, the layers "(A/B) Group Recruitment (Role)" and "(List)"): the fields at
    //the top (Name; Size and Level on one row; the note), the Recruit and List tabs, the page of the tab, and the buttons
    //at the bottom (Remove at the left, Ok and Cancel at the right). The Recruit page has a row for each class of the
    //retail group box; the wireframe's sixth row comes with the roles
    public const int RECRUIT_FIELD = 16;
    public const int RECRUIT_ROW = 20;
    public const int RECRUIT_OPTION = 170;
    public const int RECRUIT_BUTTON_WIDTH = 52;
    public const int RECRUIT_REMOVE_WIDTH = 60;
    private const int RECRUIT_BUTTON_HEIGHT = ButtonTiers.NORMAL;
    public const int RECRUIT_TAB_WIDTH = WIDE_TAB_WIDTH;
    private const int RECRUIT_TAB_HEIGHT = ButtonTiers.NORMAL;
    public const int RECRUIT_GAP = WIDE_TAB_GAP;
    private const int RECRUIT_LABEL = 40;
    private const int RECRUIT_COUNT = 24;
    private const int RECRUIT_SLASH = 12;
    private const int RECRUIT_OPTION_GAP = 6;
    private const int RECRUIT_NOTE = 3 * TextRenderer.CHAR_HEIGHT + 4;
    private const int RECRUIT_STATUS = 2 * TextRenderer.CHAR_HEIGHT + 4;

    /// <summary>The parts of the Group Recruitment window in a content of <paramref name="width" /> by <paramref name="height" />.</summary>
    public static GroupRecruitmentLayout GroupRecruitmentIn(int width, int height)
    {
        var name = new Rectangle(RECRUIT_LABEL, 0, width - RECRUIT_LABEL, RECRUIT_FIELD);
        var sizeY = RECRUIT_ROW;
        var size = new Rectangle(RECRUIT_LABEL, sizeY, 2 * RECRUIT_COUNT + RECRUIT_SLASH, RECRUIT_FIELD);
        var levelHighest = new Rectangle(width - RECRUIT_COUNT, sizeY, RECRUIT_COUNT, RECRUIT_FIELD);
        var levelDash = new Rectangle(levelHighest.X - RECRUIT_SLASH, sizeY, RECRUIT_SLASH, RECRUIT_FIELD);
        var levelLowest = new Rectangle(levelDash.X - RECRUIT_COUNT, sizeY, RECRUIT_COUNT, RECRUIT_FIELD);
        var noteY = 2 * RECRUIT_ROW;
        var note = new Rectangle(0, noteY + RECRUIT_FIELD, width, RECRUIT_NOTE);
        var tabs = new Rectangle(0, note.Bottom + RECRUIT_GAP, 2 * RECRUIT_TAB_WIDTH + RECRUIT_GAP, RECRUIT_TAB_HEIGHT);
        var buttonY = height - RECRUIT_BUTTON_HEIGHT;
        var pageY = tabs.Bottom + RECRUIT_GAP;
        var page = new Rectangle(0, pageY, width, buttonY - RECRUIT_GAP - pageY);

        var rows = GroupBoxRules.Classes.Length;
        var options = new Rectangle[rows];
        var wanted = new Rectangle[rows];
        var slashes = new Rectangle[rows];
        var current = new Rectangle[rows];

        for (var i = 0; i < rows; i++)
        {
            var y = page.Y + i * RECRUIT_ROW;
            options[i] = new Rectangle(0, y, RECRUIT_OPTION, RECRUIT_FIELD);
            wanted[i] = new Rectangle(RECRUIT_OPTION + RECRUIT_OPTION_GAP, y, RECRUIT_COUNT, RECRUIT_FIELD);
            slashes[i] = new Rectangle(wanted[i].Right, y, RECRUIT_SLASH, RECRUIT_FIELD);
            current[i] = new Rectangle(slashes[i].Right, y, RECRUIT_COUNT, RECRUIT_FIELD);
        }

        //the status line under the rows at the left, and Total in the columns of the counts
        var statusY = page.Y + rows * RECRUIT_ROW + RECRUIT_GAP;
        var status = new Rectangle(0, statusY, RECRUIT_OPTION, RECRUIT_STATUS);
        var total = new Rectangle(wanted[0].X, statusY, current[0].Right - wanted[0].X, RECRUIT_FIELD);
        var totalLabel = new Rectangle(total.X - RECRUIT_LABEL - RECRUIT_GAP, statusY, RECRUIT_LABEL, RECRUIT_FIELD);

        var cancel = new Rectangle(width - RECRUIT_BUTTON_WIDTH, buttonY, RECRUIT_BUTTON_WIDTH, RECRUIT_BUTTON_HEIGHT);
        var ok = new Rectangle(cancel.X - RECRUIT_GAP - RECRUIT_BUTTON_WIDTH, buttonY, RECRUIT_BUTTON_WIDTH, RECRUIT_BUTTON_HEIGHT);
        var remove = new Rectangle(0, buttonY, RECRUIT_REMOVE_WIDTH, RECRUIT_BUTTON_HEIGHT);

        return new GroupRecruitmentLayout(
            new Rectangle(0, 0, RECRUIT_LABEL, RECRUIT_FIELD),
            name,
            new Rectangle(0, sizeY, RECRUIT_LABEL, RECRUIT_FIELD),
            size,
            new Rectangle(levelLowest.X - RECRUIT_LABEL, sizeY, RECRUIT_LABEL, RECRUIT_FIELD),
            levelLowest,
            levelDash,
            levelHighest,
            new Rectangle(0, noteY, RECRUIT_LABEL, RECRUIT_FIELD),
            note,
            tabs,
            page,
            options,
            wanted,
            slashes,
            current,
            status,
            totalLabel,
            total,
            remove,
            ok,
            cancel);
    }

    //the gap between the chat box and the left and bottom edges of the world (BRIG-230)
    private const int CHAT_MARGIN = 3;

    //over the world: the chat box (BRIG-145) at the bottom left, the toast (BRIG-162) at the bottom right
    public static readonly Rectangle ChatBox = new(World.X + CHAT_MARGIN, World.Bottom - CHAT_MARGIN - 121, 251, 121);

    /// <summary>
    ///     The hidden chat box (BRIG-230): a bar over the bottom of the world, with one line for the newest message and the
    ///     show button at its right. The place of the shown box does not move it; an open compact panel does (<see cref="ChatBarBeside" />).
    /// </summary>
    public static readonly Rectangle ChatBar = new(World.X, World.Bottom - 19, World.Width, 19);

    /// <summary>
    ///     The bar beside an open compact panel, which draws over the chat box: the part of <see cref="ChatBar" /> that the
    ///     panel leaves free, so its show button stays in reach. Two compact panels, or none, leave it the full width.
    /// </summary>
    public static Rectangle ChatBarBeside(bool leftOpen, bool rightOpen)
    {
        if (leftOpen == rightOpen)
            return ChatBar;

        return rightOpen
            ? ChatBar with { Width = CompactRight.X - PANEL_INSET - ChatBar.X }
            : ChatBar with { X = CompactLeft.Right + PANEL_INSET, Width = ChatBar.Right - CompactLeft.Right - PANEL_INSET };
    }

    /// <summary>The area that the player can move the windowed chat box in: the world and the bottom area under it.</summary>
    public static readonly Rectangle ChatBoxArea = new(World.X, World.Y, World.Width, SCREEN_HEIGHT - World.Y);
    private const int TOAST_HEIGHT = 28;
    public static readonly Rectangle Toast = new(450, World.Bottom - TOAST_HEIGHT, 186, TOAST_HEIGHT);

    //the toasts stack upward from the place of the toast, with a gap between them; the stack ends at the bottom of the
    //world, so it clips a toast that rises from or falls to the top edge of the bottom area
    private const int TOAST_GAP = 2;
    public const int TOAST_PITCH = TOAST_HEIGHT + TOAST_GAP;
    public static readonly Rectangle ToastStack = new(
        Toast.X,
        Toast.Bottom - Systems.ToastQueue.MAX_SHOWN * TOAST_PITCH + TOAST_GAP,
        Toast.Width,
        Systems.ToastQueue.MAX_SHOWN * TOAST_PITCH - TOAST_GAP);

    /// <summary>The toasts while the chat box is hidden: they rise from the top of its bar.</summary>
    public static readonly Rectangle ChatBarToastStack = ToastStack with { Y = ToastStack.Y - ChatBar.Height };

    //the parts of a toast, in the coordinates of the toast: the icon at the left, and one or two lines of text beside it,
    //a wider gap from the icon than from the edges
    private const int TOAST_PAD = 3;
    private const int TOAST_ICON = 24;
    private const int TOAST_TEXT_GAP = 4;
    public static readonly Rectangle ToastIcon = new(TOAST_PAD, (TOAST_HEIGHT - TOAST_ICON) / 2, TOAST_ICON, TOAST_ICON);
    public static readonly Rectangle ToastText = new(
        ToastIcon.Right + TOAST_TEXT_GAP,
        TOAST_PAD,
        Toast.Width - ToastIcon.Right - TOAST_TEXT_GAP - TOAST_PAD,
        TOAST_HEIGHT - 2 * TOAST_PAD);

    //the parts of the chat box, in the coordinates of the box. While it shows: the tab row at the top, with the hide
    //button at its right, the lines down to the bottom, and the chat input at the bottom while it has the focus. The
    //hidden box is ChatBar.
    public const int CHAT_TAB_HEIGHT = ButtonTiers.SMALL;
    public const int CHAT_TAB_GAP = 2;
    public const int CHAT_TAB_PAD = 8;
    public const int CHAT_TAB_MIN = 18;
    public const int CHAT_ROW_PAD = 3;
    public const int CHAT_SCROLL_WIDTH = 10;
    public const int CHAT_ROW_HEIGHT = CHAT_TAB_HEIGHT + 2 * CHAT_ROW_PAD;
    public static readonly Rectangle ChatShownRow = new(0, 0, ChatBox.Width, CHAT_ROW_HEIGHT);
    public static readonly Rectangle ChatHideButton = new(ChatBox.Width - CHAT_ROW_PAD - 15, CHAT_ROW_PAD, 15, CHAT_TAB_HEIGHT);

    /// <summary>The max button, at the left of the hide button: it shows focused chat (BRIG-216).</summary>
    public static readonly Rectangle ChatMaxButton = ChatHideButton with { X = ChatHideButton.X - CHAT_TAB_GAP - ChatHideButton.Width };
    public static readonly Rectangle ChatLog = new(CHAT_ROW_PAD, CHAT_ROW_HEIGHT, ChatBox.Width - 2 * CHAT_ROW_PAD, ChatBox.Height - CHAT_ROW_HEIGHT - CHAT_ROW_PAD);
    public static readonly Rectangle ChatInput = new(CHAT_ROW_PAD, ChatBox.Height - CHAT_ROW_PAD - 15, ChatBox.Width - 2 * CHAT_ROW_PAD, 15);

    /// <summary>The width of the tabs of the chat box: from the left of the row to the max button.</summary>
    public static int ChatTabRowWidth => ChatMaxButton.Left - CHAT_TAB_GAP - CHAT_ROW_PAD;

    //focused chat (BRIG-216, the layer "(X) Focused Chat"): the chat takes the bottom area. The world ends above a
    //full-width chat input; under the input the bottom area holds the frame of the chat box, and the bottom row holds the
    //window buttons at the left, the chat tabs and + from FOCUSED_TABS_LEFT, and the Emotes, Start Journal and Windowed
    //buttons at the right. Each part of the bottom row ends FOCUSED_MARGIN above the bottom of the screen, and the row keeps
    //FOCUSED_MARGIN from each side. The panels keep their places and draw over the chat. These rectangles are on the
    //screen; ChatBoxIn gives the parts of the box in the coordinates of the box
    private const int FOCUSED_MARGIN = 2;
    private const int FOCUSED_INPUT_TOP = 306;
    private const int FOCUSED_INPUT_HEIGHT = 14;
    private const int FOCUSED_FRAME_GAP = 6;
    private const int FOCUSED_FRAME_HEIGHT = 132;
    private const int FOCUSED_TABS_LEFT = 330;
    private const int FOCUSED_WINDOW_BUTTON = 16;
    private const int FOCUSED_WINDOW_PITCH = 18;
    private const int FOCUSED_BUTTON_WIDTH = 18;
    private const int FOCUSED_BUTTON_HEIGHT = 12;
    private const int FOCUSED_BUTTON_PITCH = 20;
    private const int FOCUSED_BUTTONS = 3;
    private const int FOCUSED_BOTTOM = SCREEN_HEIGHT - FOCUSED_MARGIN;

    /// <summary>The world in focused chat: the camera's viewport, down to the chat input.</summary>
    public static readonly Rectangle FocusedWorld = World with { Height = FOCUSED_INPUT_TOP - World.Top };

    /// <summary>The chat box in focused chat, and the bar under it: from the chat input to the bottom of the screen.</summary>
    public static readonly Rectangle FocusedChat = new(0, FOCUSED_INPUT_TOP, SCREEN_WIDTH, SCREEN_HEIGHT - FOCUSED_INPUT_TOP);

    /// <summary>The edge at the left of the focused world.</summary>
    public static readonly Rectangle FocusedLeftEdge = LeftEdge with { Height = FocusedWorld.Height };

    /// <summary>The edge at the right of the focused world.</summary>
    public static readonly Rectangle FocusedRightEdge = RightEdge with { Height = FocusedWorld.Height };

    /// <summary>The chat input of focused chat: a full-width line under the world.</summary>
    public static readonly Rectangle FocusedChatInput = new(0, FOCUSED_INPUT_TOP, SCREEN_WIDTH, FOCUSED_INPUT_HEIGHT);

    /// <summary>The frame of the focused chat box, between the input and the bottom row.</summary>
    public static readonly Rectangle FocusedChatFrame = new(EDGE, FocusedChatInput.Bottom + FOCUSED_FRAME_GAP, World.Width, FOCUSED_FRAME_HEIGHT);

    /// <summary>The lines of the focused chat box, in its frame.</summary>
    public static readonly Rectangle FocusedChatLog = new(
        FocusedChatFrame.X + CHAT_ROW_PAD,
        FocusedChatFrame.Y + CHAT_ROW_PAD,
        FocusedChatFrame.Width - 2 * CHAT_ROW_PAD,
        FocusedChatFrame.Height - 2 * CHAT_ROW_PAD);

    /// <summary>The window buttons in focused chat: the row at the left of the bottom row.</summary>
    public static readonly Rectangle FocusedWindowButtons = new(0, FOCUSED_BOTTOM - FOCUSED_WINDOW_BUTTON, FOCUSED_TABS_LEFT, FOCUSED_WINDOW_BUTTON);

    /// <summary>Window button <paramref name="index" /> in focused chat: 16 × 16 at an 18 px pitch from the left.</summary>
    public static Rectangle FocusedWindowButtonAt(int index)
        => new(FOCUSED_MARGIN + index * FOCUSED_WINDOW_PITCH, FocusedWindowButtons.Y, FOCUSED_WINDOW_BUTTON, FOCUSED_WINDOW_BUTTON);

    /// <summary>Button <paramref name="index" /> at the right of the focused bottom row: 0 Emotes, 1 Start Journal, 2 Windowed.</summary>
    public static Rectangle FocusedButtonAt(int index)
        => new(
            SCREEN_WIDTH - FOCUSED_MARGIN - FOCUSED_BUTTON_WIDTH - (FOCUSED_BUTTONS - 1 - index) * FOCUSED_BUTTON_PITCH,
            FOCUSED_BOTTOM - FOCUSED_BUTTON_HEIGHT,
            FOCUSED_BUTTON_WIDTH,
            FOCUSED_BUTTON_HEIGHT);

    /// <summary>The tab row of the focused chat box, in the bottom row: from the tabs to the Emotes button.</summary>
    public static readonly Rectangle FocusedChatRow = new(
        FOCUSED_TABS_LEFT - CHAT_ROW_PAD,
        FOCUSED_BOTTOM - CHAT_TAB_HEIGHT - CHAT_ROW_PAD,
        FocusedButtonAt(0).X - (FOCUSED_TABS_LEFT - CHAT_ROW_PAD),
        CHAT_ROW_HEIGHT);

    /// <summary>The toasts in focused chat: they rise from the bottom right of the focused world.</summary>
    public static readonly Rectangle FocusedToastStack = ToastStack with { Y = ToastStack.Y - (World.Bottom - FocusedWorld.Bottom) };

    //the parts of the bar in the bar: the show button is centred in its height, and the message and the input end before it
    private static Rectangle ChatBarButton(int barWidth) => ChatHideButton with
    {
        X = barWidth - CHAT_ROW_PAD - ChatHideButton.Width,
        Y = (ChatBar.Height - ChatHideButton.Height) / 2
    };
    private static Rectangle ChatBarLine(int barWidth) => new(
        CHAT_ROW_PAD,
        (ChatBar.Height - ChatInput.Height) / 2,
        ChatBarButton(barWidth).X - CHAT_TAB_GAP - CHAT_ROW_PAD,
        ChatInput.Height);

    //focused chat depends on no state, so its layout is made once
    private static readonly ChatBoxLayout FocusedChatBox = MakeFocusedChatBox();

    /// <summary>
    ///     The parts of the chat box (BRIG-145, BRIG-216) in each of its states: focused chat, or the windowed box at
    ///     <paramref name="place" />, shown, or hidden with its bar at <paramref name="bar" />, with the input focused or not.
    ///     The bounds are on the screen; the other
    ///     parts are in the coordinates of the box. The windowed box shows the hide and max buttons, the bar of a hidden box
    ///     only the show button, and focused chat the buttons of its bottom row; each layout places every part, and the box
    ///     shows the ones of its state.
    /// </summary>
    public static ChatBoxLayout ChatBoxIn(bool focused, bool collapsed, bool inputFocused, Point place, Rectangle bar)
    {
        if (focused)
            return FocusedChatBox;

        //the lines go to the bottom of the box, and above the input while it has the focus. The bar of the hidden box has the
        //message in place of the lines, and opens its input over the message
        var bottom = !collapsed && inputFocused ? ChatInput.Y - 2 : ChatLog.Bottom;
        var bounds = collapsed ? bar : new Rectangle(place, ChatBox.Size);

        return new ChatBoxLayout(
            bounds,
            new Rectangle(Point.Zero, bounds.Size),
            ChatShownRow,
            CHAT_ROW_PAD,
            ChatTabRowWidth,
            collapsed ? ChatBarButton(bar.Width) : ChatHideButton,
            ChatMaxButton,
            collapsed ? ChatBarLine(bar.Width) : ChatInput,
            ChatLog,
            bottom - ChatLog.Y,
            FocusedChatBox.Buttons);
    }

    private static ChatBoxLayout MakeFocusedChatBox()
    {
        var origin = FocusedChat.Location;
        var log = FocusedChatLog.RelativeTo(origin);

        return new ChatBoxLayout(
            FocusedChat,
            FocusedChatFrame.RelativeTo(origin),
            FocusedChatRow.RelativeTo(origin),
            FOCUSED_TABS_LEFT,
            FocusedButtonAt(0).X - CHAT_TAB_GAP - FOCUSED_TABS_LEFT,
            ChatHideButton,
            ChatMaxButton,
            FocusedChatInput.RelativeTo(origin),
            log,
            log.Height,
            Enumerable.Range(0, FOCUSED_BUTTONS).Select(index => FocusedButtonAt(index).RelativeTo(origin)).ToArray());
    }

    /// <summary>
    ///     The widths of a row of tabs: each tab's preferred width while the row fits <paramref name="available" />; else
    ///     the widest tabs shrink, one pixel at a time, down to <see cref="CHAT_TAB_MIN" />. A row that does not fit at the
    ///     minimum keeps the minimum and runs past the end.
    /// </summary>
    public static int[] FitTabs(IReadOnlyList<int> preferred, int available, int gap)
    {
        var widths = preferred.Select(width => Math.Max(width, CHAT_TAB_MIN)).ToArray();
        var budget = available - gap * Math.Max(0, widths.Length - 1);

        while (widths.Sum() > budget)
        {
            var widest = Array.IndexOf(widths, widths.Max());

            if (widths[widest] <= CHAT_TAB_MIN)
                break;

            widths[widest]--;
        }

        return widths;
    }

    //the bottom area, from the top
    public static readonly Rectangle EffectBar = new(EDGE, BottomArea.Top + 3, World.Width, 20);

    /// <summary>The line under the effect bar, in the theme's divider colour (BRIG-147).</summary>
    public static readonly Rectangle EffectDivider = new(EDGE, EffectBar.Bottom + 1, World.Width, 1);
    public static readonly Rectangle HealthBar = new(EDGE, BottomArea.Top + 27, 203, 16);
    public static readonly Rectangle ManaBar = new(EDGE, BottomArea.Top + 45, 203, 16);
    public static readonly Rectangle Hotbar = new(210, BottomArea.Top + 26, World.Right - 210, 36);

    public static readonly Rectangle Divider = new(EDGE, BottomArea.Top + 65, World.Width, 1);
    public static readonly Rectangle PlayerPlate = new(EDGE, BottomArea.Top + 70, 125, 24);

    //the parts of the hotbar, in the hotbar (BRIG-146): the page column at the left (an arrow up, the page number, an
    //arrow down), then the slots, 32 by 32 (D28) at a 34 px pitch
    private const int HOTBAR_PAD = 2;
    private const int HOTBAR_PAGE_WIDTH = 14;
    private const int HOTBAR_ARROW_HEIGHT = 10;
    private const int HOTBAR_PAGE_NUMBER_HEIGHT = TextRenderer.CHAR_HEIGHT;
    public const int HOTBAR_SLOT = ABILITY_ICON;
    private const int HOTBAR_PITCH = HOTBAR_SLOT + 2;
    private const int HOTBAR_SLOTS_LEFT = HOTBAR_PAD + HOTBAR_PAGE_WIDTH + 2;
    public static readonly Rectangle HotbarPageUp = new(HOTBAR_PAD, HOTBAR_PAD, HOTBAR_PAGE_WIDTH, HOTBAR_ARROW_HEIGHT);
    public static readonly Rectangle HotbarPageNumber = new(HOTBAR_PAD, HotbarPageUp.Bottom, HOTBAR_PAGE_WIDTH, HOTBAR_PAGE_NUMBER_HEIGHT);
    public static readonly Rectangle HotbarPageDown = new(HOTBAR_PAD, HotbarPageNumber.Bottom, HOTBAR_PAGE_WIDTH, HOTBAR_ARROW_HEIGHT);

    /// <summary>Hotbar slot <paramref name="index" />, from 0, in the hotbar.</summary>
    public static Rectangle HotbarSlot(int index) => new(HOTBAR_SLOTS_LEFT + index * HOTBAR_PITCH, HOTBAR_PAD, HOTBAR_SLOT, HOTBAR_SLOT);

    //the side of the player's icon on the plate: the head of the aisling, at its own pixel size
    private const int PLATE_ICON = 17;

    //the parts of the player plate, in the plate: the icon at the left, then two lines, the name over the level and class.
    //With a thick border the lines stay clear of it at the top and the bottom, and the second one has the tiny text size;
    //with the 1 px border of the flat look each line has one half of the plate and the normal size
    private const int PLATE_PAD = 3;
    private const int PLATE_LINE_TOP = 2;
    private const int PLATE_DETAIL_HEIGHT = 11;
    private const int PLATE_TEXT_LEFT = PLATE_PAD + PLATE_ICON + 4;
    public static readonly Rectangle PlateIcon = new(PLATE_PAD, (PlayerPlate.Height - PLATE_ICON) / 2, PLATE_ICON, PLATE_ICON);
    public static readonly Rectangle PlateName = new(PLATE_TEXT_LEFT, PLATE_LINE_TOP, PlayerPlate.Width - PLATE_TEXT_LEFT - PLATE_PAD, TextRenderer.CHAR_HEIGHT);
    public static readonly Rectangle PlateDetail = PlateName with { Y = PlateName.Bottom - 2, Height = PLATE_DETAIL_HEIGHT };
    public static readonly Rectangle PlateNameFlat = PlateName with { Y = 0, Height = PlayerPlate.Height / 2 };
    public static readonly Rectangle PlateDetailFlat = PlateNameFlat with { Y = PlayerPlate.Height / 2 };

    /// <summary>True when the border of the plate's theme part covers a part of the lines of the flat look.</summary>
    public static bool PlateBorderIsThick(int border) => border >= PLATE_LINE_TOP;

    /// <summary>The row of window buttons, right-aligned; the space at its left is for the pet plate (BRIG-4).</summary>
    public static readonly Rectangle WindowButtons = new(260, BottomArea.Top + 70, World.Right - 260, 24);

    //a window button is 16 by 24 on an 18 px pitch, with no label (D44): 16 buttons from x 350 to the right edge of the world
    private const int WINDOW_BUTTON_WIDTH = 16;
    private const int WINDOW_BUTTON_PITCH = 18;

    /// <summary>The number of window buttons that the row holds.</summary>
    public static readonly int MaxWindowButtons = (WindowButtons.Width - WINDOW_BUTTON_WIDTH) / WINDOW_BUTTON_PITCH + 1;

    /// <summary>
    ///     Window button <paramref name="index" /> of <paramref name="count" />, in the row: the row is right-aligned, so it
    ///     lays itself out again when a button is added or removed.
    /// </summary>
    public static Rectangle WindowButtonAt(int index, int count)
        => new(
            WindowButtons.Right - (count - 1 - index) * WINDOW_BUTTON_PITCH - WINDOW_BUTTON_WIDTH,
            WindowButtons.Y,
            WINDOW_BUTTON_WIDTH,
            WindowButtons.Height);

    //the experience bar keeps a gap above the bottom edge of the window, so it does not touch the window frame
    private const int EXPERIENCE_HEIGHT = 11;
    private const int BOTTOM_GAP = 2;
    public static readonly Rectangle ExperienceBar = new(EDGE, SCREEN_HEIGHT - BOTTOM_GAP - EXPERIENCE_HEIGHT, World.Width, EXPERIENCE_HEIGHT);

    //the parts of the effect bar (BRIG-147), in the bar: a slot around a half-size spell icon for each effect, from the left
    private const int EFFECT_SLOT = 18;
    private const int EFFECT_PITCH = EFFECT_SLOT + 2;
    private static readonly int EffectPad = (EffectBar.Height - EFFECT_SLOT) / 2;

    /// <summary>The side of the icon of an effect: the half-size spell icon of <see cref="Rendering.UiRenderer" />.</summary>
    public const int EFFECT_ICON = Rendering.UiRenderer.HALF_SPELL_ICON;

    /// <summary>The number of effects that the bar shows; the effects after them wait for a free slot.</summary>
    public static readonly int MaxEffectSlots = (EffectBar.Width - EffectPad) / EFFECT_PITCH;

    /// <summary>The icon of an effect, in its slot.</summary>
    public static readonly Rectangle EffectIconInSlot = new((EFFECT_SLOT - EFFECT_ICON) / 2, (EFFECT_SLOT - EFFECT_ICON) / 2, EFFECT_ICON, EFFECT_ICON);

    /// <summary>Effect slot <paramref name="index" />, in the bar.</summary>
    public static Rectangle EffectSlotAt(int index) => new(EffectPad + index * EFFECT_PITCH, EffectPad, EFFECT_SLOT, EFFECT_SLOT);

    /// <summary>The width of a title button that names a linked window (the Events and Quests buttons, BRIG-211), from the wireframe.</summary>
    public const int TITLE_LINK_WIDTH = 42;

    /// <summary>The width of the mode button of the Diary window, at the left of its title row: it holds "Journal".</summary>
    public const int DIARY_MODE_WIDTH = 48;

    //the placeholder windows (BRIG-152, D58 to D60), in their content, from the wireframes: the boxes of the layout with no
    //data yet. A box can have a header row
    public const int PLACEHOLDER_HEADER = 18;
    private const int MASTERY_COLUMN = 120;
    private const int MASTERY_GAP = 2;
    private const int ACHIEVEMENT_CATEGORIES = 100;
    private const int ACHIEVEMENT_GAP = 4;
    private const int QUEST_TRACKED = 60;
    private const int QUEST_GAP = 2;

    /// <summary>The Path, Subpath and Mastery columns of the Mastery window (D60).</summary>
    public static IReadOnlyList<Rectangle> MasteryIn(int width, int height)
    {
        var path = new Rectangle(0, 0, MASTERY_COLUMN, height);
        var subpath = path with { X = path.Right + MASTERY_GAP };
        var tiers = new Rectangle(subpath.Right + MASTERY_GAP, 0, width - subpath.Right - MASTERY_GAP, height);

        return [path, subpath, tiers];
    }

    /// <summary>The categories and the achievements of the Achievements window (D58).</summary>
    public static IReadOnlyList<Rectangle> AchievementsIn(int width, int height)
    {
        var categories = new Rectangle(0, 0, ACHIEVEMENT_CATEGORIES, height);

        return [categories, new Rectangle(categories.Right + ACHIEVEMENT_GAP, 0, width - categories.Right - ACHIEVEMENT_GAP, height)];
    }

    //the Map window (BRIG-202, D53): the map area, and the legend at the right, from the wireframe; the legend's header
    //is a box header of PLACEHOLDER_HEADER
    public const int MAP_LEGEND_WIDTH = 158;
    private const int MAP_GAP = 4;

    //the space between the map area's border and the image
    public const int MAP_IMAGE_INSET = 2;

    /// <summary>The map area and the legend of the Map window.</summary>
    public static IReadOnlyList<Rectangle> MapIn(int width, int height)
    {
        var legend = new Rectangle(width - MAP_LEGEND_WIDTH, 0, MAP_LEGEND_WIDTH, height);

        return [new Rectangle(0, 0, legend.X - MAP_GAP, height), legend];
    }

    //the Help window (BRIG-153, D45): the search box with its clear button, the topic list under it, and the topic at the
    //right, from the wireframe
    public const int HELP_TOPICS_WIDTH = 120;
    public const int HELP_SEARCH_HEIGHT = ButtonTiers.NORMAL;
    public const int HELP_ROW = 16;
    private const int HELP_GAP = 4;
    private const int HELP_CLEAR_GAP = 2;
    private const int HELP_REPORT_WIDTH = 116;

    /// <summary>The parts of the Help window in its content; the topic takes the width and the height that the panel gives.</summary>
    public static HelpLayout HelpIn(int width, int height)
    {
        var clear = new Rectangle(HELP_TOPICS_WIDTH - HELP_SEARCH_HEIGHT, 0, HELP_SEARCH_HEIGHT, HELP_SEARCH_HEIGHT);
        var search = new Rectangle(0, 0, clear.X - HELP_CLEAR_GAP, HELP_SEARCH_HEIGHT);
        var report = new Rectangle((HELP_TOPICS_WIDTH - HELP_REPORT_WIDTH) / 2, height - ButtonTiers.NORMAL, HELP_REPORT_WIDTH, ButtonTiers.NORMAL);
        var listTop = HELP_SEARCH_HEIGHT + HELP_GAP;
        var list = new Rectangle(0, listTop, HELP_TOPICS_WIDTH, Math.Max(0, report.Y - HELP_GAP - listTop));
        var topic = new Rectangle(HELP_TOPICS_WIDTH + HELP_GAP, 0, Math.Max(0, width - HELP_TOPICS_WIDTH - HELP_GAP), height);

        return new HelpLayout(search, clear, list, topic, report);
    }

    //the windows of a left column and a toolbar over a body (BRIG-155: Mail and Diary), from the wireframe: the column of
    //WINDOW_COLUMN_WIDTH at the left, and the toolbar over the body at the right. A toolbar is WINDOW_BAR high, with its
    //WINDOW_TOOL buttons in the middle of the height, and the list rows are WINDOW_ROW high. A reply of the Mail window
    //shows its original over a divider, and the reply bar over the form
    public const int WINDOW_COLUMN_WIDTH = 110;
    public const int WINDOW_ROW = 18;
    public const int WINDOW_BAR = 16;
    public const int WINDOW_TOOL = ButtonTiers.SMALL;
    public const int MAIL_SEND_WIDTH = 40;
    public const int MAIL_ORIGINAL_HEIGHT = 122;
    private const int WINDOW_GAP = 4;
    private const int WINDOW_TOOL_GAP = 2;

    //the left column, and the toolbar over the body at its right
    private static (Rectangle Column, Rectangle Toolbar, Rectangle Body) ColumnAndToolbarIn(int width, int height)
    {
        var column = new Rectangle(0, 0, WINDOW_COLUMN_WIDTH, height);
        var right = column.Right + WINDOW_GAP;
        var toolbar = new Rectangle(right, 0, Math.Max(0, width - right), WINDOW_BAR);
        var body = new Rectangle(right, toolbar.Bottom + WINDOW_GAP, toolbar.Width, Math.Max(0, height - toolbar.Bottom - WINDOW_GAP));

        return (column, toolbar, body);
    }

    /// <summary>The parts of the Mail window in its content.</summary>
    public static MailLayout MailIn(int width, int height)
    {
        var (boxes, toolbar, body) = ColumnAndToolbarIn(width, height);

        return new MailLayout(boxes, toolbar, body);
    }

    /// <summary>Tool button <paramref name="index" /> of the toolbar, from the left.</summary>
    public static Rectangle ToolAt(Rectangle toolbar, int index)
        => new(toolbar.X + index * (WINDOW_TOOL + WINDOW_TOOL_GAP), ToolTop(toolbar), WINDOW_TOOL, WINDOW_TOOL);

    /// <summary>Tool button <paramref name="index" /> of the toolbar, from the right.</summary>
    public static Rectangle ToolFromRight(Rectangle toolbar, int index)
        => new(toolbar.Right - WINDOW_TOOL - index * (WINDOW_TOOL + WINDOW_TOOL_GAP), ToolTop(toolbar), WINDOW_TOOL, WINDOW_TOOL);

    private static int ToolTop(Rectangle toolbar) => toolbar.Y + (toolbar.Height - WINDOW_TOOL) / 2;

    //the Diary window (BRIG-155, BRIG-183), from the wireframe: at the left, the "Journals" or "Notes" header, the row of
    //the list tools (+ and R at the left, D at the right; the name field takes their place while the player names a note)
    //and the list. At the right, the toolbar, the info row (the date and time of a journal; the date, the author and the
    //title of a note) and the body. The note info has a date column and an author column, and the title has the rest
    public const int DIARY_DATE_WIDTH = 82;
    public const int DIARY_AUTHOR_WIDTH = 82;

    /// <summary>The parts of the Diary window in its content.</summary>
    public static DiaryLayout DiaryIn(int width, int height)
    {
        var (_, toolbar, right) = ColumnAndToolbarIn(width, height);
        var header = new Rectangle(0, 0, WINDOW_COLUMN_WIDTH, WINDOW_BAR);
        var tools = header with { Y = header.Bottom + WINDOW_GAP };
        var list = new Rectangle(0, tools.Bottom + WINDOW_GAP, WINDOW_COLUMN_WIDTH, Math.Max(0, height - tools.Bottom - WINDOW_GAP));
        var info = right with { Height = Math.Min(WINDOW_ROW, right.Height) };
        var body = new Rectangle(right.X, info.Bottom, right.Width, Math.Max(0, right.Bottom - info.Bottom));

        return new DiaryLayout(header, tools, list, toolbar, info, body);
    }

    /// <summary>The Send button, at the right end of the toolbar.</summary>
    public static Rectangle MailSendIn(Rectangle toolbar) => new(toolbar.Right - MAIL_SEND_WIDTH, ToolTop(toolbar), MAIL_SEND_WIDTH, WINDOW_TOOL);

    /// <summary>
    ///     The parts of a reply or a new post in the toolbar and the body of <paramref name="layout" />. With the original, the
    ///     original takes the toolbar's row and its height, then a divider, then the reply bar above the form. With no
    ///     original, the bar is the toolbar and the form takes the body.
    /// </summary>
    public static MailReplyLayout MailReplyIn(MailLayout layout, bool showsOriginal)
    {
        var (toolbar, body) = (layout.Toolbar, layout.Body);

        if (!showsOriginal)
            return new MailReplyLayout(Rectangle.Empty, Rectangle.Empty, toolbar, body);

        var original = new Rectangle(toolbar.X, toolbar.Y, toolbar.Width, Math.Min(MAIL_ORIGINAL_HEIGHT, Math.Max(0, body.Bottom - toolbar.Y)));
        var divider = new Rectangle(toolbar.X, original.Bottom + WINDOW_GAP, toolbar.Width, 1);
        var bar = toolbar with { Y = divider.Bottom + WINDOW_GAP };
        var formTop = bar.Bottom + WINDOW_GAP;

        return new MailReplyLayout(original, divider, bar, new Rectangle(body.X, formTop, body.Width, Math.Max(0, body.Bottom - formTop)));
    }

    /// <summary>Tracked and the quests by category of the Quest Log (D59): Tracked has its least height while it is empty.</summary>
    public static IReadOnlyList<Rectangle> QuestLogIn(int width, int height)
    {
        var tracked = new Rectangle(0, 0, width, QUEST_TRACKED);

        return [tracked, new Rectangle(0, tracked.Bottom + QUEST_GAP, width, height - tracked.Bottom - QUEST_GAP)];
    }
}

/// <summary>The parts of the Abilities window in its content (<see cref="MainHudLayout.AbilitiesIn" />).</summary>
internal sealed record AbilitiesLayout(
    Rectangle Tabs,
    Rectangle PreviousPage,
    Rectangle PageNumber,
    Rectangle NextPage,
    Rectangle UnlearnedBox,
    Rectangle UnlearnedLabel,
    Rectangle LearnedBox,
    Rectangle LearnedLabel,
    Rectangle Traits,
    int ListTop,
    int RowPitch,
    int ColumnPitch)
{
    private const int GAP = 4;

    /// <summary>The row in <paramref name="column" /> and <paramref name="row" />.</summary>
    public Rectangle RowAt(int column, int row) => new(column * ColumnPitch, ListTop + row * RowPitch, ColumnPitch - GAP, MainHudLayout.ABILITY_ICON);

    /// <summary>The name in a row of <paramref name="rowWidth" />, beside the icon.</summary>
    public static Rectangle NameIn(int rowWidth) => new(MainHudLayout.ABILITY_ICON + GAP, 1, rowWidth - MainHudLayout.ABILITY_ICON - GAP, 15);

    /// <summary>The level in a row of <paramref name="rowWidth" />, under the name.</summary>
    public static Rectangle LevelIn(int rowWidth) => NameIn(rowWidth) with { Y = 16 };
}

/// <summary>The parts of the Merchant window in its content (<see cref="MainHudLayout.MerchantIn" />).</summary>
internal sealed record MerchantLayout(
    Rectangle BuyTab,
    Rectangle SellTab,
    StockBrowserParts Browser,
    Rectangle SoldHeader,
    int SoldLeft,
    int SoldTop,
    int SoldRows,
    Rectangle SellHint)
{
    /// <summary>The place of the sold slot at <paramref name="index" />, from 0: across each row, from the top left.</summary>
    public Rectangle SoldSlotAt(int index)
        => MainHudLayout.GridSlot(new Point(SoldLeft, SoldTop), MainHudLayout.MERCHANT_SOLD_COLUMNS, MainHudLayout.MERCHANT_SOLD_PITCH, index);
}

/// <summary>
///     The parts of a <c>StockBrowser</c> in the content of its window: the two headings, the category column and
///     its bar, and the entries and their bar. The icon view fills the entries' place with item slots at a 33 px pitch.
/// </summary>
internal sealed record StockBrowserParts(
    Rectangle CategoryHeader,
    Rectangle ItemsHeader,
    Rectangle CategoryList,
    Rectangle CategoryBar,
    Rectangle ItemList,
    Rectangle ItemBar)
{
    public const int ICON_PITCH = MainHudLayout.ITEM_GRID_PITCH;

    /// <summary>The rows of 17 px that fit the list of the entries.</summary>
    public int RowsShown => ItemList.Height / MainHudLayout.MERCHANT_ROW;

    /// <summary>The category tabs that fit their column.</summary>
    public int CategoriesShown => CategoryList.Height / MainHudLayout.MERCHANT_CATEGORY_ROW;

    /// <summary>The item slots across the entries' place.</summary>
    public int IconColumns => Math.Max(1, (ItemList.Width - MainHudLayout.INVENTORY_SLOT) / ICON_PITCH + 1);

    /// <summary>The lines of item slots that fit the entries' place.</summary>
    public int IconRowsShown => Math.Max(1, (ItemList.Height - MainHudLayout.INVENTORY_SLOT) / ICON_PITCH + 1);

    /// <summary>The place of the item slot at <paramref name="index" />, from 0: across each line, from the top left.</summary>
    public Rectangle IconSlotAt(int index) => MainHudLayout.GridSlot(ItemList.Location, IconColumns, ICON_PITCH, index);
}

/// <summary>The parts of the Community window in its content (<see cref="MainHudLayout.CommunityIn" />).</summary>
/// <param name="Tabs">The Social, Guild, Nation and Conquest tabs.</param>
/// <param name="Page">The area under the tabs, where the text of the Guild tab shows.</param>
/// <param name="Buttons">Friends, Family and Ignore.</param>
/// <param name="List">The world list with its scroll bar.</param>
/// <param name="Nation">The parts of the Nation tab.</param>
internal sealed record CommunityLayout(
    Rectangle Tabs,
    Rectangle Page,
    Rectangle[] Buttons,
    Rectangle Status,
    Rectangle ClassFilter,
    Rectangle LowestLevel,
    Rectangle Dash,
    Rectangle HighestLevel,
    Rectangle Clear,
    Rectangle Apply,
    Rectangle List,
    NationLayout Nation);

/// <summary>The parts of the Nation tab, in the content of the Community window.</summary>
/// <param name="Emblem">The box of the emblem.</param>
/// <param name="Label">The label of the first row; each next row is <see cref="MainHudLayout.NATION_ROW" /> lower.</param>
/// <param name="Value">The box of the value of the first row.</param>
internal sealed record NationLayout(Rectangle Emblem, Rectangle Name, Rectangle Label, Rectangle Value);

/// <summary>The parts of the NPC list window in its content (<see cref="MainHudLayout.NpcListIn" />).</summary>
internal sealed record NpcListLayout(
    Rectangle Tabs,
    Rectangle Header,
    Rectangle List,
    Rectangle Bar,
    int ColumnPitch,
    int ColumnWidth,
    int RowsShown)
{
    /// <summary>The place of the row at <paramref name="index" />, from 0: across each line of two, from the top left.</summary>
    public Rectangle RowAt(int index)
        => new(
            List.X + index % MainHudLayout.NPC_LIST_COLUMNS * ColumnPitch,
            List.Y + index / MainHudLayout.NPC_LIST_COLUMNS * MainHudLayout.NPC_LIST_PITCH,
            ColumnWidth,
            MainHudLayout.NPC_LIST_ROW);
}

/// <summary>
///     The parts of the Trade window in the inside of its frame (<see cref="MainHudLayout.TradeIn" />): your column and the
///     other player's, Accept, Cancel, the Gold button, and the mark and the text of the other player's accept.
/// </summary>
internal sealed record TradeLayout(
    TradeColumnLayout Mine,
    TradeColumnLayout Theirs,
    Rectangle Accept,
    Rectangle Cancel,
    Rectangle GoldButton,
    Rectangle TheirMark,
    Rectangle TheirText);

/// <summary>One column of the Trade window: the name, the grid of slots, its scroll bar, the coin icon and the gold.</summary>
internal sealed record TradeColumnLayout(Rectangle Name, Rectangle Grid, Rectangle Bar, Rectangle GoldIcon, Rectangle Gold)
{
    /// <summary>The place of the slot at <paramref name="index" /> of the rows that show, from 0: across each row, from the top left.</summary>
    public Rectangle SlotAt(int index) => MainHudLayout.GridSlot(Grid.Location, MainHudLayout.TRADE_COLUMNS, MainHudLayout.TRADE_PITCH, index);

    /// <summary>The whole column: from the name down to the gold, and from the grid across to the bar.</summary>
    public Rectangle Bounds => Rectangle.Union(Rectangle.Union(Name, Bar), Gold);
}

/// <summary>The parts of the Vault window in its content (<see cref="MainHudLayout.VaultIn" />).</summary>
internal sealed record VaultLayout(Rectangle Filter, Rectangle Gold, StockBrowserParts Browser);

/// <summary>The weight and the gold of the Inventory window: a sunk box for each with its text, and the icon of the weight.</summary>
internal sealed record InventoryLine(Rectangle WeightIcon, Rectangle WeightBox, Rectangle Weight, Rectangle GoldBox, Rectangle Gold);

/// <summary>The parts of the Inventory window in its content (<see cref="MainHudLayout.InventoryIn" />).</summary>
/// <param name="ScrollBar">The scroll bar; the grid of the panel shows every row and has none.</param>
/// <param name="View">The view button of the movable window; empty for the panel, which has it in its title row.</param>
/// <param name="List">The rows of the list view, in the place of the grid.</param>
internal sealed record InventoryLayout(
    Rectangle QuestItems,
    Rectangle Currency,
    InventoryLine Line,
    Rectangle GoldBag,
    Rectangle Compact,
    Rectangle Home,
    Rectangle End,
    int GridLeft,
    int GridTop,
    int Pitch,
    Rectangle ScrollBar,
    int RowsShown,
    Rectangle View,
    Rectangle List)
{
    /// <summary>The rows of 17 px that fit the list view.</summary>
    public int ListRowsShown => List.Height / MainHudLayout.MERCHANT_ROW;

    /// <summary>The place of the row at <paramref name="index" /> of the rows that show, from 0.</summary>
    public Rectangle RowAt(int index) => new(List.X, List.Y + index * MainHudLayout.MERCHANT_ROW, List.Width, MainHudLayout.MERCHANT_ROW);

    /// <summary>
    ///     The place at <paramref name="index" /> of the grid, from 0: across each row, from the top left. A grid that shows
    ///     fewer rows than it has places a slot at the index of its place among the rows that show.
    /// </summary>
    public Rectangle SlotAt(int index) => MainHudLayout.GridSlot(new Point(GridLeft, GridTop), MainHudLayout.INVENTORY_COLUMNS, Pitch, index);
}

/// <summary>The parts of the Equipment window in its content (<see cref="MainHudLayout.EquipmentIn" />).</summary>
/// <param name="Slots">The slot of each entry of <see cref="Windows.EquipmentSlots.All" />, in its order.</param>
/// <param name="Model">The character model, between the columns.</param>
/// <param name="Stats">Personal View, at the right.</param>
internal sealed record EquipmentLayout(IReadOnlyList<Rectangle> Slots, Rectangle Model, Rectangle Stats);

/// <summary>The parts of the Inspect window in its content (<see cref="MainHudLayout.InspectIn" />).</summary>
/// <param name="Slots">The slot of each entry of <see cref="Windows.EquipmentSlots.All" />, as the Equipment window places them.</param>
internal sealed record InspectLayout(
    IReadOnlyList<Rectangle> Slots,
    Rectangle Model,
    Rectangle Portrait,
    IReadOnlyList<Rectangle> Labels,
    IReadOnlyList<Rectangle> Values,
    Rectangle ProfileText);

/// <summary>The parts of the Details window in its content (<see cref="MainHudLayout.DetailsIn" />).</summary>
/// <param name="Labels">The label of each field row: Name, Class, Species, Guild, Rank, Nation, Title.</param>
/// <param name="Values">The value of each field row.</param>
/// <param name="Portrait">The portrait, at the top right.</param>
/// <param name="ProfileText">The profile text; the profile text editor takes the same size.</param>
/// <param name="Stats">The box of the stat raise.</param>
/// <param name="Activity">The box of the Activity Log.</param>
/// <param name="Remaining">The points that remain, left of Confirm.</param>
/// <param name="Confirm">The Confirm button.</param>
internal sealed record DetailsLayout(
    IReadOnlyList<Rectangle> Labels,
    IReadOnlyList<Rectangle> Values,
    Rectangle Portrait,
    Rectangle ProfileText,
    Rectangle Stats,
    Rectangle Activity,
    Rectangle Remaining,
    Rectangle Confirm)
{
    private const int PAD = MainHudLayout.DETAILS_BOX_PAD;
    private const int ARROW = MainHudLayout.DETAILS_ARROW;

    /// <summary>The label of stat row <paramref name="index" /> (STR to DEX).</summary>
    public Rectangle StatLabel(int index) => new(Stats.X + PAD, RowY(index), MainHudLayout.DETAILS_STAT_LABEL, ARROW);

    /// <summary>The value and the pending points of stat row <paramref name="index" />.</summary>
    public Rectangle StatValue(int index) => new(Stats.X + PAD + MainHudLayout.DETAILS_STAT_LABEL, RowY(index), MainHudLayout.DETAILS_STAT_VALUE, ARROW);

    /// <summary>The up arrow of stat row <paramref name="index" />, a gap left of the down arrow.</summary>
    public Rectangle Raise(int index) => Lower(index) with { X = Lower(index).X - MainHudLayout.DETAILS_ARROW_GAP - ARROW };

    /// <summary>The down arrow of stat row <paramref name="index" />, at the right of the box.</summary>
    public Rectangle Lower(int index) => new(Stats.Right - PAD - ARROW, RowY(index), ARROW, ARROW);

    /// <summary>The lines of the Activity Log that the box holds.</summary>
    public int ActivityLineCount => Math.Max(0, (Activity.Height - 2 * PAD) / MainHudLayout.DETAILS_ACTIVITY_LINE);

    /// <summary>Line <paramref name="index" /> of the Activity Log, from the top.</summary>
    public Rectangle ActivityLine(int index)
        => new(Activity.X + PAD, Activity.Y + PAD + index * MainHudLayout.DETAILS_ACTIVITY_LINE, Activity.Width - 2 * PAD, MainHudLayout.DETAILS_ACTIVITY_LINE);

    private int RowY(int index) => Stats.Y + PAD + index * MainHudLayout.DETAILS_STAT_PITCH;
}

/// <summary>
///     The parts of the group unit frames (<see cref="MainHudLayout.GroupFramesIn" />): the box on the screen, and the frames
///     and the buttons relative to the box.
/// </summary>
/// <param name="Box">The box on the screen at <see cref="MainHudLayout.GroupFramesAt" />, around the frames and the row.</param>
/// <param name="Frames">The frame of each mate that shows, in the order of the mates.</param>
/// <param name="Fold">The fold button at the left of the row.</param>
/// <param name="Add">The + button at the right of the row.</param>
/// <param name="Grid">True for the small frames of the grid, which have no mana bar.</param>
internal sealed record GroupFramesLayout(Rectangle Box, IReadOnlyList<Rectangle> Frames, Rectangle Fold, Rectangle Add, bool Grid);

/// <summary>The parts of the Group Recruitment window in its content (<see cref="MainHudLayout.GroupRecruitmentIn" />).</summary>
internal sealed record GroupRecruitmentLayout(
    Rectangle NameLabel,
    Rectangle Name,
    Rectangle SizeLabel,
    Rectangle Size,
    Rectangle LevelLabel,
    Rectangle LevelLowest,
    Rectangle LevelDash,
    Rectangle LevelHighest,
    Rectangle NoteLabel,
    Rectangle Note,
    Rectangle Tabs,
    Rectangle Page,
    IReadOnlyList<Rectangle> Options,
    IReadOnlyList<Rectangle> Wanted,
    IReadOnlyList<Rectangle> Slashes,
    IReadOnlyList<Rectangle> Current,
    Rectangle Status,
    Rectangle TotalLabel,
    Rectangle Total,
    Rectangle Remove,
    Rectangle Ok,
    Rectangle Cancel);

/// <summary>
///     The parts of the chat box in one of its states (<see cref="MainHudLayout.ChatBoxIn" />): the bounds on the screen, and
///     the other parts in the coordinates of the box.
/// </summary>
/// <param name="Bounds">The box on the screen.</param>
/// <param name="Frame">The part of the box that draws the frame: the box, the bar of a hidden box, or the frame of focused chat.</param>
/// <param name="Row">The tab row, which takes the mouse between the tabs and moves the windowed box.</param>
/// <param name="TabsLeft">The left of the first tab.</param>
/// <param name="TabRowWidth">The width of the tabs and the + button.</param>
/// <param name="Hide">The hide button of the windowed box, or the show button of the bar.</param>
/// <param name="Max">The max button of the windowed box.</param>
/// <param name="Input">The chat input; in the bar of a hidden box also the newest message.</param>
/// <param name="Log">The lines and their scroll bar.</param>
/// <param name="LineArea">The height of the lines, from the top of <paramref name="Log" />.</param>
/// <param name="Buttons">The Emotes, Start Journal and Windowed buttons of focused chat.</param>
internal sealed record ChatBoxLayout(
    Rectangle Bounds,
    Rectangle Frame,
    Rectangle Row,
    int TabsLeft,
    int TabRowWidth,
    Rectangle Hide,
    Rectangle Max,
    Rectangle Input,
    Rectangle Log,
    int LineArea,
    IReadOnlyList<Rectangle> Buttons);

/// <summary>The parts of the Mail window in its content (<see cref="MainHudLayout.MailIn" />).</summary>
internal sealed record MailLayout(Rectangle Boxes, Rectangle Toolbar, Rectangle Body);

/// <summary>
///     The parts of a reply or a new post in the Mail window (<see cref="MainHudLayout.MailReplyIn" />): the original and
///     the divider under it (empty with no original), the bar of X, ^ and Send, and the form.
/// </summary>
internal sealed record MailReplyLayout(Rectangle Original, Rectangle Divider, Rectangle Bar, Rectangle Form);

/// <summary>The parts of the Diary window in its content (<see cref="MainHudLayout.DiaryIn" />).</summary>
internal sealed record DiaryLayout(Rectangle Header, Rectangle Tools, Rectangle List, Rectangle Toolbar, Rectangle Info, Rectangle Body);

/// <summary>The parts of the Help window in its content (<see cref="MainHudLayout.HelpIn" />).</summary>
internal sealed record HelpLayout(Rectangle Search, Rectangle Clear, Rectangle Topics, Rectangle Topic, Rectangle Report);
