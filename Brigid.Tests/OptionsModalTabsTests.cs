#region
using Brigid.Controls.Generic;
using Brigid.Controls.World.Popups.Options;
using Brigid.Rendering;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-156 D-E4: the legacy macros and friend list are the retail client's, so the Options modal shows the Macros and
///     Friends tabs only on a retail server. On another server it shows Settings and Keybinds, and a request for a tab that
///     it does not show does nothing.
/// </summary>
[Collection("FontEngine")]
public class OptionsModalTabsTests
{
    public OptionsModalTabsTests() => FontEngine.Initialize(0);

    private static TabStrip TabsOf(OptionsModalControl modal) => modal.Children.OfType<TabStrip>().Single();

    [Fact]
    public void RetailShowsTheFourTabs()
    {
        var modal = new OptionsModalControl(retailTabs: true);

        Assert.Equal(4, TabsOf(modal).Children.Count);
        Assert.All(Enum.GetValues<OptionsModalControl.OptionsTab>(), tab => Assert.True(modal.HasTab(tab)));

        modal.Show(OptionsModalControl.OptionsTab.Keybinds);
        Assert.Equal(3, TabsOf(modal).SelectedIndex);
        modal.Hide();
    }

    [Fact]
    public void AnotherServerShowsSettingsAndKeybindsOnly()
    {
        var modal = new OptionsModalControl(retailTabs: false);

        Assert.Equal(2, TabsOf(modal).Children.Count);
        Assert.True(modal.HasTab(OptionsModalControl.OptionsTab.Settings));
        Assert.True(modal.HasTab(OptionsModalControl.OptionsTab.Keybinds));
        Assert.False(modal.HasTab(OptionsModalControl.OptionsTab.Macros));
        Assert.False(modal.HasTab(OptionsModalControl.OptionsTab.Friends));

        modal.Show(OptionsModalControl.OptionsTab.Macros);
        Assert.False(modal.Visible);

        modal.Show(OptionsModalControl.OptionsTab.Keybinds);
        Assert.True(modal.Visible);
        Assert.Equal(1, TabsOf(modal).SelectedIndex);

        modal.SelectTab(OptionsModalControl.OptionsTab.Friends);
        Assert.Equal(1, TabsOf(modal).SelectedIndex);

        modal.Hide();
    }

    //the second tab off retail is Keybinds, so a click on it selects Keybinds, not Macros
    [Fact]
    public void AClickOnATabSelectsTheTabThatItShows()
    {
        var modal = new OptionsModalControl(retailTabs: false);
        var committed = 0;
        modal.MacrosCommitted += () => committed++;

        modal.Show(OptionsModalControl.OptionsTab.Settings);
        ((SelectableTab)TabsOf(modal).Children[1]).OnClick(new Definitions.ClickEvent { Button = Definitions.MouseButton.Left });

        Assert.Equal(1, TabsOf(modal).SelectedIndex);
        Assert.True(modal.Children.OfType<KeybindsTabControl>().Single().Visible);

        modal.Show(OptionsModalControl.OptionsTab.Settings);
        Assert.Equal(0, committed);
        modal.Hide();
    }
}
