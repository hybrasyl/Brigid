#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The server's papers (BRIG-203): the size from the packet inside the viewport, the read-only text, the editable
///     paper and its save, and the keys.
/// </summary>
[Collection("FontEngine")]
public class PaperControlTests
{
    //the world of the new HUD
    private static readonly Rectangle World = new(4, 24, 632, 347);

    public PaperControlTests() => FontEngine.Initialize(0);

    private static PaperControl Paper()
    {
        var paper = new PaperControl();
        paper.SetViewportBounds(World);

        return paper;
    }

    private static Rectangle Bounds(UIElement element) => new(element.X, element.Y, element.Width, element.Height);

    private static void Type(UITextBox box, string text)
    {
        foreach (var c in text)
            box.OnTextInput(new TextInputEvent { Character = c });
    }

    [Fact]
    public void EveryChildHasAUniqueName() => UiAssert.NamedTree(new PaperControl());

    [Theory]
    [InlineData(5, 3, 330, 200)]
    [InlineData(20, 12, 20 * 16 + 2 * 6 + 16, 22 + 12 * 16 + 6)]
    [InlineData(30, 20, 30 * 16 + 2 * 6 + 16, 347)]
    [InlineData(60, 40, 632, 347)]
    public void APaperTakesItsSizeInsideTheViewport(int width, int height, int panelWidth, int panelHeight)
    {
        var paper = Paper();

        paper.ShowPaper("Text.", width, height, centered: false);

        Assert.Equal(new Point(panelWidth, panelHeight), new Point(paper.Width, paper.Height));
        Assert.True(World.Contains(Bounds(paper)));
        Assert.Equal("Paper", paper.TitleText);
    }

    [Fact]
    public void ASmallerPaperAfterALargeOneShrinks()
    {
        var paper = Paper();

        paper.ShowPaper("Large.", 60, 40, centered: false);
        paper.ShowPaper("Small.", 5, 3, centered: false);

        Assert.Equal(new Point(330, 200), new Point(paper.Width, paper.Height));
    }

    [Fact]
    public void ANewViewportSizesAnOpenPaperAgain()
    {
        var paper = Paper();
        var small = new Rectangle(0, 0, 400, 300);

        paper.ShowPaper("Text.", 60, 40, centered: false);
        paper.SetViewportBounds(small);

        Assert.Equal(new Point(400, 300), new Point(paper.Width, paper.Height));
        Assert.True(small.Contains(Bounds(paper)));

        paper.SetViewportBounds(World);

        Assert.Equal(new Point(632, 347), new Point(paper.Width, paper.Height));
    }

    [Fact]
    public void AViewportSmallerThanThePaperModalKeepsTheWireframeSize()
    {
        var paper = new PaperControl();
        paper.SetViewportBounds(new Rectangle(0, 0, 300, 150));

        paper.ShowPaper("Text.", 60, 40, centered: false);

        Assert.Equal(new Point(330, 200), new Point(paper.Width, paper.Height));
    }

    [Fact]
    public void APaperShowsATabAsALineBreakAndCanCentreItsLines()
    {
        var paper = Paper();
        var message = paper.FindChild<UILabel>("message")!;

        paper.ShowPaper("One\tTwo", 20, 12, centered: true);

        Assert.Equal("One\nTwo", paper.ShownText);
        Assert.Equal(HorizontalAlignment.Center, message.HorizontalAlignment);

        paper.ShowPaper("Left.", 20, 12, centered: false);

        Assert.Equal(HorizontalAlignment.Left, message.HorizontalAlignment);
    }

    [Fact]
    public void AnEditablePaperSavesItsTextWithItsSlotWhenItCloses()
    {
        var paper = Paper();
        var saves = new List<(byte Slot, string Text)>();
        paper.OnSave += (slot, text) => saves.Add((slot, text));

        paper.ShowEditablePaper(7, "One\tTwo", 30, 20);

        Assert.True(paper.IsEditable);
        Assert.True(paper.NoteField.Visible);
        Assert.True(paper.NoteField.IsFocused);
        Assert.False(paper.FindChild<ScrollView>("text")!.Visible);
        Assert.Equal("One\nTwo", paper.NoteField.Text);

        paper.NoteField.OnTextInput(new TextInputEvent { Character = '!' });
        paper.OnKeyDown(new KeyDownEvent { Key = Keys.Escape });

        Assert.False(paper.Visible);
        Assert.False(paper.NoteField.IsFocused);
        Assert.Equal([((byte)7, "!One\tTwo")], saves);
    }

    [Fact]
    public void XSavesAnEditablePaperOnce()
    {
        var paper = Paper();
        var saves = 0;
        paper.OnSave += (_, _) => saves++;

        paper.ShowEditablePaper(2, "Text.", 20, 12);
        Type(paper.NoteField, "More. ");
        paper.FindChild<TextButton>("close")!.PerformClick();
        paper.Hide();

        Assert.Equal(1, saves);
    }

    [Fact]
    public void ANewPaperSavesTheOpenEditablePaperFirst()
    {
        var paper = Paper();
        var saves = new List<(byte Slot, string Text)>();
        paper.OnSave += (slot, text) => saves.Add((slot, text));

        paper.ShowEditablePaper(3, "First.", 20, 12);
        Type(paper.NoteField, "A ");
        paper.ShowEditablePaper(5, "Second.", 20, 12);

        Assert.Equal([((byte)3, "A First.")], saves);

        Type(paper.NoteField, "B ");
        paper.ShowPaper("Read only.", 20, 12, centered: false);

        Assert.Equal([((byte)3, "A First."), ((byte)5, "B Second.")], saves);
        Assert.False(paper.IsEditable);
        Assert.False(paper.NoteField.IsFocused);

        paper.Hide();

        Assert.Equal(2, saves.Count);
    }

    //a note that the player did not change is not sent, when it closes or when another paper arrives; a changed note
    //longer than the field's limit is cut to the limit
    [Fact]
    public void AnUnchangedNoteIsNotSavedAndALongChangedNoteIsCut()
    {
        var paper = Paper();
        var saves = new List<string>();
        paper.OnSave += (_, text) => saves.Add(text);

        paper.ShowEditablePaper(1, new string('a', 4000), 30, 20);
        paper.Hide();
        paper.ShowEditablePaper(1, new string('a', 4000), 30, 20);
        paper.ShowEditablePaper(2, "Short.", 30, 20);

        Assert.Empty(saves);

        paper.ShowEditablePaper(1, new string('a', 4000), 30, 20);
        paper.NoteField.OnKeyDown(new KeyDownEvent { Key = Keys.Delete });
        paper.Hide();

        Assert.Equal(3500, Assert.Single(saves).Length);
    }

    //the cut at the limit does not split a surrogate pair
    [Fact]
    public void TheCutDoesNotSplitASurrogatePair()
    {
        var paper = Paper();
        var saves = new List<string>();
        paper.OnSave += (_, text) => saves.Add(text);

        paper.ShowEditablePaper(1, new string('a', 3499) + "\U0001F600" + new string('a', 100), 30, 20);
        paper.NoteField.OnKeyDown(new KeyDownEvent { Key = Keys.End });
        paper.NoteField.OnKeyDown(new KeyDownEvent { Key = Keys.Back });
        paper.Hide();

        Assert.Equal(new string('a', 3499), Assert.Single(saves));
    }

    //each paper starts with a new field: no undo to the last paper's text, and no kept selection that takes the first
    //typed character
    [Fact]
    public void ANewPaperHasNoUndoAndNoSelectionOfTheLastPaper()
    {
        var paper = Paper();
        var saves = new List<(byte Slot, string Text)>();
        paper.OnSave += (slot, text) => saves.Add((slot, text));

        paper.ShowEditablePaper(1, "alpha", 20, 12);
        Type(paper.NoteField, "x");
        paper.NoteField.SelectAll();
        paper.ShowEditablePaper(2, "bravo", 20, 12);

        Type(paper.NoteField, "X");

        Assert.Equal("Xbravo", paper.NoteField.Text);

        paper.NoteField.Undo();
        paper.NoteField.Undo();

        Assert.Equal("bravo", paper.NoteField.Text);

        paper.Hide();

        Assert.Equal([((byte)1, "xalpha")], saves);
    }

    //a transfer or a lost connection discards an editable paper: its slot names an item of the old server
    [Fact]
    public void DiscardClosesAnEditablePaperWithNoSave()
    {
        var paper = Paper();
        var saves = 0;
        paper.OnSave += (_, _) => saves++;

        paper.ShowEditablePaper(1, "Text.", 20, 12);
        Type(paper.NoteField, "Changed. ");
        paper.Discard();

        Assert.False(paper.Visible);
        Assert.Equal(0, saves);

        //the next paper saves as before
        paper.ShowEditablePaper(2, "Text.", 20, 12);
        Type(paper.NoteField, "Changed. ");
        paper.Hide();

        Assert.Equal(1, saves);
    }

    //the centered flag of a read-only paper centres each wrapped line; a paper that is not centred starts at the left
    [Fact]
    public void ACenteredPaperCentresItsLines()
    {
        var paper = Paper();
        paper.ShowPaper("Hi", 20, 12, centered: true);

        var label = paper.FindChild<UILabel>("message")!;
        var width = label.Width - label.PaddingLeft - label.PaddingRight;

        Assert.Equal(HorizontalAlignment.Center, label.HorizontalAlignment);
        Assert.Equal((width - label.MeasureText("Hi")) / 2, label.WrappedLineX("Hi", 0, width));

        paper.ShowPaper("Hi", 20, 12, centered: false);

        Assert.Equal(0, label.WrappedLineX("Hi", 0, width));
    }

    //a line that cannot break and is wider than the paper starts at the left, so its start is not clipped
    [Fact]
    public void ACenteredLineWiderThanThePaperStartsAtTheLeft()
    {
        var paper = Paper();
        var word = new string('W', 400);
        paper.ShowPaper(word, 20, 12, centered: true);

        var label = paper.FindChild<UILabel>("message")!;

        Assert.Equal(0, label.WrappedLineX(word, 0, label.MeasureText(word) - 1));
    }

    [Fact]
    public void AReadOnlyPaperSavesNothing()
    {
        var paper = Paper();
        var saves = 0;
        paper.OnSave += (_, _) => saves++;

        paper.ShowPaper("Text.", 20, 12, centered: false);
        paper.Hide();

        Assert.Equal(0, saves);
    }

    [Theory]
    [InlineData(Keys.Space)]
    [InlineData(Keys.Enter)]
    public void SpaceAndEnterCloseAReadOnlyPaperButNotAnEditablePaper(Keys key)
    {
        var paper = Paper();

        paper.ShowEditablePaper(1, "Text.", 20, 12);
        paper.OnKeyDown(new KeyDownEvent { Key = key });

        Assert.True(paper.Visible);

        paper.ShowPaper("Text.", 20, 12, centered: false);
        paper.OnKeyDown(new KeyDownEvent { Key = key });

        Assert.False(paper.Visible);
    }

    [Fact]
    public void ADisposedPaperDoesNotKeepTheFocus()
    {
        var paper = Paper();

        paper.ShowEditablePaper(1, "Text.", 20, 12);
        paper.Dispose();

        Assert.False(paper.NoteField.IsFocused);
    }

    //the field of an editable paper fills the content, less its bar at the right. It has no other field to go to, so it
    //keeps Tab, and the key does not reach the hotkeys of the world (the tab map)
    [Fact]
    public void TheFieldOfAnEditablePaperFillsTheContentAndKeepsTab()
    {
        var paper = Paper();
        paper.ShowEditablePaper(7, "One", 30, 20);
        var content = paper.ContentBounds;
        var bar = paper.FindChild<ScrollBarControl>("note_scrollbar")!;

        Assert.Equal(new Rectangle(content.X, content.Y, content.Width - ScrollBarControl.DEFAULT_WIDTH, content.Height), Bounds(paper.NoteField));
        Assert.Equal(new Rectangle(content.Right - ScrollBarControl.DEFAULT_WIDTH, content.Y, ScrollBarControl.DEFAULT_WIDTH, content.Height), Bounds(bar));

        paper.NoteField.IsFocused = true;
        var tab = new KeyDownEvent { Key = Keys.Tab };
        paper.NoteField.OnKeyDown(tab);

        Assert.True(tab.Handled);
    }
}
