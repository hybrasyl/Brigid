using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace Brigid.Tests;

// BRIG-153: the markdown with a scroll bar that MarkdownView and the Help window share. The bar shows only for a text
// taller than the view; the wheel and the keys move the text in steps, to its end and no further.
[Collection("FontEngine")]
public sealed class MarkdownScrollViewTests
{
    public MarkdownScrollViewTests() => FontEngine.Initialize(0);

    private static readonly string LongText = string.Join("\n\n", Enumerable.Range(1, 40).Select(line => $"Line {line} of the text."));

    private static MarkdownScrollView View(string markdown)
    {
        var view = new MarkdownScrollView();
        view.SetBounds(new Rectangle(0, 0, 300, 100));
        view.SetMarkdown(markdown);

        return view;
    }

    private static ScrollBarControl Bar(MarkdownScrollView view) => view.FindChild<ScrollBarControl>("scrollbar")!;

    [Fact]
    public void TheBarShowsOnlyForATallText()
    {
        Assert.False(Bar(View("One line.")).Visible);
        Assert.True(Bar(View(LongText)).Visible);
    }

    [Fact]
    public void TheTextKeepsTheWidthOfTheBarWhenTheBarHides()
    {
        var view = View("One line.");

        Assert.True(view.Block.Width < view.Width - ScrollBarControl.DEFAULT_WIDTH);
        Assert.Equal(view.Height, view.Block.Height);
    }

    [Fact]
    public void TheWheelAndTheKeysMoveTheTextToItsEnd()
    {
        var view = View(LongText);

        view.OnMouseScroll(new MouseScrollEvent { Delta = -1 });
        Assert.Equal(MarkdownScrollView.SCROLL_STEP, view.ScrollY);
        Assert.Equal(view.ScrollY, view.Block.ScrollY);

        Assert.True(view.ScrollByKey(Keys.End));
        Assert.Equal(view.Block.ContentHeight - view.Block.Height, view.ScrollY);

        Assert.True(view.ScrollByKey(Keys.Home));
        Assert.Equal(0, view.ScrollY);
        Assert.False(view.ScrollByKey(Keys.A));
    }

    //new text shows from its top
    [Fact]
    public void NewTextShowsFromItsTop()
    {
        var view = View(LongText);
        view.ScrollByKey(Keys.End);

        view.SetMarkdown(LongText + "\n\nOne more line.");

        Assert.Equal(0, view.ScrollY);
    }

    //the wheel stops at the view also when the text fits, so it does not scroll the chat box under it
    [Fact]
    public void TheWheelStopsAtTheView()
    {
        var wheel = new MouseScrollEvent { Delta = -1 };

        View("One line.").OnMouseScroll(wheel);

        Assert.True(wheel.Handled);
    }
}
