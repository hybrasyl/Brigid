#region
using Brigid.Controls.Components;
using Brigid.Controls.Scrolling;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     The Sign, Paper and Book modal (BRIG-122, the layout of BRIG-203): a <see cref="CenteredModalPanel" /> with the
///     <see cref="ModalFrame.TitleRow" /> frame, 330 by 200, centred in its viewport, with the text in a scroll view under
///     the title row. Every HUD shows it, and it has one size under any theme.
///     <list type="bullet">
///         <item>
///             The server's ScrollWindow and NonScrollWindow show as a paper ("Paper"), and its WoodenBoard as a sign
///             ("Sign"). No server sends a title. The sign draws the <see cref="ThemeRoles.FrameSign" /> part, else the
///             flat frame (not the theme's <c>frame.panel</c>). Its text ends <see cref="SIGN_POSTS_H" /> above the bottom,
///             over the posts of the sign art.
///         </item>
///         <item>A book has pages: &lt; and &gt; at the right end of the title row, and the title shows the page number.</item>
///     </list>
///     The mouse wheel scrolls the text from anywhere on the modal. Escape, Space and Enter close it, and Left and Right
///     turn the pages of a book. The server's papers (<c>0x35</c>, <c>0x1B</c>) show in <see cref="PaperControl" />.
/// </summary>
public sealed class TextPopupControl : CenteredModalPanel
{
    public const int PANEL_W = 330;
    public const int PANEL_H = 200;

    //the text of the sign ends this far above the bottom of the modal, as on retail: the posts of the sign art are there
    internal const int SIGN_POSTS_H = 32;

    private readonly TextView Text;
    private readonly TextButton PreviousPage;
    private readonly TextButton NextPage;

    private Look Shown;
    private string BookTitle = string.Empty;
    private IReadOnlyList<string> Pages = [];

    public TextPopupControl()
        : base("Paper", PANEL_W, PANEL_H, ModalFrame.TitleRow)
    {
        Name = "textpopup";
        IsModal = true;

        Text = new TextView();
        AddChild(Text.Scroll);

        NextPage = AddTitleButton(">", () => TurnPage(1), "next_page");
        PreviousPage = AddTitleButton("<", () => TurnPage(-1), "previous_page");
        PreviousPage.Visible = false;
        NextPage.Visible = false;

        LayoutContent();
    }

    private enum Look
    {
        Paper,
        Sign,
        Book
    }

    /// <summary>The page of the book that shows, from 0.</summary>
    public int PageIndex { get; private set; }

    /// <summary>The number of pages of the book that shows; 0 when no book shows.</summary>
    public int PageCount => Shown == Look.Book ? Pages.Count : 0;

    /// <summary>True while the sign shows. Internal for the tests.</summary>
    internal bool ShowsSign => Shown == Look.Sign;

    /// <summary>The text that shows. Internal for the tests.</summary>
    internal string ShownText => Text.Label.Text;

    /// <summary>
    ///     Shows <paramref name="text" /> as a paper, or as a sign for <see cref="PopupStyle.Wooden" />, scrolled to the top.
    ///     When the modal is open, the text and the look change and the modal stays open.
    /// </summary>
    public void Show(string text, PopupStyle style = PopupStyle.Scroll)
    {
        var sign = style == PopupStyle.Wooden;

        Open(sign ? Look.Sign : Look.Paper, sign ? "Sign" : "Paper");
        Text.Show(text, centered: false);
        ShowOrRaise();
    }

    /// <summary>Shows a book of <paramref name="pages" /> at its first page. A book with no pages has one empty page.</summary>
    public void ShowBook(string title, IReadOnlyList<string> pages)
    {
        BookTitle = title;
        Pages = pages.Count > 0 ? pages : [string.Empty];
        PageIndex = 0;

        Open(Look.Book, BookTitle);
        ShowPage();
        ShowOrRaise();
    }

    private void Open(Look look, string title)
    {
        var relayout = (Shown == Look.Sign) != (look == Look.Sign);
        Shown = look;
        SetTitle(title);
        PreviousPage.Visible = look == Look.Book;
        NextPage.Visible = look == Look.Book;

        if (relayout)
            LayoutContent();
    }

    private void ShowPage()
    {
        SetTitle($"{BookTitle} {PageIndex + 1}/{Pages.Count}");
        PreviousPage.SetEnabled(PageIndex > 0);
        NextPage.SetEnabled(PageIndex < Pages.Count - 1);
        Text.Show(Pages[PageIndex], centered: false);
    }

    private void TurnPage(int step)
    {
        var page = PageIndex + step;

        if ((Shown != Look.Book) || (page < 0) || (page >= Pages.Count))
            return;

        PageIndex = page;
        ShowPage();
    }

    protected override void LayoutContent()
    {
        var content = ContentBounds;

        if (Shown == Look.Sign)
            content.Height = Math.Min(content.Height, Height - SIGN_POSTS_H - content.Y);

        Text.Layout(content);
    }

    public override void Update(GameTime gameTime)
    {
        if (Visible)
            Text.Rewrap();

        base.Update(gameTime);
    }

    protected override void DrawChrome(SpriteBatch spriteBatch, Rectangle bounds)
    {
        if (Shown != Look.Sign)
        {
            base.DrawChrome(spriteBatch, bounds);

            return;
        }

        if (TryDrawThemePart(spriteBatch, ThemeRoles.FrameSign, bounds))
            return;

        //with no sign part, the flat frame: a sign does not take the theme's frame.panel
        DrawFlatChrome(spriteBatch, bounds);
    }

    public override void OnKeyDown(KeyDownEvent e)
    {
        //Alt+Enter changes the window size; it must not close the popup
        if (e.Key is Keys.Space || ((e.Key == Keys.Enter) && !e.Alt))
        {
            Hide();
            e.Handled = true;

            return;
        }

        if ((Shown == Look.Book) && (e.Key is Keys.Left or Keys.Right))
        {
            TurnPage(e.Key == Keys.Left ? -1 : 1);
            e.Handled = true;

            return;
        }

        //Escape closes; the base takes every other key
        base.OnKeyDown(e);
    }

    //the wheel scrolls the text from anywhere on the popup, not only over the text
    public override void OnMouseScroll(MouseScrollEvent e)
    {
        Text.Scroll.OnMouseScroll(e);
        e.Handled = true;
    }
}
