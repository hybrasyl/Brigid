using Brigid.Controls.Components;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Xunit;

namespace Brigid.Tests;

// BRIG-152: the placeholder windows of the new HUD (Mastery, Achievements, the Quest Log): the boxes of each wireframe,
// with their headers and empty lines, and no server data.
[Collection("FontEngine")]
public sealed class PlaceholderWindowTests : IDisposable
{
    private readonly List<UIElement> Owned = [];

    public PlaceholderWindowTests() => FontEngine.Initialize(0);

    public void Dispose()
    {
        foreach (var owned in Owned)
            owned.Dispose();
    }

    private PlaceholderWindowControl Bound(PlaceholderWindowControl window, HudWindow host)
    {
        var panel = new HudPanel(host);
        Owned.Add(panel);
        panel.SetContent(window);

        return window;
    }

    private static string LabelText(UIPanel box, string name) => box.FindChild<UILabel>(name)!.Text;

    [Fact]
    public void MasteryHasThePathSubpathAndMasteryColumns()
    {
        var window = Bound(PlaceholderWindowControl.Mastery(), HudWindows.Mastery);
        var path = window.FindChild<HudBox>("path")!;
        var subpath = window.FindChild<HudBox>("subpath")!;
        var tiers = window.FindChild<HudBox>("tiers")!;

        Assert.Equal(("Path", "Subpath", "Mastery"), (LabelText(path, "header"), LabelText(subpath, "header"), LabelText(tiers, "header")));
        Assert.Equal("Mastery is not built yet.", LabelText(tiers, "empty"));
        Assert.Null(path.FindChild<UILabel>("empty"));
        Assert.Equal((120, 120), (path.Width, subpath.Width));
        Assert.Equal(window.Width, tiers.X + tiers.Width);
        Assert.True(path.X + path.Width < subpath.X && subpath.X + subpath.Width < tiers.X);
        UiAssert.NamedTree(window);
    }

    [Fact]
    public void AchievementsHasTheCategoriesAndAnEmptyList()
    {
        var window = Bound(PlaceholderWindowControl.Achievements(), HudWindows.Achievements);
        var categories = window.FindChild<HudBox>("categories")!;
        var list = window.FindChild<HudBox>("achievements")!;

        Assert.Equal(100, categories.Width);
        Assert.Null(categories.FindChild<UILabel>("header"));
        Assert.Equal("No achievements yet.", LabelText(list, "empty"));
        Assert.Equal(window.Width, list.X + list.Width);
        Assert.Equal(window.Height, list.Height);
    }

    [Fact]
    public void TheQuestLogHasTrackedOverTheQuests()
    {
        var window = Bound(PlaceholderWindowControl.QuestLog(), HudWindows.Quests);
        var tracked = window.FindChild<HudBox>("tracked")!;
        var quests = window.FindChild<HudBox>("quests")!;
        var empty = tracked.FindChild<UILabel>("empty")!;

        Assert.Equal(("Tracked", "No tracked quests."), (LabelText(tracked, "header"), empty.Text));
        Assert.Equal("No quests yet.", LabelText(quests, "empty"));
        Assert.Equal(60, tracked.Height);
        Assert.True(tracked.Y + tracked.Height < quests.Y);
        Assert.Equal(window.Height, quests.Y + quests.Height);

        //the empty line is under the header, not over it
        Assert.Equal(MainHudLayout.PLACEHOLDER_HEADER, empty.Y);
        Assert.Equal(tracked.Height - MainHudLayout.PLACEHOLDER_HEADER, empty.Height);
    }

    //the boxes stay in the content of their panel, so the window keeps one size under any theme
    [Fact]
    public void TheBoxesFitTheContentOfTheirPanels()
    {
        foreach (var (window, host) in new[]
                 {
                     (PlaceholderWindowControl.Mastery(), HudWindows.Mastery),
                     (PlaceholderWindowControl.Achievements(), HudWindows.Achievements),
                     (PlaceholderWindowControl.QuestLog(), HudWindows.Quests)
                 })
        {
            Bound(window, host);
            var content = new Rectangle(0, 0, window.Width, window.Height);

            Assert.All(window.Children.OfType<HudBox>(), box => Assert.True(content.Contains(box.Bounds), $"{window.Name}/{box.Name}"));
        }
    }
}
