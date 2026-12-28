#region
using Brigid.Controls.Components;
using Brigid.Definitions;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.ViewPort;
using Brigid.Rendering;
using Brigid.ViewModel;
using Microsoft.Xna.Framework;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-145: the chat box of the new HUD. Its tabs are views of the one chat log; a tab that is not selected shows a
///     mark for news; the hide button puts a bar in its place; the input draws its text as the lines do.
/// </summary>
[Collection("FontEngine")]
public sealed class ChatBoxControlTests : IDisposable
{
    private readonly ChatBoxControl Box;
    private readonly Chat Log = new();

    public ChatBoxControlTests()
    {
        FontEngine.Initialize(0);
        Box = new ChatBoxControl(Log);
    }

    public void Dispose() => Box.Dispose();

    [Fact]
    public void TheBoxIsInItsPlaceWithTheThreeTabsAndTheChatTabSelected()
    {
        Assert.Equal(MainHudLayout.ChatBox, new Rectangle(Box.X, Box.Y, Box.Width, Box.Height));
        Assert.Equal(["System", "Combat", "Chat"], Box.TabList.Select(tab => tab.Name));
        Assert.Equal("Chat", Box.SelectedTabName);
        Assert.Same(ChatTab.Chat, Box.View.Window.Tab);
        UiAssert.NamedTree(Box);
    }

    //each face measures the names in its own width
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void TheTabsFitTheRowInOrderAndClearTheHideButton(int face)
    {
        Assert.InRange(face, 0, FontEngine.Instance.FontCount - 1);
        FontEngine.Instance.SetActiveFont(face);
        Box.Update(new GameTime());

        var tabs = Box.TabControls.ToList();

        Assert.Equal(3, tabs.Count);
        Assert.All(tabs, tab => Assert.True(tab.Width >= MainHudLayout.CHAT_TAB_MIN, tab.Name));

        for (var i = 1; i < tabs.Count; i++)
            Assert.Equal(tabs[i - 1].X + tabs[i - 1].Width + MainHudLayout.CHAT_TAB_GAP, tabs[i].X);

        Assert.True(tabs[^1].X + tabs[^1].Width <= MainHudLayout.ChatMaxButton.Left);
    }

    [Fact]
    public void FitTabsShrinksTheWidestTabsToTheMinimum()
    {
        Assert.Equal([40, 30], MainHudLayout.FitTabs([40, 30], 100, 2));
        Assert.Equal([30, 30, 20], MainHudLayout.FitTabs([50, 30, 20], 84, 2));
        Assert.Equal([MainHudLayout.CHAT_TAB_MIN, MainHudLayout.CHAT_TAB_MIN], MainHudLayout.FitTabs([60, 60], 10, 2));
        Assert.Equal([MainHudLayout.CHAT_TAB_MIN], MainHudLayout.FitTabs([5], 100, 2));
    }

    [Fact]
    public void EveryChatIconHasBuiltInArt() => Assert.All(ThemeRoles.ChatIcons, role => Assert.True(BuiltInArt.Has(role), role));

    [Fact]
    public void AnUnknownTabNameSelectsTheChatTab()
    {
        Box.Select("System");
        Box.Select("Nothing");

        Assert.Equal("Chat", Box.SelectedTabName);
    }

    [Fact]
    public void EachTabShowsItsChannels()
    {
        Log.Add(ChatChannel.Say, "hello", Color.White);
        Log.Add(ChatChannel.System, "notice", Color.Orange);
        Log.Add(ChatChannel.Combat, "[combat] Damage: x", Color.Olive);

        Assert.Equal("hello", Shown());

        Box.Select("System");
        Assert.Equal("notice", Shown());

        Box.Select("Combat");
        Assert.Equal("[combat] Damage: x", Shown());
    }

    [Fact]
    public void ATabThatIsNotSelectedShowsAMarkUntilItIsSelected()
    {
        Log.Add(ChatChannel.System, "notice", Color.Orange);
        Log.Add(ChatChannel.Say, "hello", Color.White);
        Log.Add(ChatChannel.Group, "", Color.Olive);

        Assert.True(Box.IsMarked("System"));
        Assert.False(Box.IsMarked("Chat"));
        Assert.False(Box.IsMarked("Combat"));

        Box.Select("System");
        Assert.False(Box.IsMarked("System"));
    }

    //the player's changes are saved; a select from the code, as at the restore, is not a change
    [Fact]
    public void ATabClickRaisesStateChangedAndASelectFromTheCodeDoesNot()
    {
        var changes = 0;
        Box.StateChanged += () => changes++;

        Box.Select("System");
        Assert.Equal(0, changes);

        Box.TabControls.First(tab => tab.Name == "tab_combat").OnClick(new ClickEvent { Button = MouseButton.Left });
        Assert.Equal(1, changes);
        Assert.Equal("Combat", Box.SelectedTabName);
    }

    [Fact]
    public void WhileHiddenTheSelectedTabShowsAMarkToo()
    {
        var chat = Box.TabControls.Single(tab => tab.Name == "tab_chat");
        Box.SetCollapsed(true);

        Assert.False(HideButton().IsMarked);

        Log.Add(ChatChannel.Say, "hello", Color.White);

        Assert.True(Box.IsMarked("Chat"));
        Assert.True(HideButton().IsMarked);

        Box.SetCollapsed(false);
        Assert.False(HideButton().IsMarked);
        Assert.False(Box.IsMarked("Chat"));
        Assert.Equal(DialogPalette.SelectedText, chat.LabelColorForTests);
    }

    //a click on the tab that is selected changed nothing the player could see, but went back to the newest line
    [Fact]
    public void SelectingTheSelectedTabKeepsTheScrollPosition()
    {
        for (var i = 0; i < 40; i++)
            Log.Add(ChatChannel.Say, $"line {i}", Color.White);

        Assert.True(Box.Scroll(10));
        Assert.False(Box.View.Window.IsAtNewest);

        Box.Select("Chat");

        Assert.False(Box.View.Window.IsAtNewest);

        Box.Select("System");

        Assert.True(Box.View.Window.IsAtNewest);
    }

    //the toast of a save notice shows its line in the System tab, also when the player scrolled back in that tab and other
    //lines came after it; the System key keeps the scroll position
    [Fact]
    public void TheToastOfANoticeShowsItsLine()
    {
        for (var i = 0; i < 40; i++)
            Log.Add(ChatChannel.System, $"line {i}", Color.White);

        var notice = Log.NextSequence;
        Log.Add(ChatChannel.System, "the notice", Color.White);
        Log.Add(ChatChannel.Say, "a say", Color.White);

        for (var i = 0; i < 20; i++)
            Log.Add(ChatChannel.System, $"after {i}", Color.White);

        Box.ShowSystem();
        Assert.True(Box.Scroll(10));
        Box.ShowSystem();
        Assert.False(Box.View.Window.IsAtNewest);

        Box.ShowSystemAt(notice);

        Assert.Equal("the notice", Shown());
        Assert.Equal("System", Box.SelectedTabName);
    }

    //the newest entry of the tab, and an entry that the log no longer holds, follow the newest entry
    [Fact]
    public void AScrollToTheNewestOrALostEntryFollowsTheNewest()
    {
        Log.Add(ChatChannel.System, "one", Color.White);
        var last = Log.NextSequence;
        Log.Add(ChatChannel.System, "two", Color.White);
        Box.Select("System");

        Box.View.ScrollToSequence(last);
        Assert.True(Box.View.Window.IsAtNewest);

        Box.View.ScrollToSequence(Log.FirstSequence - 1);
        Assert.True(Box.View.Window.IsAtNewest);
    }

    [Fact]
    public void DisposeLeavesNoListenerOnTheChatLog()
    {
        var log = new Chat();
        var box = new ChatBoxControl(log);

        Assert.True(log.ListenerCountForTests > 0);

        box.Dispose();

        Assert.Equal(0, log.ListenerCountForTests);
    }

    //BRIG-230: the hidden box is a bar over the bottom of the world, with no tab and no max button, and it takes the mouse
    [Fact]
    public void HiddenTheBoxIsABarThatTakesTheMouse()
    {
        Box.AddCustomTab(new ChatTab("Party", new HashSet<ChatChannel> { ChatChannel.Group }));
        Box.SetCollapsed(true);

        Assert.Equal(MainHudLayout.ChatBar, new Rectangle(Box.X, Box.Y, Box.Width, Box.Height));
        Assert.All(Box.TabControls, tab => Assert.False(tab.Visible, tab.Name));
        Assert.False(Box.AddTabButton.Visible);
        Assert.False(Box.MaximizeButton.Visible);
        Assert.False(Box.TabRow.Visible);
        Assert.True(HideButton().Visible);
        Assert.True(Box.NewestLine.Visible);

        UiClips.Lay(Box);
        Assert.NotNull(InputDispatcher.HitTest(Box, Box.ScreenX + 300, Box.ScreenY + 5));

        Box.SetCollapsed(false);

        Assert.Equal(MainHudLayout.ChatBox, new Rectangle(Box.X, Box.Y, Box.Width, Box.Height));
        Assert.All(Box.TabControls, tab => Assert.True(tab.Visible, tab.Name));
        Assert.True(Box.AddTabButton.Visible);
        Assert.True(Box.MaximizeButton.Visible);
        Assert.False(Box.NewestLine.Visible);
    }

    [Fact]
    public void TheBarShowsTheNewestMessageOfTheSelectedTabInItsColour()
    {
        Log.Add(ChatChannel.Say, "first", Color.White);
        Log.Add(ChatChannel.Whisper, "second", Color.Cyan);
        Log.Add(ChatChannel.System, "notice", Color.Orange);
        Box.SetCollapsed(true);
        Assert.Equal(("second", Color.Cyan), Newest());

        Log.Add(ChatChannel.Say, "two\nlines", Color.White);
        Assert.Equal(("two lines", Color.White), Newest());

        Box.Select("System");
        Assert.Equal(("notice", Color.Orange), Newest());

        Log.Clear();
        Assert.Equal(string.Empty, Newest().Text);
    }

    //the log keeps 1000 messages, so a tab with few messages can lose the one that the bar shows
    [Fact]
    public void AMessageThatTheLogDropped_LeavesTheBar()
    {
        Log.Add(ChatChannel.System, "notice", Color.Orange);
        Box.Select("System");
        Box.SetCollapsed(true);
        Assert.Equal("notice", Newest().Text);

        while (Log.FirstSequence == 0)
            Log.Add(ChatChannel.Say, "words", Color.White);

        Assert.Equal(string.Empty, Newest().Text);
    }

    //each face measures the message in its own width
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void AMessageWiderThanTheBarEndsInAnEllipsisBeforeTheButton(int face)
    {
        var text = string.Join(" ", Enumerable.Repeat("wide", 60));
        Log.Add(ChatChannel.Say, text, Color.White);
        Box.SetCollapsed(true);
        Newest();

        FontEngine.Instance.SetActiveFont(face);
        var shown = Newest().Text;

        Assert.EndsWith("…", shown);
        Assert.StartsWith(shown[..^1], text);
        Assert.True(Box.NewestLine.MeasureText(shown) <= Box.NewestLine.Width);
        Assert.True(Box.NewestLine.X + Box.NewestLine.Width < HideButton().X);
    }

    [Fact]
    public void InTheBarTheInputTakesThePlaceOfTheMessage()
    {
        Box.SetCollapsed(true);
        Box.Input.Focus("Sabrael: ", Color.White);

        Assert.False(Box.NewestLine.Visible);
        Assert.True(Box.Input.X + Box.Input.Width < HideButton().X);
        Assert.InRange(Box.Input.Y, 0, Box.Height - Box.Input.Height);

        Box.Input.Unfocus();

        Assert.True(Box.NewestLine.Visible);
    }

    //a tab counts what the player did not see: another tab was selected, or the box was hidden. A select or a show of the
    //tab ends its count, and leaves the others
    [Fact]
    public void ATabCountsTheEntriesThatThePlayerDidNotSee()
    {
        Log.Add(ChatChannel.Say, "seen", Color.White);
        Log.Add(ChatChannel.System, "one", Color.White);
        Assert.Equal((0, 1), (Box.UnseenOf("Chat"), Box.UnseenOf("System")));

        Box.SetCollapsed(true);
        Log.Add(ChatChannel.System, "two", Color.White);
        Log.Add(ChatChannel.Say, "a", Color.White);
        Log.Add(ChatChannel.Say, "b", Color.White);
        Assert.Equal((2, 2), (Box.UnseenOf("Chat"), Box.UnseenOf("System")));
        Assert.Equal(["System: 2 new", "Chat: 2 new"], HideButton().TooltipLines!().Select(line => line.Text).Where(text => text.EndsWith("new")));

        Box.SetCollapsed(false);
        Assert.Equal((0, 2), (Box.UnseenOf("Chat"), Box.UnseenOf("System")));
        Assert.DoesNotContain(HideButton().TooltipLines!(), line => line.Text.EndsWith("new"));

        Box.Select("System");
        Assert.Equal(0, Box.UnseenOf("System"));
    }

    //focused chat shows the lines also when the windowed box is hidden, so the selected tab is seen there
    [Fact]
    public void FocusedChatSeesTheSelectedTabOfAHiddenBox()
    {
        Box.SetCollapsed(true);
        Log.Add(ChatChannel.Say, "a", Color.White);

        Box.SetFocused(true);
        Assert.Equal(0, Box.UnseenOf("Chat"));
        Assert.False(Box.NewestLine.Visible);

        Log.Add(ChatChannel.Say, "b", Color.White);
        Box.SetFocused(false);
        Assert.Equal(0, Box.UnseenOf("Chat"));
        Assert.False(HideButton().IsMarked);
    }

    //the show button's mark goes with the last tab that has news: a removed tab, or a cleared log
    [Fact]
    public void ARemovedTabAndAClearedLogTakeTheirCounts()
    {
        var party = new ChatTab("Party", new HashSet<ChatChannel> { ChatChannel.Combat });
        Box.AddCustomTab(party);
        Box.Select("Combat");
        Box.SetCollapsed(false);
        Log.Add(ChatChannel.Combat, "hit", Color.White);
        Assert.Equal((0, 1), (Box.UnseenOf("Combat"), Box.UnseenOf("Party")));

        Box.SetCollapsed(true);
        Assert.True(HideButton().IsMarked);
        Box.RemoveCustomTab(party);
        Assert.False(HideButton().IsMarked);

        Log.Add(ChatChannel.Combat, "hit", Color.White);
        Assert.True(HideButton().IsMarked);
        Log.Clear();
        Assert.False(HideButton().IsMarked);
        Assert.Equal(0, Box.UnseenOf("Combat"));
    }

    [Fact]
    public void AClickDoesNotFocusTheInputAndTheLinesMoveUpWhileItShows()
    {
        var lines = Box.View.ShownLines.Count();
        Assert.False(Box.Input.IsHitTestVisible);
        Assert.Equal(MainHudLayout.ChatLog.Height / TextRenderer.CHAR_HEIGHT, lines);

        Box.Input.Focus("Sabrael: ", Color.White);

        Assert.True(Box.Input.IsHitTestVisible);
        Assert.True(Box.View.ShownLines.Count() < lines);

        //the last line touches the bottom of the line area, just above the input
        var bottom = Box.View.ShownLines.Last();
        Assert.Equal(Box.Input.Y - 2, Box.View.Y + bottom.Y + bottom.Height);

        Box.Input.Unfocus();

        Assert.False(Box.Input.IsHitTestVisible);
        Assert.Equal(lines, Box.View.ShownLines.Count());
    }

    [Fact]
    public void TheScrollBarIsTheChatBoxsOwnAndItsThumbIsAtTheBottomAtTheNewestEntry()
    {
        for (var i = 0; i < 30; i++)
            Log.Add(ChatChannel.Say, $"m{i}", Color.White);

        Shown();

        var bar = Box.View.ScrollBar;
        var (top, height) = bar.ThumbPlace;
        Assert.Equal(bar.Height, top + height);

        Box.Scroll(100);
        Shown();
        Assert.Equal(0, bar.ThumbPlace.Top);
    }

    //the sync of the bar after a scroll moves its offset; that does not move the window back to the start of the entry
    [Fact]
    public void ALineScrollInsideAWrappedEntryStaysAfterARefresh()
    {
        var text = string.Join(" ", Enumerable.Repeat("word", 120));
        Log.Add(ChatChannel.Say, text, Color.White);
        Log.Add(ChatChannel.Say, "last", Color.White);
        Shown();

        //one line for "last", then one line into the wrapped entry
        Assert.True(Box.Scroll(2));

        var wrapped = TextRenderer.WrapLines(text, MainHudLayout.ChatLog.Width - MainHudLayout.CHAT_SCROLL_WIDTH - 2, FontEngine.Instance.UiSize);
        Assert.Equal(wrapped[^2], Shown());
        Assert.Equal(1, Box.View.ScrollModel.Offset);
        Assert.Equal(wrapped[^2], Shown());
    }

    //the page of the bar is the entries that the lines show, so a tab of a few long entries can scroll
    [Fact]
    public void TheBarScrollsATabOfFewWrappedEntries()
    {
        var text = string.Join(" ", Enumerable.Repeat("word", 60));

        for (var i = 0; i < 3; i++)
            Log.Add(ChatChannel.Say, text, Color.White);

        Shown();

        Assert.True(Box.View.ScrollModel.Extent <= 3);
        Assert.True(Box.View.ScrollModel.CanScroll);
    }

    [Fact]
    public void AFaceChangeWrapsTheLinesAgain()
    {
        var text = string.Join(" ", Enumerable.Repeat("wide", 60));
        Log.Add(ChatChannel.Say, text, Color.White);
        Shown();

        FontEngine.Instance.SetActiveFont(FontEngine.Instance.FontCount - 1);
        var expected = TextRenderer.WrapLines(text, MainHudLayout.ChatLog.Width - MainHudLayout.CHAT_SCROLL_WIDTH - 2, FontEngine.Instance.UiSize);

        Assert.Equal(expected[^1], Shown());
    }

    [Fact]
    public void HideCollapsesTheBox()
    {
        var changes = 0;
        Box.StateChanged += () => changes++;

        Box.SetCollapsed(true);

        Assert.True(Box.IsCollapsed);
        Assert.False(Box.View.Visible);
        Assert.False(Box.Children.Single(child => child.Name == "max_button").Visible);
        Assert.Equal(ThemeRoles.IconChatShow, HideButton().Role);
        Assert.False(Box.Scroll(1));
        Assert.Equal(1, changes);

        Box.ShowSystem();

        Assert.False(Box.IsCollapsed);
        Assert.True(Box.View.Visible);
        Assert.False(Box.IsPassThrough);
        Assert.Equal(ThemeRoles.IconChatHide, HideButton().Role);
        Assert.Equal("System", Box.SelectedTabName);
    }

    [Fact]
    public void TheInputDrawsItsTextAsTheLinesDo()
    {
        Log.Add(ChatChannel.Say, "hello", Color.White);
        Shown();
        Box.Input.Update(new GameTime());

        var text = Box.Input.FindChild<UITextBox>("chat_text_box")!;
        var line = Box.View.ShownLines.Last();

        Assert.Same(Box.View, Box.Input.TextStyle);
        Assert.Equal(line.FontSize, text.FontSize);
        Assert.Equal(line.CharacterSpacing, text.CharacterSpacing);
        Assert.Equal(MainHudLayout.ChatInput, new Rectangle(Box.Input.X, Box.Input.Y, Box.Input.Width, Box.Input.Height));
    }

    [Fact]
    public void TheViewScrollsBackAndShowsTheBottomLineAgainWhenTheLogIsCleared()
    {
        for (var i = 0; i < 20; i++)
            Log.Add(ChatChannel.Say, $"m{i}", Color.White);

        Assert.Equal("m19", Shown());
        Assert.True(Box.Scroll(2));
        Assert.Equal("m17", Shown());

        Log.Clear();
        Log.Add(ChatChannel.Say, "after", Color.White);

        Assert.Equal("after", Shown());
    }

    //a clear while the player reads back: the view follows the new entries again, not only the first of them
    [Fact]
    public void AfterAClearTheViewFollowsTheNewestEntry()
    {
        for (var i = 0; i < 20; i++)
            Log.Add(ChatChannel.Say, $"m{i}", Color.White);

        Box.Scroll(5);
        Shown();
        Log.Clear();
        Log.Add(ChatChannel.Say, "x", Color.White);
        Shown();
        Log.Add(ChatChannel.Say, "y", Color.White);

        Assert.Equal("y", Shown());
    }

    //the mark is the title colour; a selected tab shows its selected colour, marked or not
    [Fact]
    public void AMarkedTabShowsItsLabelInTheTitleColour()
    {
        var tab = new SelectableTab("System", 40, ButtonTier.Small);
        var label = tab.Children.OfType<UILabel>().Single();

        Assert.Equal(DialogPalette.ForRole(ThemeRoles.Text), label.ForegroundColor);

        tab.IsMarked = true;
        Assert.Equal(DialogPalette.ForRole(ThemeRoles.TextTitle), label.ForegroundColor);

        tab.IsSelected = true;
        Assert.Equal(DialogPalette.ForRole(ThemeRoles.TextSelected), label.ForegroundColor);

        tab.IsMarked = false;
        Assert.Equal(DialogPalette.ForRole(ThemeRoles.TextSelected), label.ForegroundColor);
    }

    //the ignore and drop prompts are wider than the new input; the text box keeps room to type
    [Theory]
    [InlineData('a')]
    [InlineData('d')]
    public void ALongPromptLeavesTheTextBoxRoomToType(char mode)
    {
        Box.Input.FocusIgnore();
        Box.Input.OnTextInput(new TextInputEvent { Character = mode });
        AssertRoomToType();

        Box.Input.Unfocus();
        Box.Input.ShowPrompt("Number of items to drop [ 0 - 100 ]: ", 3, _ => { });
        AssertRoomToType();
        Box.Input.Unfocus();
    }

    private (string Text, Color Color) Newest()
    {
        Box.NewestLine.Refresh();

        return (Box.NewestLine.Text, Box.NewestLine.ForegroundColor);
    }

    private void AssertRoomToType()
    {
        var prefix = Box.Input.FindChild<UILabel>("chat_prefix")!;
        var text = Box.Input.FindChild<UITextBox>("chat_text_box")!;

        Assert.True(text.Width >= ChatInputControl.MIN_TEXT_WIDTH, $"{text.Width}");
        Assert.Equal(prefix.X + prefix.Width, text.X);
        Assert.Equal(Box.Input.Width, text.X + text.Width);
    }

    //the new hud hides the pane; a pane that shows again starts empty
    [Fact]
    public void AClearedPaneShowsNoOldMessage()
    {
        var pane = new SystemMessagePaneControl(MainHudLayout.World);
        pane.AddMessage("old whisper");

        pane.Clear();
        pane.Update(new GameTime(TimeSpan.Zero, TimeSpan.FromMilliseconds(10)));

        Assert.All(pane.Children, line => Assert.False(line.Visible));
        pane.Dispose();
    }

    //a clear kept the count of the old messages, so the next message showed under their lines
    [Fact]
    public void AMessageAfterAClearShowsAlone()
    {
        var pane = new SystemMessagePaneControl(MainHudLayout.World);
        pane.AddMessage("old whisper");
        pane.AddMessage("old shout");

        pane.Clear();
        pane.AddMessage("new whisper");

        Assert.Equal(["new whisper"], pane.Children.OfType<UILabel>().Where(line => line.Visible).Select(line => line.Text));
        pane.Dispose();
    }

    //the bottom line of the scrollback
    private string Shown()
    {
        Box.View.Refresh();

        return Box.View.ShownText.Last();
    }

    private IconButton HideButton() => Box.Children.OfType<IconButton>().Single(button => button.Name == "hide_button");
}
