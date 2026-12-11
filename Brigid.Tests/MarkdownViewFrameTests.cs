using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Xunit;

namespace Brigid.Tests;

// BRIG-217: the markdown notice and the lobby About are a FramePanel. With no theme they draw the flat frame and read no
// legacy art (dlgframe.epf), so they show with no game data, and the title bar and the text sit inside the frame.
[Collection("FontEngine")]
public sealed class MarkdownViewFrameTests
{
    public MarkdownViewFrameTests() => FontEngine.Initialize(0);

    private static MarkdownView ShownView()
    {
        var view = new MarkdownView(new Rectangle(10, 20, 400, 300));
        view.Show("# Notice\n\nSome text.");

        return view;
    }

    [Fact]
    public void ItShowsWithNoGameDataInTheFlatFrame()
    {
        var view = ShownView();

        Assert.True(view.Visible);
        Assert.IsAssignableFrom<FramePanel>(view);
        Assert.Null(view.Background);
        Assert.Equal(DialogPalette.FrameFill, view.BackgroundColor);
        Assert.Equal(1, view.FrameBorder);
        Assert.Equal(new Rectangle(10, 20, 400, 300), new Rectangle(view.X, view.Y, view.Width, view.Height));
    }

    [Fact]
    public void TheTitleBarAndTheTextAreInsideTheFrame()
    {
        var view = ShownView();
        var title = view.FindChild<UILabel>("Title")!;
        var close = view.FindChild<TextButton>("close")!;
        var content = view.FindChild<UIElement>("MarkdownContent")!;

        Assert.Equal(MarkdownView.FRAME_PAD, title.X);
        Assert.Equal(view.Width - MarkdownView.FRAME_PAD, close.X + close.Width);
        Assert.True(content.X > MarkdownView.FRAME_PAD);
        Assert.True(content.Y > title.Y + title.Height);
        Assert.True(content.X + content.Width <= view.Width - MarkdownView.FRAME_PAD);
        Assert.True(content.Y + content.Height <= view.Height - MarkdownView.FRAME_PAD);
    }
}
