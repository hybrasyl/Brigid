#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.LobbyLogin;
using Brigid.Controls.World.Popups.Options;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Systems.Keybinds;
using Brigid.ViewModel;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-156 D-E4: the legacy macros and friend list are the retail client's, so the Options modal shows the Macros and
///     Friends tabs only on a retail server. On another server it shows Gameplay, Display and Keybinds, and a request for a tab that
///     it does not show does nothing. BRIG-231: the categories, what each one holds, and the font preview.
/// </summary>
[Collection("FontEngine")]
public class OptionsModalTabsTests
{
    public OptionsModalTabsTests() => FontEngine.Initialize(0);

    private static TabStrip TabsOf(OptionsModalControl modal) => modal.Children.OfType<TabStrip>().Single();

    [Fact]
    public void RetailShowsTheFiveCategories()
    {
        var modal = new OptionsModalControl(retailTabs: true);

        Assert.Equal(5, TabsOf(modal).Children.Count);
        Assert.All(Enum.GetValues<OptionsModalControl.OptionsTab>(), tab => Assert.True(modal.HasTab(tab)));

        modal.Show(OptionsModalControl.OptionsTab.Keybinds);
        Assert.Equal(4, TabsOf(modal).SelectedIndex);
        modal.Hide();
    }

    [Fact]
    public void AnotherServerShowsNoMacrosAndNoFriends()
    {
        var modal = new OptionsModalControl(retailTabs: false);

        Assert.Equal(3, TabsOf(modal).Children.Count);
        Assert.True(modal.HasTab(OptionsModalControl.OptionsTab.Gameplay));
        Assert.True(modal.HasTab(OptionsModalControl.OptionsTab.Display));
        Assert.True(modal.HasTab(OptionsModalControl.OptionsTab.Keybinds));
        Assert.False(modal.HasTab(OptionsModalControl.OptionsTab.Macros));
        Assert.False(modal.HasTab(OptionsModalControl.OptionsTab.Friends));

        modal.Show(OptionsModalControl.OptionsTab.Macros);
        Assert.False(modal.Visible);

        modal.Show(OptionsModalControl.OptionsTab.Keybinds);
        Assert.True(modal.Visible);
        Assert.Equal(2, TabsOf(modal).SelectedIndex);

        modal.SelectTab(OptionsModalControl.OptionsTab.Friends);
        Assert.Equal(2, TabsOf(modal).SelectedIndex);

        modal.Hide();
    }

    //the third tab off retail is Keybinds, so a click on it selects Keybinds, not Macros
    [Fact]
    public void AClickOnATabSelectsTheTabThatItShows()
    {
        var modal = new OptionsModalControl(retailTabs: false);
        var committed = 0;
        modal.MacrosCommitted += () => committed++;

        modal.Show(OptionsModalControl.OptionsTab.Gameplay);
        ((SelectableTab)TabsOf(modal).Children[2]).OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.Equal(2, TabsOf(modal).SelectedIndex);
        Assert.True(modal.Children.OfType<KeybindsTabControl>().Single().Visible);

        modal.Show(OptionsModalControl.OptionsTab.Gameplay);
        Assert.Equal(0, committed);
        modal.Hide();
    }

    //BRIG-231: each setting is in one category, and the category that shows is the only one that shows
    [Fact]
    public void EachCategoryHoldsItsOwnSettings()
    {
        using var modal = new OptionsModalControl(retailTabs: true);
        var gameplay = modal.FindChild<UIPanel>("gameplay")!;
        var display = modal.FindChild<UIPanel>("display")!;

        Assert.Equal(UserOptions.SETTING_COUNT, gameplay.Children.Count);
        Assert.All(gameplay.Children, child => Assert.StartsWith("setting_", child.Name));
        Assert.Equal(["show_toasts", "theme", "button_font", "font_label", "font", "font_preview"], display.Children.Select(child => child.Name));

        foreach (var tab in Enum.GetValues<OptionsModalControl.OptionsTab>())
        {
            modal.Show(tab);

            Assert.Equal([tab.ToString().ToLowerInvariant()], Panes(modal).Where(pane => pane.Visible).Select(pane => pane.Name));
        }

        modal.Hide();
    }

    [Fact]
    public void TheRowsOfEachCategoryStayInItsPane()
    {
        using var modal = new OptionsModalControl(retailTabs: true);

        foreach (var pane in Panes(modal))
        {
            Assert.True(pane.Y + pane.Height <= modal.Height, pane.Name);
            Assert.All(pane.Children, row => Assert.True((row.Y + row.Height <= pane.Height) && (row.X + row.Width <= pane.Width), $"{pane.Name}/{row.Name}"));
        }
    }

    //the font button shows the next face, and the preview wraps again in it, inside its lines, in Options and in the lobby
    [Fact]
    public void ThePreviewShowsTheWholeSentenceInEachFace()
    {
        using var modal = new OptionsModalControl(retailTabs: false);
        var previews = new[]
        {
            modal.FindChild<UIPanel>("display")!.FindChild<UILabel>("font_preview")!,
            new MainMenuControl().Config.FindChild<UILabel>("font_preview")!
        };

        var wrapped = 0;

        for (var face = 0; face < FontEngine.Instance.FontCount; face++)
        {
            FontEngine.Instance.SetActiveFont(face);
            wrapped += previews.Count(preview => preview.ContentHeight > TextRenderer.CHAR_HEIGHT);

            foreach (var preview in previews)
            {
                Assert.Equal(FontPreview.TEXT, preview.Text);
                Assert.True(preview.ContentHeight <= preview.Height, $"{FontEngine.Instance.ActiveFontName}: {preview.ContentHeight} in {preview.Height}, {preview.Width} wide");
            }
        }

        FontEngine.Instance.SetActiveFont(0);
        Assert.True(wrapped > 0, "no preview wrapped, so the height was not tested");
    }

    //a German keyboard has ß at the place of -
    [Fact]
    public void AMacroIsNamedByItsKeyOnTheLayoutThatIsActive()
    {
        using var modal = new OptionsModalControl(retailTabs: true);
        var key = modal.FindChild<UIPanel>("macros")!.FindChild<UILabel>("key_10")!;
        modal.Show(OptionsModalControl.OptionsTab.Macros);
        Assert.Equal("-", key.Text);

        try
        {
            KeyLabels.SetLayoutForTests(place => place == Keys.OemMinus ? 0xDF : KeyLabels.UsKeycode(place));
            modal.Update(new GameTime());

            Assert.Equal("ß", key.Text);
        } finally
        {
            KeyLabels.SetLayoutForTests(null);
            modal.Hide();
        }
    }

    [Fact]
    public void TheModalIsCentredInTheWorld()
    {
        using var modal = new OptionsModalControl(retailTabs: false);
        modal.SetViewportBounds(new Rectangle(4, 26, 632, 347));

        Assert.Equal(new Point(4 + (632 - 500) / 2, 26 + (347 - 320) / 2), new Point(modal.X, modal.Y));
    }

    [Fact]
    public void AClickOnAKeySectionFoldsItAndShowsItAgain()
    {
        var keys = new KeybindsTabControl(new Rectangle(0, 0, 394, 292));
        UiClips.Lay(keys);
        keys.BindRowsNow();
        var all = keys.RowCount;
        var movement = KeybindCatalog.Entries.Count(entry => entry.Section == KeybindCatalog.KeybindSection.Movement);
        var header = keys.FindChild<UIPanel>("KeybindRow0")!;

        Press(header);
        Release(header);
        Assert.Equal(all - movement, keys.RowCount);

        keys.BindRowsNow();
        Press(header);
        Release(header);
        Assert.Equal(all, keys.RowCount);
    }

    private static void Press(UIElement element) => element.OnMouseDown(new MouseDownEvent { Button = MouseButton.Left });

    private static void Release(UIElement element)
    {
        element.OnMouseUp(new MouseUpEvent { Button = MouseButton.Left });
        element.OnClick(new ClickEvent { Button = MouseButton.Left });
    }

    private static void Mouse(InputDispatcher dispatcher, UIPanel root, UIElement target, bool isPress)
        => dispatcher.DispatchMouseButton(root, target.ScreenX + 2, target.ScreenY + 2, 0, KeyModifiers.None, MouseButton.Left, isPress);

    //a scroll puts another command in the row during a press: the release clicked the button of that command, and a reset
    //has no undo
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void AClickOnARowThatShowsAnotherCommandAtTheRelease_DoesNothing(int index)
    {
        using var dispatcher = new InputDispatcher();
        var keys = new KeybindsTabControl(new Rectangle(0, 0, 394, 292));
        keys.BindRowsNow();
        UiClips.Lay(keys);
        var acted = 0;
        keys.ResetActivated += _ => acted++;
        keys.ChordActivated += (_, _) => acted++;
        var list = keys.Children.Single(child => child.Name == "list");
        var button = keys.FindChild<UIPanel>("KeybindRow1")!.Children.OfType<TextButton>().ElementAt(index);

        Mouse(dispatcher, keys, button, true);
        list.OnMouseScroll(new MouseScrollEvent { Delta = -1 });
        keys.BindRowsNow();
        Mouse(dispatcher, keys, button, false);
        Assert.Equal(0, acted);

        //the next click is whole again
        Mouse(dispatcher, keys, button, true);
        Mouse(dispatcher, keys, button, false);
        Assert.Equal(1, acted);
    }

    //the row took its section at the release, so a scroll during the press folded another one
    [Fact]
    public void AScrollDuringAPressFoldsNoSection()
    {
        using var dispatcher = new InputDispatcher();
        var keys = new KeybindsTabControl(new Rectangle(0, 0, 394, 292));
        keys.BindRowsNow();
        UiClips.Lay(keys);
        var all = keys.RowCount;
        var row = keys.FindChild<UIPanel>("KeybindRow0")!;
        var list = keys.Children.Single(child => child.Name == "list");
        var next = KeybindCatalog.Entries.Count(entry => entry.Section == KeybindCatalog.SectionOrder[0]) + 1;

        Mouse(dispatcher, keys, row, true);

        //until the header of the second section is in the first row
        for (var i = 0; i < next; i++)
            list.OnMouseScroll(new MouseScrollEvent { Delta = -1 });

        keys.BindRowsNow();
        Mouse(dispatcher, keys, row, false);
        Assert.Equal(all, keys.RowCount);

        //the header that shows now takes the next click
        Mouse(dispatcher, keys, row, true);
        Mouse(dispatcher, keys, row, false);
        Assert.NotEqual(all, keys.RowCount);
    }

    private static IEnumerable<UIPanel> Panes(OptionsModalControl modal)
        => Enum.GetValues<OptionsModalControl.OptionsTab>().Select(tab => modal.FindChild<UIPanel>(tab.ToString().ToLowerInvariant())!);
}
