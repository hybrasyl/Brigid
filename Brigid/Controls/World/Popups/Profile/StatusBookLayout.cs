#region
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main;
using Brigid.Extensions;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Popups.Profile;

/// <summary>
///     The places of the status book of the retail layouts (BRIG-156 E4), from the retail wireframe. The wireframe has the
///     numbers of the screen, and <see cref="OnPage" /> gives each part of a page its place on the page. The slots keep the
///     arrangement of the retail control file <c>_nui_eq</c>.
/// </summary>
internal static class StatusBookLayout
{
    /// <summary>The window on the screen, on both retail layouts.</summary>
    public static readonly Rectangle Window = new(3, 3, 616, 308);

    /// <summary>The title, in the window.</summary>
    public static readonly Rectangle Title = InWindow(103, 7, 416, 16);

    public static readonly Rectangle Close = InWindow(599, 8, TitleRowSizes.BUTTON, TitleRowSizes.BUTTON);
    public static readonly Rectangle Group = InWindow(9, 8, TitleRowSizes.BUTTON, TitleRowSizes.BUTTON);

    public const int TAB_WIDTH = 54;
    public const int TAB_HEIGHT = 24;
    public const int TAB_GAP = 1;

    /// <summary>The top left corner of the first tab, in the window.</summary>
    public static readonly Point Tabs = InWindow(559, 25, 0, 0).Location;

    /// <summary>The page of each tab, on the screen: the column headers start 2 px above the first tab.</summary>
    public static readonly Rectangle PageOnScreen = new(9, 23, 546, 283);

    /// <summary>The page of each tab, in the window.</summary>
    public static readonly Rectangle Page = InWindow(PageOnScreen.X, PageOnScreen.Y, PageOnScreen.Width, PageOnScreen.Height);

    /// <summary>The page of the legend and of the album, in the window: they have no header, so they start beside the first tab.</summary>
    public static readonly Rectangle PageWithNoHeader = InWindow(9, 25, 546, 280);

    // ── Equip ──

    /// <summary>The slots, the figure and the status of another player are lower, because that book shows no stats.</summary>
    public const int OTHER_SLOTS_DOWN = 34;

    private const int SLOT = 32;

    /// <summary>The place of each slot of the wire.</summary>
    public static readonly IReadOnlyDictionary<EquipmentSlot, Rectangle> Slots = new Dictionary<EquipmentSlot, Rectangle>
    {
        [EquipmentSlot.Helmet] = OnPage(113, 29, SLOT, SLOT),
        [EquipmentSlot.OverHelm] = OnPage(113, 66, SLOT, SLOT),
        [EquipmentSlot.Earrings] = OnPage(62, 39, SLOT, SLOT),
        [EquipmentSlot.Necklace] = OnPage(163, 38, SLOT, SLOT),
        [EquipmentSlot.Overcoat] = OnPage(9, 78, SLOT, SLOT),
        [EquipmentSlot.Armor] = OnPage(47, 78, SLOT, SLOT),
        [EquipmentSlot.Accessory1] = OnPage(180, 78, SLOT, SLOT),
        [EquipmentSlot.Accessory2] = OnPage(218, 78, SLOT, SLOT),
        [EquipmentSlot.Accessory3] = OnPage(218, 117, SLOT, SLOT),
        [EquipmentSlot.Weapon] = OnPage(47, 117, SLOT, SLOT),
        [EquipmentSlot.Shield] = OnPage(180, 117, SLOT, SLOT),
        [EquipmentSlot.LeftGaunt] = OnPage(9, 156, SLOT, SLOT),
        [EquipmentSlot.LeftRing] = OnPage(47, 156, SLOT, SLOT),
        [EquipmentSlot.RightRing] = OnPage(180, 156, SLOT, SLOT),
        [EquipmentSlot.RightGaunt] = OnPage(218, 156, SLOT, SLOT),
        [EquipmentSlot.Greaves] = OnPage(62, 195, SLOT, SLOT),
        [EquipmentSlot.Boots] = OnPage(113, 199, SLOT, SLOT),
        [EquipmentSlot.Belt] = OnPage(163, 195, SLOT, SLOT)
    };

    public static readonly Rectangle Figure = OnPage(72, 96, 110, 84);
    public static readonly Rectangle Status = OnPage(90, 173, 80, 12);

    /// <summary>The place of a stat: three pairs of a caption and a value in each of the two rows.</summary>
    public static (Rectangle Caption, Rectangle Value) Stat(int column, int row)
    {
        (int Caption, int Value) x = column switch
        {
            0 => (9, 46),
            1 => (94, 131),
            _ => (178, 216)
        };

        var y = 268 + row * 20;

        return (OnPage(x.Caption, y, 34, RetailHudRects.BOX_HEIGHT), OnPage(x.Value, y, 34, RetailHudRects.BOX_HEIGHT));
    }

    private const int FIELD_PITCH = 20;

    public static Rectangle FieldLabel(int row) => OnPage(257, 25 + row * FIELD_PITCH, 58, 16);

    public static Rectangle FieldValue(int row) => OnPage(319, 25 + row * FIELD_PITCH, 136, 15);

    public static readonly Rectangle Portrait = OnPage(459, 25, 96, 96);
    public static readonly Rectangle NationBadge = OnPage(257, 141, 67, 66);
    public static readonly Rectangle NationName = OnPage(332, 141, 223, 66);
    public static readonly Rectangle ProfileText = OnPage(257, 212, 298, 93);

    // ── Skills and Events ──

    /// <summary>The first column: a header line, then the list.</summary>
    public static readonly Rectangle LeftColumn = OnPage(9, 23, 270, 283);

    public static readonly Rectangle RightColumn = OnPage(285, 23, 270, 283);
    public const int HEADER_HEIGHT = 16;

    /// <summary>The top of the list in its column.</summary>
    public const int LIST_TOP = 19;

    public const int ROW_HEIGHT = 43;
    public const int ROW_PITCH = 44;

    /// <summary>The space between a row and the scroll bar.</summary>
    public const int ROW_BAR_GAP = 2;

    public static readonly Rectangle PreviousCircles = OnPage(9, 23, 16, 16);
    public static readonly Rectangle NextCircles = OnPage(539, 23, 16, 16);

    // ── Family ──

    private const int FAMILY_WIDTH = 100;
    private const int LEFT_CENTRE = 163;
    private const int MIDDLE_CENTRE = 282;
    private const int RIGHT_CENTRE = 401;

    /// <summary>The ten fields: the mother, the father, two sons, and six brothers in rows of three.</summary>
    public static readonly IReadOnlyList<Rectangle> FamilyFields =
    [
        Family(229, 80), Family(335, 80),
        Family(LEFT_CENTRE, 140), Family(LEFT_CENTRE, 162),
        Family(LEFT_CENTRE, 220), Family(MIDDLE_CENTRE, 220), Family(RIGHT_CENTRE, 220),
        Family(LEFT_CENTRE, 242), Family(MIDDLE_CENTRE, 242), Family(RIGHT_CENTRE, 242)
    ];

    public static readonly Rectangle FamilySelf = Family(MIDDLE_CENTRE, 140);
    public static readonly Rectangle FamilySpouse = Family(RIGHT_CENTRE, 140);

    /// <summary>The caption over a box of the Family page.</summary>
    public static Rectangle CaptionOver(Rectangle box) => new(box.X, box.Y - 15, box.Width, 15);

    private static Rectangle Family(int centre, int y) => OnPage(centre - FAMILY_WIDTH / 2, y, FAMILY_WIDTH, RetailHudRects.BOX_HEIGHT);

    private static Rectangle InWindow(int x, int y, int width, int height) => new Rectangle(x, y, width, height).RelativeTo(Window.Location);

    private static Rectangle OnPage(int x, int y, int width, int height) => new Rectangle(x, y, width, height).RelativeTo(PageOnScreen.Location);
}
