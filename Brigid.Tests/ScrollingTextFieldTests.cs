using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Controls.World.Popups.Boards;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Xunit;

namespace Brigid.Tests;

// BRIG-155: the multi-line text box with its scroll bar at its right that the Diary edit, the post form and the paper
// share. The box takes the bounds less the bar, in the space of its own parent; the bar follows the lines of the box.
[Collection("FontEngine")]
public sealed class ScrollingTextFieldTests : IDisposable
{
    private readonly ScrollingTextField Field = new("body", "body_scrollbar", 500);

    public ScrollingTextFieldTests() => FontEngine.Initialize(0);

    public void Dispose()
    {
        Field.Box.Dispose();
        Field.Bar.Dispose();
    }

    [Fact]
    public void TheBoxIsAMultiLineInputFieldWithItsNames()
    {
        Assert.Equal(("body", "body_scrollbar"), (Field.Box.Name, Field.Bar.Name));
        Assert.True(Field.Box.IsMultiLine);
        Assert.True(Field.Box.IsTabStop);
        Assert.Equal(500, Field.Box.MaxLength);
        Assert.Equal(DialogPalette.ForRole(ThemeRoles.InputText), Field.Box.ForegroundColor);
    }

    [Fact]
    public void TheBarIsAtTheRightAndTheBoxTakesTheRest()
    {
        Field.Place(new Rectangle(10, 20, 100, 50));

        Assert.Equal(new Rectangle(10, 20, 100 - ScrollBarControl.DEFAULT_WIDTH, 50), Field.Box.Bounds);
        Assert.Equal(new Rectangle(10 + 100 - ScrollBarControl.DEFAULT_WIDTH, 20, ScrollBarControl.DEFAULT_WIDTH, 50), Field.Bar.Bounds);
    }

    //the box's parent is at the origin of the bounds, as the slot pane of the Diary edit is
    [Fact]
    public void TheBoxIsInTheSpaceOfItsParent()
    {
        Field.Place(new Rectangle(10, 20, 100, 50), new Point(10, 20));

        Assert.Equal(new Rectangle(0, 0, 100 - ScrollBarControl.DEFAULT_WIDTH, 50), Field.Box.Bounds);
        Assert.Equal(10 + 100 - ScrollBarControl.DEFAULT_WIDTH, Field.Bar.X);
    }

    [Fact]
    public void ABoundsNarrowerThanTheBarGiveTheBoxNoWidth()
    {
        Field.Place(new Rectangle(10, 20, 8, 50));

        Assert.Equal(0, Field.Box.Width);
        Assert.Equal(10, Field.Bar.X);
    }

    [Fact]
    public void SyncGivesTheBarTheLinesOfTheBox()
    {
        Field.Place(new Rectangle(0, 0, 200, 4 * TextRenderer.CHAR_HEIGHT));
        Field.Box.Text = string.Join("\n", Enumerable.Range(1, 10));
        Field.Box.Update(new GameTime());

        Field.Sync();

        Assert.Equal(Field.Box.LineCount, Field.Bar.TotalItems);
        Assert.Equal(Field.Box.LineCount - Field.Box.VisibleLineCount, Field.Bar.MaxValue);
        Assert.True(Field.Bar.MaxValue > 0);
    }

    //the wheel on the bar scrolls the box by whole lines
    [Fact]
    public void TheBarScrollsTheBox()
    {
        Field.Place(new Rectangle(0, 0, 200, 4 * TextRenderer.CHAR_HEIGHT));
        Field.Box.Text = string.Join("\n", Enumerable.Range(1, 10));
        Field.Box.Update(new GameTime());
        Field.Sync();

        Field.Bar.OnMouseScroll(new MouseScrollEvent { Delta = -2 });

        Assert.Equal(2 * TextRenderer.CHAR_HEIGHT, Field.Box.ScrollOffset);
    }

    //the body of the post form takes the width and the height under the subject, with its bar at the right
    [Fact]
    public void TheBodyOfThePostFormFillsThePaneUnderTheSubject()
    {
        using var pane = new PostComposePane(new Rectangle(0, 0, 300, 200));
        var body = pane.FindChild<UITextBox>("Body")!;
        var bar = pane.FindChild<ScrollBarControl>("BodyScrollBar")!;

        Assert.True(body.Y > 0);
        Assert.Equal(new Rectangle(0, body.Y, 300 - ScrollBarControl.DEFAULT_WIDTH, 200 - body.Y), body.Bounds);
        Assert.Equal(new Rectangle(300 - ScrollBarControl.DEFAULT_WIDTH, body.Y, ScrollBarControl.DEFAULT_WIDTH, 200 - body.Y), bar.Bounds);
    }
}
