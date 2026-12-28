using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.LobbyLogin;
using Brigid.Controls.Scrolling;
using Brigid.Controls.World.Popups.Dialog;
using Brigid.Definitions;
using Microsoft.Xna.Framework;
using Brigid.Rendering;
using Xunit;

namespace Brigid.Tests;

// The lobby repeats the last clicked menu button on Enter through PerformClick, which a disabled button ignores.
[Collection("FontEngine")]
public class TextButtonTests
{
    public TextButtonTests() => FontEngine.Initialize(0);

    [Fact]
    public void PerformClick_RaisesClicked_OnlyWhenEnabled()
    {
        var button = new TextButton("OK", 60, ButtonTier.Normal);
        var clicks = 0;
        button.Clicked += () => clicks++;

        button.PerformClick();
        button.SetEnabled(false);
        button.PerformClick();

        Assert.Equal(1, clicks);
    }

    //BRIG-155: a button that a host places wider than it was made shows its whole text ("Send" showed "Sen")
    [Fact]
    public void SetBounds_GivesTheTextTheWholeButton()
    {
        var button = new TextButton("Send", 18, ButtonTier.Normal);

        button.SetBounds(new Rectangle(10, 20, 40, 16));

        var label = button.Children.OfType<UILabel>().Single();
        Assert.Equal(40, label.Width);
        Assert.Equal(16, label.Height);
    }

    //the drop moves the text down and keeps its height, so the button's clip trims only the part under it
    [Fact]
    public void TextDrop_MovesTheTextDown()
    {
        var button = new TextButton("^", 14, ButtonTier.Small) { TextDrop = 1 };
        button.SetBounds(new Rectangle(0, 0, 14, 14));

        var label = button.Children.OfType<UILabel>().Single();
        Assert.Equal(1, label.Y);
        Assert.Equal(14, label.Height);
    }

    //BRIG-155: a scrolling text starts at the top of its view, also a text of one line
    [Fact]
    public void ASelectableTextViewStartsAtTheTop()
    {
        var view = new SelectableTextView(new Rectangle(0, 0, 200, 100));
        view.SetText("One line.");

        var label = view.Children.SelectMany(child => child is UIPanel panel ? panel.Children : [child]).OfType<UILabel>().Single();
        Assert.Equal(VerticalAlignment.Top, label.VerticalAlignment);
    }

    //a view that gets its text before its place (the Diary journal), and a view that changes its width, wraps the text
    //again at the new width
    [Fact]
    public void ASelectableTextViewWrapsAgainWhenItsWidthChanges()
    {
        var view = new SelectableTextView(Rectangle.Empty);
        view.SetText(string.Join(' ', Enumerable.Repeat("word", 40)));
        var label = LabelsIn(view).Single();

        view.SetBounds(new Rectangle(0, 0, 200, 100));
        var narrow = label.ContentHeight;
        Assert.True(narrow > TextRenderer.CHAR_HEIGHT);

        view.SetBounds(new Rectangle(0, 0, 400, 100));
        Assert.True(label.ContentHeight < narrow);
    }

    // A wrapped label that holds one line draws on the single-line path, which centres it in the box; text that
    // reads like a post (a paper, a scroll, a sign, an NPC's words, the server greeting) starts at the top.
    [Fact]
    public void ThePostTextsStartAtTheTop()
    {
        UIElement[] views =
        [
            new TextView().Scroll,
            new DialogueTextView().Scroll,
            new ServerGreetingControl()
        ];

        foreach (var view in views)
        {
            var wrapped = LabelsIn(view).Where(label => label.WordWrap).ToList();

            Assert.NotEmpty(wrapped);
            Assert.All(wrapped, label => Assert.Equal(VerticalAlignment.Top, label.VerticalAlignment));
        }
    }

    private static IEnumerable<UILabel> LabelsIn(UIElement element) => element switch
    {
        UILabel label => [label],
        UIPanel panel => panel.Children.SelectMany(LabelsIn),
        _ => []
    };
}
