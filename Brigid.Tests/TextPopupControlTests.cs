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
///     The Sign, Paper and Book modal (BRIG-122, the layout of BRIG-203): the title-row frame at 330 by 200, the title of
///     each look, the pages of a book, and the keys.
/// </summary>
[Collection("FontEngine")]
public class TextPopupControlTests
{
    //the world of the new HUD
    private static readonly Rectangle World = new(4, 24, 632, 347);

    public TextPopupControlTests() => FontEngine.Initialize(0);

    private static TextPopupControl Popup()
    {
        var popup = new TextPopupControl();
        popup.SetViewportBounds(World);

        return popup;
    }

    [Fact]
    public void EveryChildHasAUniqueName() => UiAssert.NamedTree(new TextPopupControl());

    [Theory]
    [InlineData(PopupStyle.Scroll, "Paper", false)]
    [InlineData(PopupStyle.NonScroll, "Paper", false)]
    [InlineData(PopupStyle.Wooden, "Sign", true)]
    public void EachLookHasTheWireframeSizeAndItsTitle(PopupStyle style, string title, bool sign)
    {
        var popup = Popup();
        var scroll = popup.FindChild<ScrollView>("text")!;
        var close = popup.FindChild<TextButton>("close")!;

        popup.Show("Text.", style);

        Assert.Equal(title, popup.TitleText);
        Assert.Equal(sign, popup.ShowsSign);
        Assert.Equal(new Point(330, 200), new Point(popup.Width, popup.Height));
        Assert.True(close.Visible);
        Assert.Equal(new Point(6, 7), new Point(close.X, close.Y));
        Assert.True(scroll.Bar.Visible);

        //the text fills the panel under the title row, inside the frame padding; the sign's text ends above its posts
        Assert.Equal(new Rectangle(6, 22, 318, sign ? 200 - TextPopupControl.SIGN_POSTS_H - 22 : 172), new Rectangle(scroll.X, scroll.Y, scroll.Width, scroll.Height));
        Assert.Equal(World.X + (World.Width - 330) / 2, popup.X);

        popup.Hide();
    }

    [Fact]
    public void ASecondShowChangesTheLookAndKeepsThePopupOpen()
    {
        var popup = Popup();
        var closes = 0;
        popup.OnClose += () => closes++;

        popup.Show("A paper.");
        popup.Show("A sign.", PopupStyle.Wooden);

        Assert.True(popup.Visible);
        Assert.Equal("Sign", popup.TitleText);
        Assert.Equal("A sign.", popup.ShownText);
        Assert.Equal(0, closes);

        //a paper after the sign takes the full text area again
        popup.Show("A paper.");
        Assert.Equal(172, popup.FindChild<ScrollView>("text")!.Height);
    }

    [Fact]
    public void TheTextTakesTheTextRole()
    {
        var popup = Popup();
        var message = popup.FindChild<UILabel>("message")!;

        popup.Show("A sign.", PopupStyle.Wooden);
        message.ApplyForegroundRole();

        Assert.Equal(DialogPalette.ForRole(ThemeRoles.Text), message.DrawnForegroundColor);
    }

    [Fact]
    public void ABookTurnsItsPagesWithTheButtonsAndTheKeys()
    {
        var popup = Popup();
        var previous = popup.FindChild<TextButton>("previous_page")!;
        var next = popup.FindChild<TextButton>("next_page")!;

        popup.ShowBook("Book", ["One.", "Two.", "Three."]);

        Assert.Equal("Book 1/3", popup.TitleText);
        Assert.Equal("One.", popup.ShownText);
        Assert.True(previous.Visible);
        Assert.False(previous.Enabled);
        Assert.True(next.Enabled);

        //< and > are at the right end of the title row, > at the end
        Assert.Equal(330 - 6 - 14, next.X);
        Assert.Equal(next.X - 2 - 14, previous.X);

        next.PerformClick();
        Assert.Equal("Book 2/3", popup.TitleText);
        Assert.Equal("Two.", popup.ShownText);

        popup.OnKeyDown(new KeyDownEvent { Key = Keys.Right });
        Assert.Equal("Book 3/3", popup.TitleText);
        Assert.False(next.Enabled);

        //the last page does not turn further, and the key does not close the book
        popup.OnKeyDown(new KeyDownEvent { Key = Keys.Right });
        Assert.Equal(2, popup.PageIndex);
        Assert.True(popup.Visible);

        popup.OnKeyDown(new KeyDownEvent { Key = Keys.Left });
        Assert.Equal("Book 2/3", popup.TitleText);
        Assert.True(previous.Enabled);
    }

    [Fact]
    public void ABookWithNoPagesHasOneEmptyPage()
    {
        var popup = Popup();

        popup.ShowBook("Book", []);

        Assert.Equal(1, popup.PageCount);
        Assert.Equal("Book 1/1", popup.TitleText);
        Assert.Equal(string.Empty, popup.ShownText);
        Assert.False(popup.FindChild<TextButton>("next_page")!.Enabled);
    }

    [Fact]
    public void APaperHasNoPageButtons()
    {
        var popup = Popup();

        popup.ShowBook("Book", ["One.", "Two."]);
        popup.Show("A paper.");

        Assert.False(popup.FindChild<TextButton>("previous_page")!.Visible);
        Assert.False(popup.FindChild<TextButton>("next_page")!.Visible);
        Assert.Equal(0, popup.PageCount);

        //Left and Right do not turn the pages of a paper
        popup.OnKeyDown(new KeyDownEvent { Key = Keys.Right });
        Assert.Equal("A paper.", popup.ShownText);
    }

    [Theory]
    [InlineData(Keys.Escape, false)]
    [InlineData(Keys.Space, false)]
    [InlineData(Keys.Enter, false)]
    [InlineData(Keys.A, true)]
    public void TheKeysCloseThePopup(Keys key, bool staysOpen)
    {
        var popup = Popup();
        var closes = 0;
        popup.OnClose += () => closes++;
        popup.Show("Text.");

        var e = new KeyDownEvent { Key = key };
        popup.OnKeyDown(e);

        Assert.True(e.Handled);
        Assert.Equal(staysOpen, popup.Visible);
        Assert.Equal(staysOpen ? 0 : 1, closes);
    }

    [Fact]
    public void AltEnterDoesNotCloseThePopup()
    {
        var popup = Popup();
        popup.Show("Text.");

        popup.OnKeyDown(new KeyDownEvent { Key = Keys.Enter, Modifiers = KeyModifiers.Alt });

        Assert.True(popup.Visible);
    }

    [Fact]
    public void XClosesThePopup()
    {
        var popup = Popup();
        popup.Show("Text.");

        popup.FindChild<TextButton>("close")!.PerformClick();

        Assert.False(popup.Visible);
    }
}
