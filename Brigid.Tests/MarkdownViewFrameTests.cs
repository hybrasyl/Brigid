#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Data.AssetPacks;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-217: the markdown notice and the lobby About are a <see cref="FramePanel" />. With no theme they draw the flat
///     frame and read no legacy art (<c>dlgframe.epf</c>), so they show with no game data. The title bar and the text sit
///     inside the frame, also inside a wider themed border.
/// </summary>
[Collection("FontEngine")]
public sealed class MarkdownViewFrameTests : IDisposable
{
    private UiThemePack? Theme;

    public MarkdownViewFrameTests()
    {
        FontEngine.Initialize(0);
        AssetPackRegistry.SetUiThemeForTests(null);
    }

    public void Dispose()
    {
        AssetPackRegistry.SetUiThemeForTests(null);
        Theme?.Dispose();
    }

    private static MarkdownView ShownView(bool useTheme = false)
    {
        var view = new MarkdownView(new Rectangle(10, 20, 400, 300)) { UseTheme = useTheme };
        view.Show("# Notice\n\nSome text.");

        return view;
    }

    //the notice in the world did not take the theme: the world's root does not, and only the lobby's parent did
    [Fact]
    public void TheNoticeTakesTheThemeItself() => Assert.Equal(true, new MarkdownView(new Rectangle(0, 0, 400, 300)).UseTheme);

    [Fact]
    public void ItShowsWithNoGameDataInTheFlatFrame()
    {
        var view = ShownView();

        Assert.True(view.Visible);
        Assert.IsAssignableFrom<FramePanel>(view);
        Assert.Equal(DialogPalette.FrameFill, view.BackgroundColor);
        Assert.Equal(1, view.FrameBorder);
        Assert.Equal(new Rectangle(10, 20, 400, 300), new Rectangle(view.X, view.Y, view.Width, view.Height));
    }

    [Fact]
    public void TheTitleBarAndTheTextAreInsideTheFlatFrame() => AssertInside(ShownView(), MarkdownView.PADDING);

    //a theme frame with a 12 px border moves the title bar and the text in by the border and the gap
    [Fact]
    public void TheTitleBarAndTheTextAreInsideAWiderThemeFrame()
    {
        Theme = UiThemeTests.BuildPack(
            "{ \"parts\": { \"frame.panel\": { \"file\": \"frame.png\", \"slice\": [12, 12, 12, 12] } } }",
            ("frame.png", UiThemeTests.Png(64, 64)));
        AssetPackRegistry.SetUiThemeForTests(Theme);

        var view = ShownView(useTheme: true);
        var inset = view.InsetFor(MarkdownView.PADDING);

        Assert.True(inset > MarkdownView.PADDING);
        AssertInside(view, inset);
    }

    private static void AssertInside(MarkdownView view, int inset)
    {
        var title = view.FindChild<UILabel>("title")!;
        var close = view.FindChild<TextButton>("close")!;
        var content = view.FindChild<UIElement>("content")!;

        Assert.Equal(inset, title.X);
        Assert.Equal(view.Width - inset, close.X + close.Width);
        Assert.True(content.X > inset);
        Assert.True(content.Y > title.Y + title.Height);
        Assert.True(content.X + content.Width <= view.Width - inset);
        Assert.True(content.Y + content.Height <= view.Height - inset);
    }
}
