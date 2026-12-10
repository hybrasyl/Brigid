#region
using Brigid.Controls.Components;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>A box of a placeholder window: its name, the header row text or null, and the line that says it is empty, or null.</summary>
internal sealed record PlaceholderBox(string Name, string? Header = null, string? EmptyText = null);

/// <summary>
///     A window of the new HUD that waits for its server data (BRIG-152): the boxes of its wireframe, each with an optional
///     header and an optional empty line, laid out by a <see cref="MainHudLayout" /> function. No server data reaches it.
///     Mastery (D60), Achievements (D58) and the Quest Log (D59) use it.
/// </summary>
internal sealed class PlaceholderWindowControl : HudWindowContent
{
    private readonly Func<int, int, IReadOnlyList<Rectangle>> Layout;
    private readonly HudBox[] Boxes;
    private readonly UILabel?[] Headers;
    private readonly UILabel?[] EmptyTexts;

    public PlaceholderWindowControl(string name, Func<int, int, IReadOnlyList<Rectangle>> layout, params PlaceholderBox[] boxes)
    {
        Name = name;
        Layout = layout;
        Boxes = new HudBox[boxes.Length];
        Headers = new UILabel?[boxes.Length];
        EmptyTexts = new UILabel?[boxes.Length];

        for (var i = 0; i < boxes.Length; i++)
        {
            var box = new HudBox(boxes[i].Name, Rectangle.Empty);
            Boxes[i] = box;
            AddChild(box);

            if (boxes[i].Header is { } header)
            {
                Headers[i] = HudText.Label("header", ThemeRoles.TextTitle, HorizontalAlignment.Center);
                Headers[i]!.Text = header;
                box.AddChild(Headers[i]!);
            }

            if (boxes[i].EmptyText is { } empty)
            {
                EmptyTexts[i] = HudText.Label("empty", ThemeRoles.TextDisabled, HorizontalAlignment.Center);
                EmptyTexts[i]!.Text = empty;
                box.AddChild(EmptyTexts[i]!);
            }
        }
    }

    /// <summary>The window of Mastery (D60): the Path, Subpath and Mastery columns.</summary>
    public static PlaceholderWindowControl Mastery()
        => new(
            "mastery_window",
            MainHudLayout.MasteryIn,
            new PlaceholderBox("path", "Path"),
            new PlaceholderBox("subpath", "Subpath"),
            new PlaceholderBox("tiers", "Mastery", "Mastery is not built yet."));

    /// <summary>The window of Achievements (D58): the categories and the achievements; HS-1519 sends them.</summary>
    public static PlaceholderWindowControl Achievements()
        => new(
            "achievements_window",
            MainHudLayout.AchievementsIn,
            new PlaceholderBox("categories"),
            new PlaceholderBox("achievements", EmptyText: "No achievements yet."));

    /// <summary>The Quest Log (D59): Tracked and the quests by category; HS-1590 sends them.</summary>
    public static PlaceholderWindowControl QuestLog()
        => new(
            "quest_log_window",
            MainHudLayout.QuestLogIn,
            new PlaceholderBox("tracked", "Tracked", "No tracked quests."),
            new PlaceholderBox("quests", EmptyText: "No quests yet."));

    protected override void LayOut(int width, int height)
    {
        var bounds = Layout(width, height);

        for (var i = 0; i < Boxes.Length; i++)
        {
            var box = bounds[i];
            Boxes[i].SetBounds(box);
            var top = Headers[i] is null ? 0 : MainHudLayout.PLACEHOLDER_HEADER;
            Headers[i]?.SetBounds(new Rectangle(0, 0, box.Width, MainHudLayout.PLACEHOLDER_HEADER));
            EmptyTexts[i]?.SetBounds(new Rectangle(0, top, box.Width, box.Height - top));
        }
    }
}
