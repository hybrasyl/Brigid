#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main;
using Brigid.Rendering;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-186: a window can add buttons to the title row of its panel. A button goes at the left of the buttons already
///     at the right end (X, the swap button of a compact panel, then the buttons added before it), or at the right of the
///     buttons at the left end, and the title stays centred on the panel and clear of every button.
/// </summary>
[Collection("FontEngine")]
public class HudPanelTests : IDisposable
{
    private readonly List<IDisposable> Owned = [];

    public HudPanelTests() => FontEngine.Initialize(0);

    public void Dispose()
    {
        foreach (var owned in Owned)
            owned.Dispose();
    }

    private HudPanel NewPanel(HudWindow window)
    {
        var panel = new HudPanel(window);
        Owned.Add(panel);

        return panel;
    }

    private static UIElement Child(HudPanel panel, string name) => panel.Children.Single(child => child.Name == name);

    private static void AssertTitleCentredAndClear(HudPanel panel)
    {
        var title = Child(panel, "title");
        var rightButtons = panel.Children.Where(child => child is IconButton or TextButton && child.X > panel.Width / 2).ToList();

        Assert.Equal(panel.Width - title.X - title.Width, title.X);
        Assert.All(rightButtons, button => Assert.True(title.X + title.Width <= button.X, $"the title reaches {button.Name}"));
    }

    [Fact]
    public void AButtonGoesAtTheLeftOfTheSwapButtonOfACompactPanel()
    {
        var panel = NewPanel(HudWindows.Inventory);

        var added = panel.AddTitleButton("float", ThemeRoles.IconPanelFloat, ButtonTooltip.Text("float"));
        var swap = Child(panel, "swap_sides");
        var close = Child(panel, "close");

        Assert.Equal("float", added.Name);
        Assert.Equal(ThemeRoles.IconPanelFloat, added.Role);
        Assert.True(added.X + added.Width < swap.X);
        Assert.True(swap.X + swap.Width < close.X);
        Assert.Equal(swap.X - added.X, close.X - swap.X);
        Assert.Equal(swap.Y, added.Y);
    }

    //a disabled title button (the float button until its window exists) must not look like the enabled swap button
    [Fact]
    public void ADisabledTitleButtonDimsItsIcon()
    {
        var panel = NewPanel(HudWindows.Inventory);
        var added = panel.AddTitleButton("float", ThemeRoles.IconPanelFloat, ButtonTooltip.Text("float"));

        Assert.Null(added.IconTint);

        added.Enabled = false;

        Assert.Equal(DialogPalette.ForRole(ThemeRoles.TextDisabled), added.IconTint);
    }

    [Fact]
    public void EachNewButtonGoesAtTheLeftOfTheLastOne()
    {
        var panel = NewPanel(HudWindows.Inventory);

        var first = panel.AddTitleButton("first", ThemeRoles.IconPanelFloat, ButtonTooltip.Text("first"));
        var second = panel.AddTitleButton("second", ThemeRoles.IconPanelFloat, ButtonTooltip.Text("second"));

        Assert.True(second.X + second.Width < first.X);
        Assert.Equal(first.X - second.X, Child(panel, "swap_sides").X - first.X);
    }

    [Fact]
    public void ALargePanelPutsTheButtonAtTheLeftOfTheX()
    {
        var panel = NewPanel(HudWindows.Mastery);

        var added = panel.AddTitleButton("extra", ThemeRoles.IconPanelFloat, ButtonTooltip.Text("extra"));

        Assert.True(added.X + added.Width < Child(panel, "close").X);
        AssertTitleCentredAndClear(panel);
    }

    [Fact]
    public void TheTitleStaysCentredAndClearOfTheButtons()
    {
        var panel = NewPanel(HudWindows.Inventory);
        var before = Child(panel, "title");
        var widthBefore = before.Width;

        AssertTitleCentredAndClear(panel);

        panel.AddTitleButton("float", ThemeRoles.IconPanelFloat, ButtonTooltip.Text("float"));
        AssertTitleCentredAndClear(panel);
        Assert.True(Child(panel, "title").Width < widthBefore);

        panel.AddTitleButton("second", ThemeRoles.IconPanelFloat, ButtonTooltip.Text("second"));
        AssertTitleCentredAndClear(panel);
    }

    //the title of a panel with no added button keeps the place it had: two buttons clear at each end
    [Theory]
    [MemberData(nameof(PanelWindows))]
    public void APanelWithNoAddedButtonKeepsItsTitle(string id)
    {
        var panel = NewPanel(HudWindows.All.Single(window => window.Id == id));
        var title = Child(panel, "title");

        Assert.Equal(HudPanel.PADDING + 30, title.X);
        Assert.Equal(panel.Width - 2 * (HudPanel.PADDING + 30), title.Width);
    }

    public static TheoryData<string> PanelWindows()
    {
        var data = new TheoryData<string>();

        foreach (var window in HudWindows.All.Where(window => window.Panel is not null))
            data.Add(window.Id);

        return data;
    }

    //a button at the left end goes at the right of the buttons there: the first at the padding, a later one after a gap,
    //and after the title link of a panel that has one; the title stays centred and clear of the wider end
    [Fact]
    public void AButtonAtTheLeftGoesAtTheRightOfTheLeftButtons()
    {
        var panel = NewPanel(HudWindows.Mastery);
        var first = panel.AddTitleButton("first", ThemeRoles.IconPanelLegend, ButtonTooltip.Text("first"), atLeft: true);
        var second = panel.AddTitleTextButton("second", "G", ButtonTooltip.Text("second"), atLeft: true);
        var third = panel.AddTitleButton("third", ThemeRoles.IconPanelLegend, ButtonTooltip.Text("third"), atLeft: true);
        var title = Child(panel, "title");

        Assert.Equal(HudPanel.PADDING, first.X);
        Assert.Equal(first.X + first.Width + HudPanel.BUTTON_GAP, second.X);
        Assert.Equal(second.X + second.Width + HudPanel.BUTTON_GAP, third.X);
        Assert.Equal(first.Y, third.Y);
        Assert.True(title.X >= third.X + third.Width, "the title reaches the left buttons");
        Assert.Equal(panel.Width - title.X - title.Width, title.X);

        var linked = NewPanel(HudWindows.Details);
        var afterLink = linked.AddTitleButton("after", ThemeRoles.IconPanelLegend, ButtonTooltip.Text("after"), atLeft: true);
        Assert.Equal(linked.LinkButton!.X + linked.LinkButton.Width + HudPanel.BUTTON_GAP, afterLink.X);
    }

    //a dimmed button shows its text in the disabled colour and stays enabled, so it still takes the hover and its tooltip
    [Fact]
    public void ADimmedButtonShowsTheDisabledTextAndStaysEnabled()
    {
        var button = new TextButton("G", 14, ButtonTier.Small);
        Owned.Add(button);
        var label = button.Children.OfType<UILabel>().Single();

        button.SetDimmed(true);

        Assert.True(button.Enabled);
        Assert.Equal(DialogPalette.ForRole(ThemeRoles.TextDisabled), label.DrawnForegroundColor);

        button.SetDimmed(false);

        Assert.Equal(DialogPalette.ForRole(ThemeRoles.Text), label.DrawnForegroundColor);
    }
}
