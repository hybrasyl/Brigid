#region
using System.Globalization;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Extensions;
using Brigid.Rendering;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main.Retail;

/// <summary>
///     The two pages of the Stats tab of a retail layout (BRIG-156 D-E12), as the retail wireframe draws them: a raised
///     caption, and its value in an inset box at the right of it. While the player has stat points, an arrow at the right
///     of each stat raises it at once, as on retail.
/// </summary>
internal sealed class RetailStatsTab : UIPanel
{
    //a caption is centred, so it needs less room at its ends than a value
    private const int CAPTION_PAD = 1;
    private const int VALUE_PAD = 3;
    private const int ROW_PITCH = 19;
    private const int ARROW_X = 67;

    /// <summary>
    ///     A value of a page: the raised box of its caption and the inset box of the value. A maximum has no box of its own
    ///     for a caption: it is at the right of the current value.
    /// </summary>
    internal readonly record struct Cell(string Caption, Rectangle? CaptionBox, Rectangle ValueBox, Func<PlayerAttributes, string> Value)
    {
        public Rectangle CaptionBounds => CaptionBox is { } box ? TextIn(box, CAPTION_PAD) : Rectangle.Empty;
        public Rectangle ValueBounds => TextIn(ValueBox, VALUE_PAD);

        private static Rectangle TextIn(Rectangle box, int pad) => new(box.X + pad, box.Y + RetailHudRects.TEXT_TOP, box.Width - 2 * pad, TextRenderer.CHAR_HEIGHT);
    }

    /// <summary>The first page of three rows: the stats on five lines, and the other values in two pairs of lines.</summary>
    internal static readonly IReadOnlyList<Cell> Main =
    [
        At("STR", 8, Line(0), 25, 37, 25, a => Text(a.Str)),
        At("INT", 8, Line(1), 25, 37, 25, a => Text(a.Int)),
        At("WIS", 8, Line(2), 25, 37, 25, a => Text(a.Wis)),
        At("CON", 8, Line(3), 25, 37, 25, a => Text(a.Con)),
        At("DEX", 8, Line(4), 25, 37, 25, a => Text(a.Dex)),
        At("HP", 95, 7, 25, 125, 92, a => Text(a.CurrentHp)),
        Maximum("MAXHP", 221, 7, 92, a => Text(a.MaxHp)),
        At("MP", 95, 28, 25, 125, 92, a => Text(a.CurrentMp)),
        Maximum("MAXMP", 221, 28, 92, a => Text(a.MaxMp)),
        At("EXP", 95, 62, 30, 129, 72, a => Text(a.TotalExp)),
        At("AEXP", 207, 62, 30, 241, 72, a => Text(a.TotalAbility)),
        At("GOLD", 95, 83, 30, 129, 72, a => Text(a.Gold)),
        At("GP", 207, 83, 30, 241, 72, a => Text(a.GamePoints)),
        At("LEVEL", 319, 7, 34, 355, 81, a => Text(a.Level)),
        At("NEXT", 319, 28, 34, 355, 81, a => Text(a.ToNextLevel)),
        At("AB", 319, 62, 34, 355, 81, a => Text(a.Ability)),
        At("NEXT", 319, 83, 34, 355, 81, a => Text(a.ToNextAbility))
    ];

    /// <summary>The second page of three rows.</summary>
    internal static readonly IReadOnlyList<Cell> Extended =
    [
        At("Attack", 95, 20, 50, 149, 78, a => a.OffenseElement.Name),
        At("Defense", 95, 46, 50, 149, 78, a => a.DefenseElement.Name),
        At("Magic", 95, 72, 50, 149, 78, a => $"{a.MagicResistancePercent}%"),
        At("AC", 265, 20, 30, 299, 50, a => Text(a.Ac)),
        At("DMG", 265, 46, 30, 299, 50, a => Text(a.Dmg)),
        At("HIT", 265, 72, 30, 299, 50, a => Text(a.Hit))
    ];

    /// <summary>The first page of the one row of Mini.</summary>
    internal static readonly IReadOnlyList<Cell> MainRow =
    [
        At("EXP", 8, 5, 30, 42, 77, a => Text(a.TotalExp)),
        At("GOLD", 8, 24, 30, 42, 77, a => Text(a.Gold)),
        At("HP", 125, 5, 25, 154, 78, a => Text(a.CurrentHp)),
        Maximum("MAXHP", 236, 5, 77, a => Text(a.MaxHp)),
        At("MP", 125, 24, 25, 154, 78, a => Text(a.CurrentMp)),
        Maximum("MAXMP", 236, 24, 77, a => Text(a.MaxMp)),
        At("LEVEL", 319, 5, 34, 355, 81, a => Text(a.Level)),
        At("NEXT", 319, 24, 34, 355, 81, a => Text(a.ToNextLevel))
    ];

    /// <summary>The second page of the one row of Mini.</summary>
    internal static readonly IReadOnlyList<Cell> ExtendedRow =
    [
        At("ATK", 8, 14, 25, 36, 58, a => a.OffenseElement.Name),
        At("DEF", 100, 14, 25, 128, 58, a => a.DefenseElement.Name),
        At("MR", 192, 14, 25, 220, 58, a => $"{a.MagicResistancePercent}%"),
        At("AC", 284, 14, 25, 312, 34, a => Text(a.Ac)),
        At("DMG", 352, 5, 25, 380, 56, a => Text(a.Dmg)),
        At("HIT", 352, 24, 25, 380, 56, a => Text(a.Hit))
    ];

    private readonly StatRaise Raise;
    private readonly IconButton[] Arrows = new IconButton[StatRaise.Stats.Length];
    private readonly List<(ReliefBox CaptionBox, UILabel Caption, ReliefBox ValueBox, UILabel Value)> Rows = [];
    private IReadOnlyList<Cell> Cells = [];
    private PlayerAttributes? Shown;

    /// <param name="raise">The stat points; null for new ones.</param>
    public RetailStatsTab(StatRaise? raise = null)
    {
        Raise = raise ?? new StatRaise();
        Name = "stats_tab";
        IsPassThrough = true;

        for (var i = 0; i < Main.Count; i++)
        {
            var captionBox = new ReliefBox($"caption_box_{i}", true);
            var valueBox = new ReliefBox($"value_box_{i}", false);
            var caption = HudText.Label($"caption_{i}", ThemeRoles.TextTitle, HorizontalAlignment.Center);
            var value = HudText.Label($"value_{i}", ThemeRoles.Text, HorizontalAlignment.Right);
            //the caption box draws the button part, so the caption has the edge of a text on a button
            caption.OnButton = ButtonFaceState.Normal;
            Rows.Add((captionBox, caption, valueBox, value));
            AddChild(captionBox);
            AddChild(caption);
            AddChild(valueBox);
            AddChild(value);
        }

        for (var i = 0; i < Arrows.Length; i++)
        {
            var stat = StatRaise.Stats[i];
            var arrow = new IconButton(ThemeRoles.IconDetailsRaise, new Rectangle(ARROW_X, Line(i), RetailHudRects.BOX_HEIGHT, RetailHudRects.BOX_HEIGHT))
            {
                Name = $"raise_{stat.ToString().ToLowerInvariant()}",
                TooltipLines = () => [TooltipLine.Themed($"Raise {stat}", ThemeRoles.Text), TooltipLine.Themed($"Stat points: {Raise.Remaining}", ThemeRoles.TextDisabled)],
                Visible = false
            };
            arrow.Clicked += () => RaiseStat(stat);
            Arrows[i] = arrow;
            AddChild(arrow);
        }

        LayOut(3, false);
    }

    /// <summary>A click on the arrow of a stat: the world screen sends one point.</summary>
    public event Action<Stat>? RaiseRequested;

    internal string ValueOf(string caption)
    {
        for (var i = 0; i < Cells.Count; i++)
            if (Cells[i].Caption == caption)
                return Rows[i].Value.Text;

        throw new ArgumentException(caption);
    }

    internal IconButton ArrowOf(Stat stat) => Arrows[Array.IndexOf(StatRaise.Stats, stat)];

    /// <summary>
    ///     Shows the first page, or with <paramref name="extended" /> the second one, which has no arrows, for the three rows
    ///     or the one row of Mini.
    /// </summary>
    public void LayOut(int rows, bool extended)
    {
        Cells = (extended, rows) switch
        {
            (false, 1) => MainRow,
            (true, 1)  => ExtendedRow,
            (false, _) => Main,
            _          => Extended
        };

        for (var i = 0; i < Rows.Count; i++)
        {
            var (captionBox, caption, valueBox, value) = Rows[i];
            valueBox.Visible = value.Visible = i < Cells.Count;
            captionBox.Visible = caption.Visible = (i < Cells.Count) && Cells[i].CaptionBox is not null;

            if (i >= Cells.Count)
                continue;

            caption.Text = Cells[i].Caption;
            captionBox.SetBounds(Cells[i].CaptionBox ?? Rectangle.Empty);
            valueBox.SetBounds(Cells[i].ValueBox);
            caption.SetBounds(Cells[i].CaptionBounds);
            value.SetBounds(Cells[i].ValueBounds);
        }

        ShowValues();
        ShowArrows();
    }

    /// <summary>Shows the values of <paramref name="attributes" />.</summary>
    public void ShowAttributes(PlayerAttributes attributes)
    {
        Shown = attributes;
        Raise.SetUnspent(attributes.UnspentPoints);
        ShowValues();
        ShowArrows();
    }

    //the points of a raise count as spent until the server answers, or for 2 s, so the arrows are not only from the answer
    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        ShowArrows();
    }

    private void ShowValues()
    {
        if (Shown is null)
            return;

        for (var i = 0; i < Cells.Count; i++)
            Rows[i].Value.Text = Cells[i].Value(Shown);
    }

    private void ShowArrows()
    {
        var show = ReferenceEquals(Cells, Main) && (Raise.Remaining > 0);

        foreach (var arrow in Arrows)
            arrow.Visible = show;
    }

    private void RaiseStat(Stat stat)
    {
        if (!Raise.Add(stat))
            return;

        foreach (var point in Raise.Confirm())
            RaiseRequested?.Invoke(point);

        ShowArrows();
    }

    private static int Line(int index) => 7 + index * ROW_PITCH;

    private static Cell At(string caption, int x, int y, int width, int valueX, int valueWidth, Func<PlayerAttributes, string> value)
        => new(caption, Box(x, y, width), Box(valueX, y, valueWidth), value);

    private static Cell Maximum(string name, int x, int y, int width, Func<PlayerAttributes, string> value) => new(name, null, Box(x, y, width), value);

    private static Rectangle Box(int x, int y, int width) => new(x, y, width, RetailHudRects.BOX_HEIGHT);

    private static string Text(long value) => value.ToString(CultureInfo.InvariantCulture);
}
