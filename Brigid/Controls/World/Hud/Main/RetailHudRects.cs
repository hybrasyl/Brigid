#region
using Brigid.Controls.World.Hud.Main.Retail;
using Brigid.Definitions;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>
///     The rectangles of a retail layout, in virtual px on the 640 × 480 screen (BRIG-156 D-E11). They start from
///     the rectangles of the retail control files, copied one time, so the client reads no prefab: <c>_nbk_s</c> for Regular
///     and <c>_nbk_l</c> for Mini. A comment names each part that moved. The text of a value is 12 px high in the files; here
///     it is 13, so that its box is <see cref="BOX_HEIGHT" />. The controls of the Korean client (<c>WebShop</c>, <c>ShoppingBag</c>,
///     <c>SZ_IME</c>) are not here.
/// </summary>
internal sealed record RetailHudRects
{
    /// <summary>The viewport of the camera: <c>CAPTURE</c>, the world that the frame does not cover.</summary>
    public required Rectangle World { get; init; }

    /// <summary>The area of the tab that shows.</summary>
    public required Rectangle TabArea { get; init; }

    /// <summary>The chat lines, in the tab area.</summary>
    public required Rectangle ChatLines { get; init; }

    public required Rectangle ChatInput { get; init; }

    /// <summary>The tabs, in order: Inventory, Skills, Spells, Chat, Stats, Tools.</summary>
    public required IReadOnlyList<Rectangle> Tabs { get; init; }

    public required Rectangle Name { get; init; }
    public required Rectangle Health { get; init; }

    /// <summary>The number of the health; null on Mini, whose bar shows it.</summary>
    public Rectangle? HealthText { get; init; }

    public required Rectangle Mana { get; init; }

    /// <summary>The number of the mana; null on Mini, whose bar shows it.</summary>
    public Rectangle? ManaText { get; init; }

    public required Rectangle Zone { get; init; }
    public required Rectangle Tile { get; init; }
    public required Rectangle Weight { get; init; }
    public required Rectangle Latency { get; init; }

    /// <summary>The rectangle of each button.</summary>
    public required IReadOnlyDictionary<RetailButton, Rectangle> Buttons { get; init; }

    /// <summary>The line of the newest System message; null on Mini, which has none.</summary>
    public Rectangle? OrangeBar { get; init; }

    /// <summary>The server name and the TLS icon; null on Mini, which has none.</summary>
    public Rectangle? Server { get; init; }

    /// <summary>The upright effect strip at the right edge: <see cref="EFFECT_SLOTS" /> slots above the buttons, and as wide as them. No control file has it.</summary>
    public static readonly Rectangle Effects = new(621, 4, EFFECT_SIZE, EFFECT_SLOTS * EFFECT_PITCH);

    /// <summary>
    ///     The height of the box of a value. Most of the text has no letter below the baseline, so the line sits 1 px under
    ///     the middle (<see cref="TEXT_TOP" />), and a letter that goes below it still has 1 px to the border.
    /// </summary>
    public const int BOX_HEIGHT = 17;

    /// <summary>The top of the text line in the box of a value.</summary>
    public const int TEXT_TOP = 3;

    public const int EFFECT_SLOTS = 10;
    private const int EFFECT_PITCH = 21;
    private const int EFFECT_SIZE = 17;

    /// <summary>The slot <paramref name="index" /> of the strip, from the top, in the coordinates of the strip.</summary>
    public static Rectangle EffectSlotAt(int index) => new(0, index * EFFECT_PITCH, EFFECT_SIZE, EFFECT_SIZE);

    /// <summary>The strips of the frame around <see cref="World" />.</summary>
    public Rectangle TopEdge => new(0, 0, ChaosGame.VIRTUAL_WIDTH, World.Top);
    public Rectangle LeftEdge => new(0, World.Top, World.Left, World.Height);
    public Rectangle RightEdge => new(World.Right, World.Top, ChaosGame.VIRTUAL_WIDTH - World.Right, World.Height);
    public Rectangle BottomArea => new(0, World.Bottom, ChaosGame.VIRTUAL_WIDTH, ChaosGame.VIRTUAL_HEIGHT - World.Bottom);

    /// <summary>The retail HUD of the regular size (<c>_nbk_s</c>).</summary>
    public static readonly RetailHudRects Regular = new()
    {
        World = new Rectangle(3, 3, 616, 308),
        TabArea = new Rectangle(87, 332, 444, 108),
        ChatLines = new Rectangle(92, 338, 432, 96),
        ChatInput = new Rectangle(94, 444, 430, 12),

        //the fifth tab is 23 px high in the file, and the others 24
        Tabs =
        [
            new Rectangle(533, 326, 25, 24),
            new Rectangle(533, 350, 25, 24),
            new Rectangle(533, 374, 25, 24),
            new Rectangle(533, 398, 25, 24),
            new Rectangle(533, 422, 25, 23),
            new Rectangle(533, 446, 25, 24)
        ],
        //1 px lower in the file
        Name = new Rectangle(563, 337, 72, 13),

        //not the places of the file: the numbers are centred over and under the two columns, and the group is centred in the bottom area
        Health = new Rectangle(6, 334, 33, 123),
        HealthText = new Rectangle(9, 317, 60, 13),
        Mana = new Rectangle(39, 334, 33, 123),
        ManaText = new Rectangle(9, 461, 60, 13),

        //not the places of the file: with the three buttons at its left, the row is as wide as the tab area, and it has the same gap above and below
        Tile = new Rectangle(164, 462, 48, 13),
        Zone = new Rectangle(228, 462, 229, 13),
        Weight = new Rectangle(473, 462, 54, 13),

        //at y 306 in the retail file, on the line between the world and the bottom area; here it is clear of the line
        Latency = new Rectangle(592, 316, 12, 10),
        Buttons = new Dictionary<RetailButton, Rectangle>
        {
            //21 px in the file, over the first tab and the line of the bottom area; here they have the size of the buttons of the right edge
            [RetailButton.Expand] = new Rectangle(561, 313, 17, 17),
            [RetailButton.LayoutStep] = new Rectangle(621, 313, 17, 17),
            [RetailButton.Legend] = new Rectangle(568, 377, 18, 18),
            [RetailButton.Map] = new Rectangle(590, 377, 18, 18),
            [RetailButton.Group] = new Rectangle(612, 377, 18, 18),
            [RetailButton.Settings] = new Rectangle(568, 407, 18, 18),
            [RetailButton.Screenshot] = new Rectangle(590, 407, 18, 18),
            [RetailButton.Help] = new Rectangle(612, 407, 18, 18),
            //from x 81 at y 464 and 15 px high in the file; here they line up with the tab area and with the boxes of the values
            [RetailButton.Mail] = new Rectangle(87, 460, 21, 17),
            [RetailButton.GroupOpen] = new Rectangle(109, 460, 21, 17),
            [RetailButton.QuickScreenshot] = new Rectangle(131, 460, 21, 17),
            //18 px at x 620 in the file, which touches the border of the edge
            [RetailButton.PauseMenu] = new Rectangle(621, 218, 17, 17),
            [RetailButton.Boards] = new Rectangle(621, 240, 17, 17),
            [RetailButton.Community] = new Rectangle(621, 262, 17, 17),
            [RetailButton.Emotes] = new Rectangle(621, 284, 17, 17)
        },

        //the bar is 1 px lower in the file, and the server 1 px higher
        OrangeBar = new Rectangle(91, 315, 436, 13),
        Server = new Rectangle(564, 462, 72, 13)
    };

    /// <summary>The retail HUD with the larger world and the bottom strip of one row (<c>_nbk_l</c>).</summary>
    public static readonly RetailHudRects Mini = new()
    {
        World = new Rectangle(3, 3, 616, 403),
        TabArea = new Rectangle(87, 434, 444, 46),
        ChatLines = new Rectangle(92, 439, 432, 36),
        ChatInput = new Rectangle(94, 394, 430, 12),

        //at y 408 in the file; here the row has the same gap to the line of the bottom area as to the tab area
        Tabs =
        [
            new Rectangle(99, 409, 23, 23),
            new Rectangle(133, 409, 23, 23),
            new Rectangle(167, 409, 23, 23),
            new Rectangle(201, 409, 23, 23),
            new Rectangle(235, 409, 23, 23),
            new Rectangle(270, 409, 23, 23)
        ],
        Name = new Rectangle(6, 418, 72, 13),
        Health = new Rectangle(4, 439, 76, 16),
        Mana = new Rectangle(4, 458, 76, 16),

        //not the places of the file, whose boxes would lie over the tab area and over each other. The box of the zone is 2 px above the other two
        Zone = new Rectangle(537, 443, 95, 13),
        Tile = new Rectangle(589, 462, 44, 13),
        Weight = new Rectangle(537, 462, 42, 13),
        Latency = new Rectangle(299, 416, 12, 10),
        Buttons = new Dictionary<RetailButton, Rectangle>
        {
            [RetailButton.Expand] = new Rectangle(533, 411, 21, 21),
            [RetailButton.LayoutStep] = new Rectangle(619, 411, 21, 21),
            [RetailButton.Legend] = new Rectangle(320, 412, 18, 18),
            [RetailButton.Map] = new Rectangle(342, 412, 18, 18),
            [RetailButton.Group] = new Rectangle(364, 412, 18, 18),
            [RetailButton.Settings] = new Rectangle(464, 412, 18, 18),
            [RetailButton.Screenshot] = new Rectangle(486, 412, 18, 18),
            [RetailButton.Help] = new Rectangle(508, 412, 18, 18),
            [RetailButton.Mail] = new Rectangle(392, 412, 18, 18),
            [RetailButton.GroupOpen] = new Rectangle(414, 412, 18, 18),
            [RetailButton.QuickScreenshot] = new Rectangle(436, 412, 18, 18),
            //18 px at x 620 and 2 px lower in the file, over the border of the edge and the line of the bottom area
            [RetailButton.PauseMenu] = new Rectangle(621, 322, 17, 17),
            [RetailButton.Boards] = new Rectangle(621, 344, 17, 17),
            [RetailButton.Community] = new Rectangle(621, 366, 17, 17),
            [RetailButton.Emotes] = new Rectangle(621, 388, 17, 17)
        }
    };

    /// <summary>The rectangles of <paramref name="layout" />, or null for the new HUD, whose rectangles are in <see cref="MainHudLayout" />.</summary>
    public static RetailHudRects? Of(HudLayout layout)
        => layout switch
        {
            HudLayout.Regular => Regular,
            HudLayout.Mini    => Mini,
            _                 => null
        };
}
