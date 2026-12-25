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
///     The Stats tab of a retail layout, or its second page (BRIG-156 D-E12): a caption and a value in each cell, at the
///     places of the retail panels (<c>_nstatus</c>, and <c>_nstatur</c> for the one row of Mini). While the player has stat
///     points, an arrow at the right of each stat raises it at once, as on retail.
/// </summary>
internal sealed class RetailStatsTab : UIPanel
{
    private const int LINE = TextRenderer.CHAR_HEIGHT;

    /// <summary>A value of a page, with its caption at the left.</summary>
    internal readonly record struct Cell(string Caption, int CaptionX, int X, int Y, int Right, Func<PlayerAttributes, string> Value)
    {
        public Rectangle CaptionBounds => new(CaptionX, Y, X - CaptionX, LINE);
        public Rectangle ValueBounds => new(X, Y, Right - X, LINE);
    }

    /// <summary>The first page of three rows.</summary>
    internal static readonly IReadOnlyList<Cell> Main =
    [
        new("STR", 8, 45, 10, 66, a => Text(a.Str)),
        new("INT", 8, 45, 29, 66, a => Text(a.Int)),
        new("WIS", 8, 45, 48, 66, a => Text(a.Wis)),
        new("CON", 8, 45, 67, 66, a => Text(a.Con)),
        new("DEX", 8, 45, 86, 66, a => Text(a.Dex)),
        new("HP", 95, 169, 13, 221, a => Text(a.CurrentHp)),
        new("/", 221, 227, 13, 279, a => Text(a.MaxHp)),
        new("MP", 95, 169, 35, 221, a => Text(a.CurrentMp)),
        new("/", 221, 227, 35, 279, a => Text(a.MaxMp)),
        new("EXP", 95, 133, 62, 195, a => Text(a.TotalExp)),
        new("AEXP", 208, 245, 62, 307, a => Text(a.TotalAbility)),
        new("GOLD", 95, 133, 84, 195, a => Text(a.Gold)),
        new("GP", 208, 253, 84, 307, a => Text(a.GamePoints)),
        new("LEV", 324, 374, 15, 430, a => Text(a.Level)),
        new("NEXT", 324, 364, 34, 430, a => Text(a.ToNextLevel)),
        new("AB", 324, 374, 63, 430, a => Text(a.Ability)),
        new("NEXT", 324, 364, 82, 430, a => Text(a.ToNextAbility))
    ];

    /// <summary>The second page of three rows.</summary>
    internal static readonly IReadOnlyList<Cell> Extended =
    [
        new("Attack", 60, 127, 23, 183, a => a.OffenseElement.Name),
        new("Defense", 60, 127, 49, 183, a => a.DefenseElement.Name),
        new("Magic", 60, 127, 75, 183, a => $"{a.MagicResistancePercent}%"),
        new("AC", 230, 274, 23, 306, a => Text(a.Ac)),
        new("DMG", 230, 274, 49, 306, a => Text(a.Dmg)),
        new("HIT", 230, 274, 75, 306, a => Text(a.Hit))
    ];

    /// <summary>The first page of the one row of Mini.</summary>
    internal static readonly IReadOnlyList<Cell> MainRow =
    [
        new("EXP", 8, 53, 11, 115, a => Text(a.TotalExp)),
        new("GOLD", 8, 53, 28, 115, a => Text(a.Gold)),
        new("HP", 140, 172, 11, 224, a => Text(a.CurrentHp)),
        new("/", 224, 230, 11, 282, a => Text(a.MaxHp)),
        new("MP", 140, 172, 28, 224, a => Text(a.CurrentMp)),
        new("/", 224, 230, 28, 282, a => Text(a.MaxMp)),
        new("LEV", 324, 374, 11, 430, a => Text(a.Level)),
        new("NEXT", 324, 364, 28, 430, a => Text(a.ToNextLevel))
    ];

    /// <summary>The second page of the one row of Mini.</summary>
    internal static readonly IReadOnlyList<Cell> ExtendedRow =
    [
        new("ATK", 5, 32, 19, 88, a => a.OffenseElement.Name),
        new("DEF", 96, 123, 19, 179, a => a.DefenseElement.Name),
        new("MR", 190, 217, 19, 273, a => $"{a.MagicResistancePercent}%"),
        new("AC", 292, 317, 19, 349, a => Text(a.Ac)),
        new("DMG", 366, 400, 11, 432, a => Text(a.Dmg)),
        new("HIT", 366, 400, 28, 432, a => Text(a.Hit))
    ];

    private readonly StatRaise Raise;
    private readonly IconButton[] Arrows = new IconButton[StatRaise.Stats.Length];
    private readonly List<(UILabel Caption, UILabel Value)> Labels = [];
    private readonly bool IsExtended;
    private IReadOnlyList<Cell> Cells = [];
    private PlayerAttributes? Shown;

    /// <param name="extended">True for the second page, which has no arrows.</param>
    /// <param name="raise">The stat points; null for new ones.</param>
    public RetailStatsTab(bool extended, StatRaise? raise = null)
    {
        IsExtended = extended;
        Raise = raise ?? new StatRaise();
        Name = extended ? "extended_stats_tab" : "stats_tab";
        IsPassThrough = true;

        for (var i = 0; i < Main.Count; i++)
        {
            var caption = HudText.Label($"caption_{i}", ThemeRoles.TextTitle);
            var value = HudText.Label($"value_{i}", ThemeRoles.Text, HorizontalAlignment.Right);
            Labels.Add((caption, value));
            AddChild(caption);
            AddChild(value);
        }

        for (var i = 0; i < Arrows.Length; i++)
        {
            var stat = StatRaise.Stats[i];
            var arrow = new IconButton(ThemeRoles.IconDetailsRaise, new Rectangle(71, 6 + i * 19, 16, 18))
            {
                Name = $"raise_{stat.ToString().ToLowerInvariant()}",
                TooltipLines = () => [TooltipLine.Themed($"Raise {stat}", ThemeRoles.Text), TooltipLine.Themed($"Stat points: {Raise.Remaining}", ThemeRoles.TextDisabled)],
                Visible = false
            };
            arrow.Clicked += () => RaiseStat(stat);
            Arrows[i] = arrow;
            AddChild(arrow);
        }

        LayOut(3);
    }

    /// <summary>A click on the arrow of a stat: the world screen sends one point.</summary>
    public event Action<Stat>? RaiseRequested;

    internal string ValueOf(string caption)
    {
        for (var i = 0; i < Cells.Count; i++)
            if (Cells[i].Caption == caption)
                return Labels[i].Value.Text;

        throw new ArgumentException(caption);
    }

    internal IconButton ArrowOf(Stat stat) => Arrows[Array.IndexOf(StatRaise.Stats, stat)];

    /// <summary>Shows the page of three rows, or the page of the one row of Mini.</summary>
    public void LayOut(int rows)
    {
        Cells = (IsExtended, rows) switch
        {
            (false, 1) => MainRow,
            (true, 1)  => ExtendedRow,
            (false, _) => Main,
            _          => Extended
        };

        for (var i = 0; i < Labels.Count; i++)
        {
            var (caption, value) = Labels[i];
            caption.Visible = value.Visible = i < Cells.Count;

            if (i >= Cells.Count)
                continue;

            caption.Text = Cells[i].Caption;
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
            Labels[i].Value.Text = Cells[i].Value(Shown);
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

    private static string Text(long value) => value.ToString(CultureInfo.InvariantCulture);
}
