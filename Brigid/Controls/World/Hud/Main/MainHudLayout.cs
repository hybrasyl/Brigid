#region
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

    //the Abilities window (BRIG-149, the approved wireframe), in the content of its panel: the tabs at the left of the
    //first line and the page arrows with the page number at its right; the filters of the Abilities tab on the second
    //line; then two columns of eight rows. The window lays out from the size of its content, and the rows come closer
    //when the height is short
    public const int ABILITY_TAB_WIDTH = 82;
    public const int ABILITY_TAB_HEIGHT = 18;
    public const int ABILITY_ICON = 32;
    private const int ABILITY_FILTER_TOP = ABILITY_TAB_HEIGHT + 2;
    private const int ABILITY_LIST_TOP = ABILITY_FILTER_TOP + 18;
    public const int ABILITY_ARROW = 14;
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

    //the Inventory window (BRIG-150, the approved wireframe), in the content of its panel: the C, H and E buttons at the
    //right of the first line, a grid of 9 by 8 slots, and a last line with Q, the weight, the gold and the gold bag, and
    //the coin button. The slots are 32 px with a 1 px gap, as in the wireframe, and touch when the content is smaller
    public const int INVENTORY_COLUMNS = 9;
    public const int INVENTORY_ROWS = 8;
    public const int INVENTORY_SLOT = 32;
    public const int INVENTORY_BUTTON_WIDTH = 18;
    public const int INVENTORY_BUTTON_HEIGHT = 14;
    public const int INVENTORY_GOLD_BAG = 16;
    private const int INVENTORY_LINE = 16;
    private const int INVENTORY_LINE_GAP = 2;
    private const int INVENTORY_GRID_TOP = INVENTORY_LINE + INVENTORY_LINE_GAP;
    private const int INVENTORY_GAP = 4;
    private const int INVENTORY_BAG_GAP = 2;
    private const int INVENTORY_WEIGHT_WIDTH = 110;
    private const int INVENTORY_GOLD_WIDTH = 80;

    /// <summary>The parts of the Inventory window in a content of <paramref name="width" /> by <paramref name="height" />.</summary>
    public static InventoryLayout InventoryIn(int width, int height)
    {
        //the grid is one gap narrower than its pitches: the last slot has no gap after it
        var gridHeight = height - INVENTORY_GRID_TOP - INVENTORY_LINE_GAP - INVENTORY_LINE;
        var fit = Math.Min((width + 1) / INVENTORY_COLUMNS, (gridHeight + 1) / INVENTORY_ROWS);
        var pitch = Math.Clamp(fit, INVENTORY_SLOT, INVENTORY_SLOT + 1);
        var gridWidth = INVENTORY_COLUMNS * pitch - (pitch - INVENTORY_SLOT);
        var gridLeft = Math.Max(0, (width - gridWidth) / 2);

        var buttonY = (INVENTORY_LINE - INVENTORY_BUTTON_HEIGHT) / 2;
        var end = new Rectangle(width - INVENTORY_BUTTON_WIDTH, buttonY, INVENTORY_BUTTON_WIDTH, INVENTORY_BUTTON_HEIGHT);
        var home = end with { X = end.X - INVENTORY_BUTTON_WIDTH - INVENTORY_GAP };
        var compact = home with { X = home.X - INVENTORY_BUTTON_WIDTH - INVENTORY_GAP };

        var lineY = height - INVENTORY_LINE;
        var questItems = new Rectangle(0, lineY + buttonY, INVENTORY_BUTTON_WIDTH, INVENTORY_BUTTON_HEIGHT);
        var currency = questItems with { X = width - INVENTORY_BUTTON_WIDTH };
        var weight = new Rectangle(questItems.Right + INVENTORY_GAP, lineY, INVENTORY_WEIGHT_WIDTH, INVENTORY_LINE);
        var goldBag = new Rectangle(currency.X - INVENTORY_GAP - INVENTORY_GOLD_BAG, lineY, INVENTORY_GOLD_BAG, INVENTORY_GOLD_BAG);
        var gold = new Rectangle(goldBag.X - INVENTORY_BAG_GAP - INVENTORY_GOLD_WIDTH, lineY, INVENTORY_GOLD_WIDTH, INVENTORY_LINE);

        return new InventoryLayout(compact, home, end, gridLeft, INVENTORY_GRID_TOP, pitch, questItems, weight, goldBag, gold, currency);
    }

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
    public const int DETAILS_CONFIRM_HEIGHT = 18;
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

    //over the world: the chat box (BRIG-145) at the bottom left, the toast (BRIG-162) at the bottom right
    public static readonly Rectangle ChatBox = new(10, World.Bottom - 124, 248, 118);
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
    //button at its right, the lines down to the bottom, and the chat input at the bottom while it has the focus. While
    //it is hidden: the tab row at the bottom.
    public const int CHAT_TAB_HEIGHT = 13;
    public const int CHAT_TAB_GAP = 2;
    public const int CHAT_TAB_PAD = 8;
    public const int CHAT_TAB_MIN = 18;
    public const int CHAT_ROW_PAD = 3;
    public const int CHAT_SCROLL_WIDTH = 10;
    public const int CHAT_ROW_HEIGHT = CHAT_TAB_HEIGHT + 2 * CHAT_ROW_PAD;
    public static readonly Rectangle ChatShownRow = new(0, 0, ChatBox.Width, CHAT_ROW_HEIGHT);
    public static readonly Rectangle ChatCollapsedRow = new(0, ChatBox.Height - CHAT_ROW_HEIGHT, ChatBox.Width, CHAT_ROW_HEIGHT);
    public static readonly Rectangle ChatHideButton = new(ChatBox.Width - CHAT_ROW_PAD - 15, CHAT_ROW_PAD, 15, CHAT_TAB_HEIGHT);
    public static readonly Rectangle ChatLog = new(CHAT_ROW_PAD, CHAT_ROW_HEIGHT, ChatBox.Width - 2 * CHAT_ROW_PAD, ChatBox.Height - CHAT_ROW_HEIGHT - CHAT_ROW_PAD);
    public static readonly Rectangle ChatInput = new(CHAT_ROW_PAD, ChatBox.Height - CHAT_ROW_PAD - 15, ChatBox.Width - 2 * CHAT_ROW_PAD, 15);

    /// <summary>The width of the tabs of the chat box: from the left of the row to the hide button.</summary>
    public static int ChatTabRowWidth => ChatHideButton.Left - CHAT_TAB_GAP - CHAT_ROW_PAD;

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

    //the parts of the player plate, in the plate: the icon at the left, then two lines, the name over the level and class
    private const int PLATE_PAD = 3;
    private const int PLATE_TEXT_LEFT = PLATE_PAD + PLATE_ICON + 4;
    public static readonly Rectangle PlateIcon = new(PLATE_PAD, (PlayerPlate.Height - PLATE_ICON) / 2, PLATE_ICON, PLATE_ICON);
    public static readonly Rectangle PlateName = new(PLATE_TEXT_LEFT, 0, PlayerPlate.Width - PLATE_TEXT_LEFT - PLATE_PAD, PlayerPlate.Height / 2);
    public static readonly Rectangle PlateDetail = PlateName with { Y = PlayerPlate.Height / 2 };

    /// <summary>The row of window buttons, right-aligned; the space at its left is for the pet plate (BRIG-4).</summary>
    public static readonly Rectangle WindowButtons = new(260, BottomArea.Top + 70, World.Right - 260, 24);

    //a window button is a small symbol (D29); the symbol size is a placeholder that the layout step can change
    private const int WINDOW_BUTTON = 18;
    private const int WINDOW_BUTTON_PITCH = 30;

    /// <summary>The number of window buttons that the row holds.</summary>
    public static readonly int MaxWindowButtons = WindowButtons.Width / WINDOW_BUTTON_PITCH;

    /// <summary>
    ///     Window button <paramref name="index" /> of <paramref name="count" />, in the row: the row is right-aligned, so it
    ///     lays itself out again when a button is added or removed.
    /// </summary>
    public static Rectangle WindowButtonAt(int index, int count)
        => new(
            WindowButtons.Right - (count - index) * WINDOW_BUTTON_PITCH + (WINDOW_BUTTON_PITCH - WINDOW_BUTTON) / 2,
            WindowButtons.Y + (WindowButtons.Height - WINDOW_BUTTON) / 2,
            WINDOW_BUTTON,
            WINDOW_BUTTON);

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

/// <summary>The parts of the Inventory window in its content (<see cref="MainHudLayout.InventoryIn" />).</summary>
internal sealed record InventoryLayout(
    Rectangle Compact,
    Rectangle Home,
    Rectangle End,
    int GridLeft,
    int GridTop,
    int Pitch,
    Rectangle QuestItems,
    Rectangle Weight,
    Rectangle GoldBag,
    Rectangle Gold,
    Rectangle Currency)
{
    /// <summary>The slot at <paramref name="index" /> of the grid, from 0: across each row, from the top left.</summary>
    public Rectangle SlotAt(int index)
        => new(
            GridLeft + index % MainHudLayout.INVENTORY_COLUMNS * Pitch,
            GridTop + index / MainHudLayout.INVENTORY_COLUMNS * Pitch,
            MainHudLayout.INVENTORY_SLOT,
            MainHudLayout.INVENTORY_SLOT);
}

/// <summary>The parts of the Equipment window in its content (<see cref="MainHudLayout.EquipmentIn" />).</summary>
/// <param name="Slots">The slot of each entry of <see cref="Windows.EquipmentSlots.All" />, in its order.</param>
/// <param name="Model">The character model, between the columns.</param>
/// <param name="Stats">Personal View, at the right.</param>
internal sealed record EquipmentLayout(IReadOnlyList<Rectangle> Slots, Rectangle Model, Rectangle Stats);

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
