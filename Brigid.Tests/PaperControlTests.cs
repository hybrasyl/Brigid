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
        paper.ShowEditablePaper(5, "Second.", 20, 12);

        Assert.Equal([((byte)3, "First.")], saves);

        paper.ShowPaper("Read only.", 20, 12, centered: false);

        Assert.Equal([((byte)3, "First."), ((byte)5, "Second.")], saves);
        Assert.False(paper.IsEditable);
        Assert.False(paper.NoteField.IsFocused);

        paper.Hide();

        Assert.Equal(2, saves.Count);
    }

    [Fact]
    public void AnEditablePaperSavesNoMoreThanTheTextLimit()
    {
        var paper = Paper();
        string? saved = null;
        paper.OnSave += (_, text) => saved = text;

        paper.ShowEditablePaper(1, new string('a', 4000), 30, 20);
        paper.Hide();

        Assert.Equal(3500, saved!.Length);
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
