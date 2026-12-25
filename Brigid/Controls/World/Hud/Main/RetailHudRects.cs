#region
using Brigid.Controls.World.Hud.Main.Retail;
using Brigid.Definitions;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>
///     The rectangles of a retail layout, in virtual px on the 640 × 480 screen (BRIG-156 D-E11). They are the rectangles
///     of the retail control files, copied one time, so the client reads no prefab: <c>_nbk_s</c> for Regular and
///     <c>_nbk_l</c> for Mini. The controls of the Korean client (<c>WebShop</c>, <c>ShoppingBag</c>, <c>CShot</c>,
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
    public required Rectangle HealthText { get; init; }
    public required Rectangle Mana { get; init; }
    public required Rectangle ManaText { get; init; }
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

    /// <summary>The upright effect strip at the right edge: <see cref="EFFECT_SLOTS" /> slots above the buttons. No control file has it.</summary>
    public static readonly Rectangle Effects = new(618, 2, 22, EFFECT_SLOTS * EFFECT_PITCH);

    public const int EFFECT_SLOTS = 10;
    private const int EFFECT_PITCH = 21;
    private const int EFFECT_SIZE = 18;

    /// <summary>The slot <paramref name="index" /> of the strip, from the top, in the coordinates of the strip.</summary>
    public static Rectangle EffectSlotAt(int index) => new((Effects.Width - EFFECT_SIZE) / 2, index * EFFECT_PITCH, EFFECT_SIZE, EFFECT_SIZE);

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
        Name = new Rectangle(563, 338, 72, 12),
        Health = new Rectangle(6, 331, 33, 123),
        HealthText = new Rectangle(6, 316, 60, 12),
        Mana = new Rectangle(39, 331, 33, 123),
        ManaText = new Rectangle(6, 463, 60, 12),
        Zone = new Rectangle(234, 464, 150, 12),
        Tile = new Rectangle(170, 464, 48, 12),
        Weight = new Rectangle(396, 464, 54, 12),
        //at y 306 in the retail file, on the line between the world and the bottom area; here it is clear of the line
        Latency = new Rectangle(592, 316, 12, 10),
        Buttons = new Dictionary<RetailButton, Rectangle>
        {
            [RetailButton.Expand] = new Rectangle(557, 310, 21, 21),
            [RetailButton.LayoutStep] = new Rectangle(619, 310, 21, 21),
            [RetailButton.Legend] = new Rectangle(568, 377, 18, 18),
            [RetailButton.Map] = new Rectangle(590, 377, 18, 18),
            [RetailButton.Group] = new Rectangle(612, 377, 18, 18),
            [RetailButton.Settings] = new Rectangle(568, 407, 18, 18),
            [RetailButton.Screenshot] = new Rectangle(590, 407, 18, 18),
            [RetailButton.Help] = new Rectangle(612, 407, 18, 18),
            [RetailButton.MailMark] = new Rectangle(81, 464, 21, 15),
            [RetailButton.GroupOpen] = new Rectangle(103, 464, 21, 15),
            [RetailButton.PauseMenu] = new Rectangle(620, 218, 18, 18),
            [RetailButton.Boards] = new Rectangle(620, 240, 18, 18),
            [RetailButton.Community] = new Rectangle(620, 262, 18, 18),
            [RetailButton.Emotes] = new Rectangle(620, 284, 18, 18)
        },
        OrangeBar = new Rectangle(91, 316, 436, 12),
        Server = new Rectangle(564, 461, 72, 12)
    };

    /// <summary>The retail HUD with the larger world and the bottom strip of one row (<c>_nbk_l</c>).</summary>
    public static readonly RetailHudRects Mini = new()
    {
        World = new Rectangle(3, 3, 616, 403),
        TabArea = new Rectangle(87, 434, 444, 46),
        ChatLines = new Rectangle(92, 439, 432, 36),
        ChatInput = new Rectangle(94, 394, 430, 12),
        Tabs =
        [
            new Rectangle(99, 408, 23, 23),
            new Rectangle(133, 408, 23, 23),
            new Rectangle(167, 408, 23, 23),
            new Rectangle(201, 408, 23, 23),
            new Rectangle(235, 408, 23, 23),
            new Rectangle(270, 408, 23, 23)
        ],
        Name = new Rectangle(6, 418, 72, 12),
        Health = new Rectangle(4, 439, 76, 16),
        HealthText = new Rectangle(14, 443, 60, 12),
        Mana = new Rectangle(4, 458, 76, 16),
        ManaText = new Rectangle(14, 462, 60, 12),
        Zone = new Rectangle(543, 437, 90, 12),
        Tile = new Rectangle(587, 462, 48, 12),
        Weight = new Rectangle(532, 462, 54, 12),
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
            [RetailButton.MailMark] = new Rectangle(392, 412, 18, 18),
            [RetailButton.GroupOpen] = new Rectangle(414, 412, 18, 18),
            [RetailButton.PauseMenu] = new Rectangle(620, 324, 18, 18),
            [RetailButton.Boards] = new Rectangle(620, 346, 18, 18),
            [RetailButton.Community] = new Rectangle(620, 368, 18, 18),
            [RetailButton.Emotes] = new Rectangle(620, 390, 18, 18)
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
