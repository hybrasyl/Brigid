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
///     The two pages of the Stats tab of a retail layout (BRIG-156 D-E12): a caption and a value in each cell, in a
///     box, in the order and the groups of the retail panels (<c>_nstatus</c>, and <c>_nstatur</c> for the one row of Mini). While the player has stat
///     points, an arrow at the right of each stat raises it at once, as on retail.
/// </summary>
internal sealed class RetailStatsTab : UIPanel
{
    private const int PAD = 4;
    private const int ROW_PITCH = 19;
    private const int ARROW_X = 74;

    /// <summary>A value of a page in its box, with the caption at the left end and the value at the right end, from <paramref name="X" />.</summary>
    internal readonly record struct Cell(string Caption, Rectangle Box, int X, Func<PlayerAttributes, string> Value)
    {
        public Rectangle CaptionBounds => new(Box.X + PAD, Box.Y + RetailHudRects.TEXT_TOP, X - Box.X - PAD, TextRenderer.CHAR_HEIGHT);
        public Rectangle ValueBounds => new(X, Box.Y + RetailHudRects.TEXT_TOP, Box.Right - PAD - X, TextRenderer.CHAR_HEIGHT);
    }

    /// <summary>The first page of three rows: the stats on five lines, and the other values on the same lines but the middle one.</summary>
    internal static readonly IReadOnlyList<Cell> Main =
    [
        new("STR", Box(8, Line(0), 64), 45, a => Text(a.Str)),
        new("INT", Box(8, Line(1), 64), 45, a => Text(a.Int)),
        new("WIS", Box(8, Line(2), 64), 45, a => Text(a.Wis)),
        new("CON", Box(8, Line(3), 64), 45, a => Text(a.Con)),
        new("DEX", Box(8, Line(4), 64), 45, a => Text(a.Dex)),
        new("HP", Box(95, Line(0), 218), 131, a => $"{a.CurrentHp} / {a.MaxHp}"),
        new("MP", Box(95, Line(1), 218), 131, a => $"{a.CurrentMp} / {a.MaxMp}"),
        new("EXP", Box(95, Line(3), 106), 131, a => Text(a.TotalExp)),
        new("AEXP", Box(207, Line(3), 106), 243, a => Text(a.TotalAbility)),
        new("GOLD", Box(95, Line(4), 106), 131, a => Text(a.Gold)),
        new("GP", Box(207, Line(4), 106), 243, a => Text(a.GamePoints)),
        new("LEV", Box(319, Line(0), 117), 374, a => Text(a.Level)),
        new("NEXT", Box(319, Line(1), 117), 360, a => Text(a.ToNextLevel)),
        new("AB", Box(319, Line(3), 117), 374, a => Text(a.Ability)),
        new("NEXT", Box(319, Line(4), 117), 360, a => Text(a.ToNextAbility))
    ];

    /// <summary>The second page of three rows.</summary>
    internal static readonly IReadOnlyList<Cell> Extended =
    [
        new("Attack", Box(95, 20, 132), 150, a => a.OffenseElement.Name),
        new("Defense", Box(95, 46, 132), 150, a => a.DefenseElement.Name),
        new("Magic", Box(95, 72, 132), 150, a => $"{a.MagicResistancePercent}%"),
        new("AC", Box(265, 20, 84), 309, a => Text(a.Ac)),
        new("DMG", Box(265, 46, 84), 309, a => Text(a.Dmg)),
        new("HIT", Box(265, 72, 84), 309, a => Text(a.Hit))
    ];

    /// <summary>The first page of the one row of Mini.</summary>
    internal static readonly IReadOnlyList<Cell> MainRow =
    [
        new("EXP", Box(8, 5, 111), 48, a => Text(a.TotalExp)),
        new("GOLD", Box(8, 24, 111), 48, a => Text(a.Gold)),
        new("HP", Box(125, 5, 188), 155, a => $"{a.CurrentHp} / {a.MaxHp}"),
        new("MP", Box(125, 24, 188), 155, a => $"{a.CurrentMp} / {a.MaxMp}"),
        new("LEV", Box(319, 5, 117), 374, a => Text(a.Level)),
        new("NEXT", Box(319, 24, 117), 360, a => Text(a.ToNextLevel))
    ];

    /// <summary>The second page of the one row of Mini.</summary>
    internal static readonly IReadOnlyList<Cell> ExtendedRow =
    [
        new("ATK", Box(8, 14, 86), 34, a => a.OffenseElement.Name),
        new("DEF", Box(100, 14, 86), 126, a => a.DefenseElement.Name),
        new("MR", Box(192, 14, 86), 218, a => $"{a.MagicResistancePercent}%"),
        new("AC", Box(284, 14, 62), 310, a => Text(a.Ac)),
        new("DMG", Box(352, 5, 84), 378, a => Text(a.Dmg)),
        new("HIT", Box(352, 24, 84), 378, a => Text(a.Hit))
    ];

    private readonly StatRaise Raise;
    private readonly IconButton[] Arrows = new IconButton[StatRaise.Stats.Length];
    private readonly List<(HudBox Box, UILabel Caption, UILabel Value)> Rows = [];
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
            var box = new HudBox($"box_{i}", Rectangle.Empty);
            var caption = HudText.Label($"caption_{i}", ThemeRoles.TextTitle);
            var value = HudText.Label($"value_{i}", ThemeRoles.Text, HorizontalAlignment.Right);
            Rows.Add((box, caption, value));
            AddChild(box);
            AddChild(caption);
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
            var (box, caption, value) = Rows[i];
            box.Visible = caption.Visible = value.Visible = i < Cells.Count;

            if (i >= Cells.Count)
                continue;

            caption.Text = Cells[i].Caption;
            box.SetBounds(Cells[i].Box);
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

    private static Rectangle Box(int x, int y, int width) => new(x, y, width, RetailHudRects.BOX_HEIGHT);

    private static string Text(long value) => value.ToString(CultureInfo.InvariantCulture);
}
