using System.Reflection;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Controls.World.Popups.Boards;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.Screens;
using Brigid.Systems;
using Brigid.ViewModel;
using DALib.Networking.Packets.Server;
using Microsoft.Xna.Framework;
using Xunit;

namespace Brigid.Tests;

// BRIG-155: the Mail window of the new HUD (Communicate). It opens on the Inbox from its button and W, on the first board
// from F7; its boxes are Inbox, the dimmed Outbox and the boards; each tool raises the request that the world screen
// sends; a reply has its subject and its original, which ^ and V hide and show.
[Collection("FontEngine")]
public sealed class MailWindowTests : IDisposable
{
    private const string PLAYER = "Sabrael";

    private readonly List<UIElement> Owned = [];
    private readonly List<string> Sent = [];
    private bool GameMaster;
    private string WorldServer = TEMUAIR_SERVER;

    private const string TEMUAIR_SERVER = "203.0.113.5:2611";
    private const string MEDENIA_SERVER = "203.0.113.6:2612";

    public MailWindowTests() => FontEngine.Initialize(0);

    public void Dispose()
    {
        foreach (var owned in Owned)
            owned.Dispose();
    }

    private static readonly List<(ushort, string)> Boards = [(0, "Mail"), (3, "Temuair"), (5, "Trade")];

    private static MailEntry Entry(short id, string author = "Kedian", string subject = "Hello", bool highlighted = false)
        => new(id, author, 3, 9, subject, highlighted);

    private static BoardPost Post(short id, string author = "Kedian", string subject = "Hello", bool enablePrev = true)
        => new(id, author, 3, 9, subject, "The body.", enablePrev);

    private (MainHudControl Hud, MailWindowControl Window) NewWindow()
    {
        var hud = new MainHudControl(DispatchProxy.Create<IWorldHud, MainHudControlTests.RecordingHud>(), attributes: new PlayerAttributes(), chat: new Chat());
        Owned.Add(hud);

        //as the world screen binds it: each request is one line of Sent
        var window = new MailWindowControl(() => PLAYER, () => GameMaster, () => WorldServer);
        window.BoardListRequested += () => Sent.Add("list");
        window.OpenRequested += () => hud.Windows.Open(HudWindows.Mail);
        window.BoardSelected += id => Sent.Add($"board {id}");
        window.PostSelected += id => Sent.Add($"post {id}");
        window.StepRequested += (id, forward) => Sent.Add($"step {id} {(forward ? "next" : "previous")}");
        window.DeleteRequested += id => Sent.Add($"delete {window.BoardId}/{id}");
        window.HighlightRequested += id => Sent.Add($"highlight {window.BoardId}/{id}");
        window.LoadMoreRequested += id => Sent.Add($"more {id}");
        window.SubmitRequested += (to, subject, body) => Sent.Add($"send {window.BoardId} {to ?? "board"}: {subject} | {body}");
        hud.Windows.BindPanel(HudWindows.Mail, window, window.Opened, window.Closed);

        return (hud, window);
    }

    private static TextButton Tool(MailWindowControl window, string name) => window.FindChild<TextButton>(name)!;

    private static void Click(UIElement element) => element.OnClick(new ClickEvent { Button = MouseButton.Left });

    private static string[] ToolNames(MailWindowControl window) => window.ToolsShown.Select(tool => tool.Name).ToArray();

    //the Inbox with three posts, the newest selected
    private void ShowInbox(MailWindowControl window, bool selectFirst = true)
    {
        window.ShowPostList(0, "Mail", [Entry(1), Entry(3), Entry(2)], isMail: true, allowHighlight: false);

        if (selectFirst)
            window.Posts.MoveSelection(1);

        //the window opened and asked for its boxes; a test reads the requests after it
        Sent.Clear();
    }

    [Fact]
    public void TheButtonOpensTheWindowOnTheInbox()
    {
        var (hud, window) = NewWindow();

        Click(hud.FindChild<IconButton>("mail")!);
        window.ShowBoardIndex(Boards);

        Assert.True(hud.Windows.PanelFor(HudWindows.Mail).Visible);
        Assert.Equal(["list", "board 0"], Sent);
    }

    //the M of the Diary: the window opens on the Inbox, then shows a new mail with the subject and the body; the next list
    //of the Inbox shows the list
    [Fact]
    public void ADraftOpensANewMailWhenTheInboxShows()
    {
        var (hud, window) = NewWindow();

        window.OpenWithDraft("Plans", "Go north.");
        hud.Windows.Open(HudWindows.Mail);
        window.ShowBoardIndex(Boards);
        Assert.Equal(["list", "board 0"], Sent);
        Assert.False(window.ShowsForm);

        window.ShowPostList(0, "Mail", [Entry(1)], isMail: true, allowHighlight: false);

        Assert.True(window.ShowsForm);
        Assert.Equal("New Mail", window.FormTitleText);
        Assert.Equal(string.Empty, window.Form.Recipient);
        Assert.Equal("Plans", window.Form.Subject);
        Assert.Equal("Go north.", window.Form.Body);

        Click(Tool(window, "cancel"));
        window.ShowPostList(0, "Mail", [Entry(1)], isMail: true, allowHighlight: false);

        Assert.True(window.ShowsList);
    }

    [Fact]
    public void ADraftWaitsForTheInboxNotABoard()
    {
        var (hud, window) = NewWindow();
        window.OpenWithDraft("Plans", "Go north.");
        hud.Windows.Open(HudWindows.Mail);

        window.ShowPostList(3, "Temuair", [Entry(7)], isMail: false, allowHighlight: false);
        Assert.False(window.ShowsForm);

        window.ShowPostList(0, "Mail", [Entry(1)], isMail: true, allowHighlight: false);
        Assert.True(window.ShowsForm);
    }

    [Fact]
    public void ACloseDropsTheDraft()
    {
        var (hud, window) = NewWindow();
        window.OpenWithDraft("Plans", "Go north.");
        hud.Windows.Open(HudWindows.Mail);
        hud.Windows.Close(HudWindows.Mail);
        hud.Windows.Open(HudWindows.Mail);

        window.ShowPostList(0, "Mail", [Entry(1)], isMail: true, allowHighlight: false);

        Assert.True(window.ShowsList);
    }

    //a long journal is cut to the most characters of a mail body, and the form shows what goes
    [Fact]
    public void ALongDraftIsCutToTheMostOfABody()
    {
        var (hud, window) = NewWindow();
        window.OpenWithDraft("Journal", new string('a', PostComposePane.BODY_MAX_LENGTH + 5));
        hud.Windows.Open(HudWindows.Mail);
        window.ShowPostList(0, "Mail", [Entry(1)], isMail: true, allowHighlight: false);

        Assert.Equal(PostComposePane.BODY_MAX_LENGTH, window.Form.Body.Length);
        Assert.Equal(MailWindowControl.CUT_MAIL_TITLE, window.FormTitleText);
    }

    //the author, the date, the subject and the body of the read view show in slots, as the fields of the reply form do,
    //with a space between the slots of the header; the Boards modal keeps its lines with no slots
    [Fact]
    public void TheReadViewShowsItsPartsInSlots()
    {
        var pane = new PostReadPane(new Rectangle(0, 0, 400, 200), slots: true);
        Owned.Add(pane);
        var slots = pane.SlotsShown.ToList();

        Assert.Equal(4, slots.Count);
        Assert.Equal(new Rectangle(0, 0, PostReadPane.SLOT_AUTHOR_W, 16), slots[0]);
        Assert.Equal(new Rectangle(slots[0].Right + PostReadPane.SLOT_GAP, 0, PostReadPane.SLOT_DATE_W, 16), slots[1]);
        Assert.Equal(slots[1].Right + PostReadPane.SLOT_GAP, slots[2].X);
        Assert.Equal(400, slots[2].Right);
        Assert.True(slots[3].Y > slots[0].Bottom);
        Assert.Equal(200, slots[3].Bottom);
        Assert.True(slots[3].Right < 400);

        var plain = new PostReadPane(new Rectangle(0, 0, 400, 200));
        Owned.Add(plain);
        Assert.Empty(plain.SlotsShown);
    }

    //before the first board comes, no box is selected: the Outbox, with no board id, is not the box of no board
    [Fact]
    public void NoBoxIsSelectedBeforeABoardComes()
    {
        var (hud, window) = NewWindow();

        Click(hud.FindChild<IconButton>("mail")!);
        window.ShowBoardIndex(Boards);
        window.BindRowsNow();

        Assert.Null(window.SelectedBoardId);
        Assert.Equal(["Inbox", "Outbox", "Temuair", "Trade"], window.BoxRows.OrderBy(row => row.Y).Select(row => row.TextShown));
        Assert.DoesNotContain(window.BoxRows, row => row.IsSelected);
    }

    [Fact]
    public void FirstBoardOpensTheFirstBoardOfTheList()
    {
        var (hud, window) = NewWindow();

        window.OpenOn(MailOpenTarget.FirstBoard);
        hud.Windows.Open(HudWindows.Mail);
        window.ShowBoardIndex(Boards);

        Assert.Equal(["list", "board 3"], Sent);
    }

    [Fact]
    public void FirstBoardWithNoBoardOpensTheInbox()
    {
        var (hud, window) = NewWindow();

        window.OpenOn(MailOpenTarget.FirstBoard);
        hud.Windows.Open(HudWindows.Mail);
        window.ShowBoardIndex([(0, "Mail")]);

        Assert.Equal(["list", "board 0"], Sent);
    }

    //the mail box of the top bar while the window shows a board: the boxes are there, so it asks for the Inbox at once
    [Fact]
    public void TheInboxOpensAtOnceWhenTheBoxesShow()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        window.ShowBoardIndex(Boards);
        Sent.Clear();

        window.OpenOn(MailOpenTarget.Inbox);

        Assert.Equal(["board 0"], Sent);
    }

    //a board that the server sends with no request opens the window and keeps it; the window asks for its boxes
    [Fact]
    public void ABoardFromTheServerOpensTheWindow()
    {
        var (hud, window) = NewWindow();

        window.ShowPostList(3, "Temuair", [Entry(7)], isMail: false, allowHighlight: false);
        window.ShowBoardIndex(Boards);

        Assert.True(hud.Windows.PanelFor(HudWindows.Mail).Visible);
        Assert.True(window.ShowsList);
        Assert.Equal(["list"], Sent);
        Assert.Equal((ushort)3, window.SelectedBoardId);
    }

    [Fact]
    public void TheBoxesAreTheInboxTheOutboxAndTheBoards()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        window.ShowBoardIndex(Boards);

        Assert.Equal(["Inbox", "Outbox", "Temuair", "Trade"], window.BoxesShownNow.Select(box => box.Name));
    }

    //the Outbox is dimmed, says why, and does nothing; a board's box asks for its first page
    [Fact]
    public void TheOutboxIsDimmedAndABoardBoxOpensItsBoard()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        window.ShowBoardIndex(Boards);
        window.BindRowsNow();
        Sent.Clear();

        var rows = window.BoxRows.OrderBy(row => row.Y).ToList();
        var outbox = rows[1];
        var tooltip = hud.FindChild<HudTooltip>("hud_tooltip")!;

        Assert.Equal("Outbox", outbox.TextShown);
        Assert.True(outbox.IsDimmed);
        Assert.False(rows[0].IsDimmed);

        outbox.SetPointerOn(true);
        Assert.True(tooltip.Visible);
        Assert.Contains(MailWindowControl.OUTBOX_TOOLTIP, tooltip.WrappedText);
        outbox.SetPointerOn(false);
        Assert.False(tooltip.Visible);
        rows[0].SetPointerOn(true);
        Assert.False(tooltip.Visible);

        Click(outbox);
        Click(rows[2]);

        Assert.Equal(["board 3"], Sent);
    }

    [Fact]
    public void TheListHasThePageButtonsDeleteReplyAndNew()
    {
        var (_, window) = NewWindow();
        ShowInbox(window);

        Assert.Equal(["previous", "next", "delete", "reply", "new"], ToolNames(window));
        Assert.True(Tool(window, "delete").Enabled);
    }

    //H is the highlight of a game master on a public board; never on the mail
    [Fact]
    public void HighlightShowsForAGameMasterOnAPublicBoardOnly()
    {
        var (_, window) = NewWindow();

        window.ShowPostList(3, "Temuair", [Entry(1)], isMail: false, allowHighlight: true);
        Assert.Contains("highlight", ToolNames(window));

        window.ShowPostList(3, "Temuair", [Entry(1)], isMail: false, allowHighlight: false);
        Assert.DoesNotContain("highlight", ToolNames(window));

        window.ShowPostList(0, "Mail", [Entry(1)], isMail: true, allowHighlight: true);
        Assert.DoesNotContain("highlight", ToolNames(window));
    }

    //D: the mail, the player's own post, or a game master
    [Fact]
    public void DeleteIsForTheMailTheOwnPostOrAGameMaster()
    {
        var (_, window) = NewWindow();

        window.ShowPostList(3, "Temuair", [Entry(1, author: "Kedian")], isMail: false, allowHighlight: false);
        window.Posts.MoveSelection(1);
        Assert.False(Tool(window, "delete").Enabled);

        window.ShowPostList(3, "Temuair", [Entry(1, author: "sabrael")], isMail: false, allowHighlight: false);
        window.Posts.MoveSelection(1);
        Assert.True(Tool(window, "delete").Enabled);

        GameMaster = true;
        window.ShowPostList(3, "Temuair", [Entry(1, author: "Kedian")], isMail: false, allowHighlight: true);
        window.Posts.MoveSelection(1);
        Assert.True(Tool(window, "delete").Enabled);

        //a game master's D does not depend on the last list: a post that the server sends after the mailbox
        window.ShowPostList(0, "Mail", [Entry(1)], isMail: true, allowHighlight: true);
        window.ShowPost(3, isMail: false, Post(9, author: "Kedian"));
        Assert.True(Tool(window, "delete").Enabled);
    }

    //each tool of the list raises its request, for the selected post (the newest)
    [Fact]
    public void TheToolsOfTheListRaiseTheirRequests()
    {
        var (_, window) = NewWindow();
        window.ShowPostList(3, "Temuair", [Entry(1), Entry(3, author: PLAYER), Entry(2)], isMail: false, allowHighlight: true);
        window.Posts.MoveSelection(1);
        Sent.Clear();

        Click(Tool(window, "highlight"));
        Click(Tool(window, "delete"));

        Assert.Equal(["highlight 3/3", "delete 3/3"], Sent);
    }

    //> pages the list; the page that reaches the end asks for the older posts, from the oldest
    [Fact]
    public void APageDownAtTheEndAsksForOlderPosts()
    {
        var (_, window) = NewWindow();
        var page = Enumerable.Range(1, 40).Select(id => Entry((short)id)).ToList();
        window.ShowPostList(3, "Temuair", page, isMail: false, allowHighlight: false);
        Sent.Clear();

        Click(Tool(window, "next"));
        Assert.Empty(Sent);

        Click(Tool(window, "next"));
        Click(Tool(window, "next"));

        Assert.Equal(["more 1"], Sent);
        Assert.True(window.IsPagingFor(3));
        Assert.False(window.IsPagingFor(5));
    }

    [Fact]
    public void AShortListAsksForNoOlderPosts()
    {
        var (_, window) = NewWindow();
        ShowInbox(window);

        Click(Tool(window, "next"));

        Assert.Empty(Sent);
    }

    [Fact]
    public void TheReadViewHasUpStepDeleteReplyAndNew()
    {
        var (_, window) = NewWindow();
        ShowInbox(window);

        window.ShowPost(0, isMail: true, Post(3, enablePrev: false));

        Assert.True(window.ShowsPost);
        Assert.Equal(["up", "previous", "next", "delete", "reply", "new"], ToolNames(window));
        Assert.False(Tool(window, "previous").Enabled);

        Click(Tool(window, "next"));
        Click(Tool(window, "up"));

        Assert.Equal(["step 3 next"], Sent);
        Assert.True(window.ShowsList);
    }

    //Up from a post whose board's list is not held asks for that board
    [Fact]
    public void UpFromAPostWithNoListAsksForItsBoard()
    {
        var (_, window) = NewWindow();

        window.ShowPost(5, isMail: false, Post(9));
        Sent.Clear();
        Click(Tool(window, "up"));

        Assert.Equal(["board 5"], Sent);
    }

    [Fact]
    public void AReplyHasItsSubjectItsRecipientAndItsOriginal()
    {
        var (_, window) = NewWindow();
        ShowInbox(window);
        window.ShowPost(0, isMail: true, Post(3, subject: "Trade"));

        Click(Tool(window, "reply"));

        Assert.True(window.ShowsForm);
        Assert.True(window.OriginalShown);
        Assert.Equal("Reply", window.FormTitleText);
        Assert.Equal("Re: Trade", window.Form.Subject);
        Assert.Equal("Kedian", window.Form.Recipient);
        Assert.True(window.Form.BodyHasFocus);
        Assert.Equal(["cancel", "discard", "original", "send"], ToolNames(window));

        Click(Tool(window, "send"));

        Assert.Equal(["send 0 Kedian: Re: Trade | "], Sent);
    }

    //^ hides the original and V shows it again; the form takes the body while it is hidden
    [Fact]
    public void TheOriginalHidesAndShowsAgain()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        window.ShowPost(0, isMail: true, Post(3));
        Click(Tool(window, "reply"));
        var withOriginal = window.Form.Height;

        Click(Tool(window, "original"));

        Assert.False(window.OriginalShown);
        Assert.Equal("V", Tool(window, "original").Text);
        Assert.True(window.Form.Height > withOriginal);

        Click(Tool(window, "original"));

        Assert.True(window.OriginalShown);
        Assert.Equal("^", Tool(window, "original").Text);
        Assert.Equal(withOriginal, window.Form.Height);
    }

    //the bar of X, ^ and Send is above the reply: under the original and its divider, else in the toolbar's row; the
    //Send text has the whole button
    [Fact]
    public void TheReplyBarIsAboveTheReply()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        window.ShowPost(0, isMail: true, Post(3));
        var toolbarY = Tool(window, "reply").Y;
        Click(Tool(window, "reply"));

        var divider = Assert.NotNull(window.ReplyDividerShown);
        var send = Tool(window, "send");

        foreach (var tool in new[] { Tool(window, "cancel"), Tool(window, "discard"), Tool(window, "original"), send })
        {
            Assert.True(tool.Y > divider.Bottom, $"{tool.Name} is over the divider");
            Assert.True(tool.Y + tool.Height <= window.Form.Y, $"{tool.Name} is not over the form");
        }

        //the tools are in the middle of the toolbar, and the original takes all of its height
        Assert.Equal(toolbarY - (MainHudLayout.WINDOW_BAR - MainHudLayout.WINDOW_TOOL) / 2, window.FindChild<UIPanel>("original")!.Y);
        Assert.Equal(send.Width, send.Children.OfType<UILabel>().Single().Width);

        Click(Tool(window, "original"));

        Assert.Null(window.ReplyDividerShown);
        Assert.Equal(toolbarY, Tool(window, "cancel").Y);
        Assert.Equal(toolbarY, send.Y);
    }

    //R in the list asks for the post, and its reply opens when the post comes
    [Fact]
    public void ReplyInTheListOpensTheReplyWhenThePostComes()
    {
        var (_, window) = NewWindow();
        ShowInbox(window);

        Click(Tool(window, "reply"));
        window.ShowPost(0, isMail: true, Post(3, subject: "Trade"));

        Assert.Equal(["post 3"], Sent);
        Assert.True(window.ShowsForm);
        Assert.Equal("Re: Trade", window.Form.Subject);

        //the cancel goes back to the list, where the reply started
        Click(Tool(window, "cancel"));
        Assert.True(window.ShowsList);
    }

    //+ makes a new post with no original and no toggle; a board post is by the player and has no recipient
    [Fact]
    public void ANewPostHasNoOriginal()
    {
        var (_, window) = NewWindow();
        window.ShowPostList(3, "Temuair", [Entry(1)], isMail: false, allowHighlight: false);
        Sent.Clear();

        Click(Tool(window, "new"));

        Assert.True(window.ShowsForm);
        Assert.False(window.OriginalShown);
        Assert.Equal("New Post", window.FormTitleText);
        Assert.Equal(["cancel", "discard", "send"], ToolNames(window));

        Click(Tool(window, "send"));
        Assert.Equal(["send 3 board:  | "], Sent);
    }

    //a new mail needs its recipient before it sends
    [Fact]
    public void ANewMailNeedsARecipient()
    {
        var (_, window) = NewWindow();
        ShowInbox(window);

        Click(Tool(window, "new"));
        Click(Tool(window, "send"));

        Assert.Equal("New Mail", window.FormTitleText);
        Assert.Empty(Sent);
    }

    [Fact]
    public void TheCancelOfAReplyGoesBackToThePost()
    {
        var (_, window) = NewWindow();
        window.ShowPost(0, isMail: true, Post(3));

        Click(Tool(window, "reply"));
        Click(Tool(window, "cancel"));

        Assert.True(window.ShowsPost);
        Assert.False(window.OriginalShown);
    }

    //the box of the list that shows is selected
    [Fact]
    public void TheBoxOfTheListIsSelected()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        window.ShowBoardIndex(Boards);
        window.ShowPostList(3, "Temuair", [Entry(1)], isMail: false, allowHighlight: false);
        window.BindRowsNow();

        Assert.Equal(["Temuair"], window.BoxRows.Where(row => row.IsSelected).Select(row => row.TextShown));
    }

    //a new size makes the list of the posts again, with its posts
    [Fact]
    public void ANewSizeKeepsThePostsInTheList()
    {
        var (_, window) = NewWindow();
        window.ShowPostList(3, "Temuair", [Entry(1), Entry(2)], isMail: false, allowHighlight: false);

        window.SetBounds(new Microsoft.Xna.Framework.Rectangle(0, 0, 500, 250));
        window.Posts.BindRowsNow();

        //an empty row binds no text
        Assert.Equal(2, window.Posts.Rows.Cast<UIPanel>().Count(row => row.Children.OfType<UILabel>().Any(label => label.Text.Length > 0)));
    }

    //a delete of the post that shows goes back to the list, without the post
    [Fact]
    public void ADeleteOfThePostThatShowsGoesBackToTheList()
    {
        var (_, window) = NewWindow();
        ShowInbox(window);
        window.ShowPost(0, isMail: true, Post(3));

        window.RemovePost(0, 3);

        Assert.True(window.ShowsList);
        Assert.Equal([2, 1], window.Posts.Entries.Select(post => (int)post.PostId));
    }

    //a closed window lists nothing, so a late page is dropped; the next open starts on the Inbox again
    [Fact]
    public void AClosedWindowListsNothingAndOpensOnTheInboxAgain()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        window.ShowBoardIndex(Boards);
        window.ShowPostList(3, "Temuair", [Entry(1)], isMail: false, allowHighlight: false);
        Assert.True(window.IsListing(3));

        hud.Windows.Close(HudWindows.Mail);
        Sent.Clear();

        Assert.False(window.IsListing(3));
        Assert.Null(window.SelectedBoardId);

        hud.Windows.Open(HudWindows.Mail);
        window.ShowBoardIndex(Boards);

        Assert.Equal(["list", "board 0"], Sent);
    }

    //after a reopen the last list still showed, with D enabled, but the box was the Inbox's: D deleted Inbox mail
    [Fact]
    public void AfterAReopenTheOldListHasNoActionsUntilItsListComes()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        window.ShowBoardIndex(Boards);
        window.ShowPostList(3, "Temuair", [Entry(7, author: PLAYER)], isMail: false, allowHighlight: true);
        window.Posts.MoveSelection(1);
        Assert.True(Tool(window, "delete").Enabled);

        hud.Windows.Close(HudWindows.Mail);
        hud.Windows.Open(HudWindows.Mail);

        Assert.False(Tool(window, "delete").Enabled);
        Assert.False(Tool(window, "reply").Enabled);
        Assert.False(Tool(window, "highlight").Enabled);
    }

    //a delete confirmed after the list of another board came removed that board's post with the same number
    [Fact]
    public void AConfirmedDeleteChangesOnlyItsOwnBoard()
    {
        var (_, window) = NewWindow();
        window.ShowPostList(5, "Trade", [Entry(1), Entry(3)], isMail: false, allowHighlight: true);

        window.RemovePost(3, 3);
        window.ToggleHighlight(3, 1);

        Assert.Equal([1, 3], window.Posts.Entries.Select(post => (int)post.PostId).Order());
        Assert.All(window.Posts.Entries, post => Assert.False(post.IsHighlighted));

        window.RemovePost(5, 3);
        Assert.Equal([1], window.Posts.Entries.Select(post => (int)post.PostId));
    }

    //the post list has rows in its panel: the date, the author and the subject, from the left, with no post id
    [Fact]
    public void ThePostRowsShowTheDateTheAuthorAndTheSubject()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        window.ShowPostList(3, "Temuair", [Entry(7, subject: "Trade")], isMail: false, allowHighlight: false);
        window.Posts.BindRowsNow();

        Assert.True(window.Posts.VisibleRows > 10);

        var row = (UIPanel)window.Posts.Rows.First(row => row.Visible);
        var texts = row.Children.OfType<UILabel>().Where(label => label.Visible).OrderBy(label => label.X).Select(label => label.Text);

        Assert.Equal(["3/9", "Kedian", "Trade"], texts);
    }

    //a post that the server sends with no request opens the window on the post
    [Fact]
    public void APostFromTheServerOpensTheWindow()
    {
        var (hud, window) = NewWindow();

        window.ShowPost(3, isMail: false, Post(9));

        Assert.True(hud.Windows.PanelFor(HudWindows.Mail).Visible);
        Assert.True(window.ShowsPost);
    }

    //the player closed the window before the board list came: the list is dropped, and the window stays closed
    [Fact]
    public void ABoardListAfterTheCloseIsDropped()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Toggle(HudWindows.Mail);
        hud.Windows.Toggle(HudWindows.Mail);
        Sent.Clear();

        Assert.False(window.ShowBoardIndex(Boards));
        Assert.False(hud.Windows.PanelFor(HudWindows.Mail).Visible);
        Assert.Empty(Sent);
    }

    //a reply that R asked for does not open later: another box or post first clears it
    [Fact]
    public void AReplyThatWasNotAnsweredDoesNotOpenLater()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        window.ShowBoardIndex(Boards);
        ShowInbox(window);

        Click(Tool(window, "reply"));
        window.ShowPostList(3, "Temuair", [Entry(3)], isMail: false, allowHighlight: false);
        window.ShowPost(3, isMail: false, Post(3));

        Assert.True(window.ShowsPost);
    }

    //the Mail button shows the unread mail of the attributes
    [Fact]
    public void TheMailButtonShowsTheUnreadMail()
    {
        var (hud, _) = NewWindow();
        var attrs = new PlayerAttributes();
        var button = hud.FindChild<IconButton>("mail")!;

        attrs.Update(new AttributesPacket { UnreadMail = true });
        hud.ShowAttributes(attrs);
        Assert.True(button.IsMarked);
        Assert.Equal(Microsoft.Xna.Framework.Color.Yellow, button.DrawnBorderColor);

        attrs.Update(new AttributesPacket { UnreadMail = false });
        hud.ShowAttributes(attrs);
        Assert.False(button.IsMarked);
        Assert.NotEqual(Microsoft.Xna.Framework.Color.Yellow, button.DrawnBorderColor);
    }

    //a reply's original takes its height from the toolbar's row, then the divider, the bar and the form; with no original
    //the bar is the toolbar and the form takes the body
    [Fact]
    public void TheOriginalTakesItsHeightOverTheForm()
    {
        var layout = MainHudLayout.MailIn(614, 300);
        var (toolbar, body) = (layout.Toolbar, layout.Body);

        var reply = MainHudLayout.MailReplyIn(layout, showsOriginal: true);

        Assert.Equal(toolbar with { Height = MainHudLayout.MAIL_ORIGINAL_HEIGHT }, reply.Original);
        Assert.Equal(new Microsoft.Xna.Framework.Rectangle(toolbar.X, reply.Original.Bottom + 4, toolbar.Width, 1), reply.Divider);
        Assert.Equal(toolbar with { Y = reply.Divider.Bottom + 4 }, reply.Bar);
        Assert.Equal(new Microsoft.Xna.Framework.Rectangle(body.X, reply.Bar.Bottom + 4, body.Width, body.Bottom - reply.Bar.Bottom - 4), reply.Form);

        var alone = MainHudLayout.MailReplyIn(layout, showsOriginal: false);

        Assert.Equal(toolbar, alone.Bar);
        Assert.Equal(body, alone.Form);
        Assert.Equal(Microsoft.Xna.Framework.Rectangle.Empty, alone.Divider);
    }

    //the content lies in the panel's content, and every child is named
    [Fact]
    public void TheWindowLaysOutInItsPanel()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        var content = hud.Windows.PanelFor(HudWindows.Mail).ContentBounds;

        Assert.Equal(content.Size, new Microsoft.Xna.Framework.Point(window.Width, window.Height));

        foreach (var child in window.Children.Where(child => child.Visible))
            Assert.True(child.X + child.Width <= window.Width && child.Y + child.Height <= window.Height, $"{child.Name} ends outside the window");
    }

    //a new size changes the box list in place, with the rows that fit the new height
    [Fact]
    public void TheBoxListFollowsANewSize()
    {
        var (_, window) = NewWindow();
        var size = window.Bounds;
        var list = window.FindChild<UIElement>("boxes")!;
        var height = list.Height;

        window.SetBounds(size with { Height = size.Height + 100 });

        Assert.Same(list, window.FindChild<UIElement>("boxes"));
        Assert.Equal(height + 100, list.Height);
    }

    //a server with no boards sends an empty board list; the window still goes to the Inbox
    [Fact]
    public void AnEmptyBoardListStillOpensTheInbox()
    {
        var (hud, window) = NewWindow();

        Click(hud.FindChild<IconButton>("mail")!);
        Assert.True(window.ShowBoardIndex([]));

        Assert.Equal(["list", "board 0"], Sent);
    }

    //before the first list of the open, no box is known: < > and + name no box, so they are disabled
    [Fact]
    public void TheListToolsWaitForTheFirstList()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);

        Assert.False(Tool(window, "previous").Enabled);
        Assert.False(Tool(window, "next").Enabled);
        Assert.False(Tool(window, "new").Enabled);

        window.ShowBoardIndex(Boards);
        window.ShowPostList(0, "Mail", [], isMail: true, allowHighlight: false);

        Assert.True(Tool(window, "previous").Enabled);
        Assert.True(Tool(window, "next").Enabled);
        Assert.True(Tool(window, "new").Enabled);
    }

    //a post that the server sends with no list still has > and +
    [Fact]
    public void APostWithNoListHasItsTools()
    {
        var (_, window) = NewWindow();

        window.ShowPost(0, isMail: true, Post(3));

        Assert.True(Tool(window, "next").Enabled);
        Assert.True(Tool(window, "new").Enabled);
    }

    //the boards modal of a classic HUD stays closed with no boards, so the host opens no board session
    [Fact]
    public void TheBoardsModalShowsNoEmptyBoardList()
    {
        var modal = new BoardsModalControl();
        Owned.Add(modal);

        Assert.False(modal.ShowBoardIndex([]));
        Assert.False(modal.Visible);
    }

    //a close of the window kept no form: a mail that was not sent was lost
    [Fact]
    public void AnUnsentMailComesBackWhenTheInboxShowsAgain()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        window.ShowBoardIndex(Boards);
        ShowInbox(window);
        Click(Tool(window, "new"));
        window.Form.FindChild<UITextBox>("Party")!.Text = "Kedian";
        window.Form.FindChild<UITextBox>("Subject")!.Text = "Plans";
        window.Form.FindChild<UITextBox>("Body")!.Text = "Go north.";

        hud.Windows.Close(HudWindows.Mail);
        hud.Windows.Open(HudWindows.Mail);
        window.ShowBoardIndex(Boards);
        Assert.False(window.ShowsForm);

        window.ShowPostList(0, "Mail", [Entry(1)], isMail: true, allowHighlight: false);

        Assert.True(window.ShowsForm);
        Assert.Equal("Kedian", window.Form.Recipient);
        Assert.Equal("Plans", window.Form.Subject);
        Assert.Equal("Go north.", window.Form.Body);

        //D discards it
        Click(Tool(window, "discard"));
        hud.Windows.Close(HudWindows.Mail);
        hud.Windows.Open(HudWindows.Mail);
        window.ShowPostList(0, "Mail", [Entry(1)], isMail: true, allowHighlight: false);

        Assert.True(window.ShowsList);
    }

    //a reply keeps its original, and a board post comes back on its own board only
    [Fact]
    public void AnUnsentPostComesBackOnItsBoardWithItsOriginal()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        window.ShowPostList(3, "Temuair", [Entry(7)], isMail: false, allowHighlight: false);
        window.ShowPost(3, isMail: false, Post(7, subject: "Trade"));
        Click(Tool(window, "reply"));
        window.Form.FindChild<UITextBox>("Body")!.Text = "Yes.";

        hud.Windows.Close(HudWindows.Mail);
        hud.Windows.Open(HudWindows.Mail);
        window.ShowPostList(0, "Mail", [Entry(1)], isMail: true, allowHighlight: false);
        Assert.True(window.ShowsList);

        window.ShowPostList(3, "Temuair", [Entry(7)], isMail: false, allowHighlight: false);

        Assert.True(window.ShowsForm);
        Assert.True(window.OriginalShown);
        Assert.Equal("Reply", window.FormTitleText);
        Assert.Equal("Re: Trade", window.Form.Subject);
        Assert.Equal("Yes.", window.Form.Body);
    }

    //a second close dropped the form: the first open showed the Inbox, and the form waited for its box
    [Fact]
    public void ASecondCloseKeepsTheForm()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        window.ShowPostList(3, "Temuair", [Entry(7)], isMail: false, allowHighlight: false);
        Click(Tool(window, "new"));
        window.Form.FindChild<UITextBox>("Subject")!.Text = "Plans";

        hud.Windows.Close(HudWindows.Mail);
        hud.Windows.Open(HudWindows.Mail);
        ShowInbox(window);
        hud.Windows.Close(HudWindows.Mail);
        Assert.True(window.HasUnsentForm);

        hud.Windows.Open(HudWindows.Mail);
        window.ShowPostList(3, "Temuair", [Entry(7)], isMail: false, allowHighlight: false);

        Assert.True(window.ShowsForm);
        Assert.Equal("Plans", window.Form.Subject);
    }

    //a click on another box, F7 or a signpost replaced a form that was being written; the box row marks the form
    [Fact]
    public void AListOfAnotherBoxKeepsTheForm()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        window.ShowBoardIndex([(0, "Mail"), (3, "Temuair"), (4, "Medenia")]);
        window.ShowPostList(3, "Temuair", [Entry(7)], isMail: false, allowHighlight: false);
        Click(Tool(window, "new"));
        window.Form.FindChild<UITextBox>("Body")!.Text = "Go north.";

        window.ShowPostList(4, "Medenia", [Entry(2)], isMail: false, allowHighlight: false);
        Assert.True(window.ShowsList);
        Assert.Equal(1, window.DraftsFor(window.BoxesShownNow.Single(box => box.BoardId == 3)));

        window.ShowPostList(3, "Temuair", [Entry(7)], isMail: false, allowHighlight: false);

        Assert.True(window.ShowsForm);
        Assert.Equal("Go north.", window.Form.Body);
    }

    //a reply whose subject alone changed was not kept
    [Fact]
    public void AReplyWithItsSubjectChangedIsKept()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        ShowInbox(window);
        window.ShowPost(0, isMail: true, Post(3, subject: "Trade"));
        Click(Tool(window, "reply"));
        Assert.False(window.HasUnsentForm);

        window.Form.FindChild<UITextBox>("Subject")!.Text = "Re: Trade at noon";

        Assert.True(window.HasUnsentForm);
    }

    //a long Diary mail lost its "cut" title after a close and an open
    [Fact]
    public void AKeptDiaryMailKeepsItsCutTitle()
    {
        var (hud, window) = NewWindow();
        window.OpenWithDraft("Journal", new string('a', PostComposePane.BODY_MAX_LENGTH + 5));
        hud.Windows.Open(HudWindows.Mail);
        ShowInbox(window);
        window.Form.FindChild<UITextBox>("Party")!.Text = "Kedian";

        hud.Windows.Close(HudWindows.Mail);
        hud.Windows.Open(HudWindows.Mail);
        ShowInbox(window);

        Assert.True(window.ShowsForm);
        Assert.Equal(MailWindowControl.CUT_MAIL_TITLE, window.FormTitleText);
    }

    //a form for board 3 opened on board 3 of another server after a world transfer
    [Fact]
    public void AKeptFormOpensOnlyOnItsServer()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        window.ShowPostList(3, "Temuair", [Entry(7)], isMail: false, allowHighlight: false);
        Click(Tool(window, "new"));
        window.Form.FindChild<UITextBox>("Body")!.Text = "Go north.";
        hud.Windows.Close(HudWindows.Mail);

        WorldServer = MEDENIA_SERVER;
        hud.Windows.Open(HudWindows.Mail);
        window.ShowPostList(3, "Mythology", [Entry(1)], isMail: false, allowHighlight: false);
        Assert.True(window.ShowsList);
        hud.Windows.Close(HudWindows.Mail);

        WorldServer = TEMUAIR_SERVER;
        hud.Windows.Open(HudWindows.Mail);
        window.ShowPostList(3, "Temuair", [Entry(7)], isMail: false, allowHighlight: false);

        Assert.True(window.ShowsForm);
        Assert.Equal("Go north.", window.Form.Body);
    }

    //the list after a send replaced a new form that the player wrote while the send waited
    [Fact]
    public void ANewFormWrittenWhileASendWaitsIsKept()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        ShowInbox(window);
        Click(Tool(window, "new"));
        window.Form.FindChild<UITextBox>("Party")!.Text = "Kedian";
        Click(Tool(window, "send"));
        window.SendStarted();

        ShowInbox(window, selectFirst: false);
        Click(Tool(window, "new"));
        window.Form.FindChild<UITextBox>("Party")!.Text = "Sabrael";
        window.Form.FindChild<UITextBox>("Body")!.Text = "A second mail.";

        //a list of another box comes before the answer: the new form waits for its box
        window.ShowPostList(3, "Temuair", [Entry(7)], isMail: false, allowHighlight: false);

        Assert.False(window.SendAnswered(accepted: true));
        Assert.False(window.IsSending);

        ShowInbox(window, selectFirst: false);

        Assert.True(window.ShowsForm);
        Assert.Equal("A second mail.", window.Form.Body);
    }

    //a post of another world server does not open here, but the exit drops it too, so the exit asks
    [Fact]
    public void APostOfAnotherWorldServerIsAnUnsentForm()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        window.ShowPostList(3, "Temuair", [Entry(7)], isMail: false, allowHighlight: false);
        Click(Tool(window, "new"));
        window.Form.FindChild<UITextBox>("Body")!.Text = "Go north.";
        hud.Windows.Close(HudWindows.Mail);

        WorldServer = MEDENIA_SERVER;

        Assert.True(window.HasUnsentForm);
    }

    //a form with no text, and a form whose send waits for its answer, are not kept: a sent mail does not come back
    [Fact]
    public void AnEmptyFormAndASentFormAreNotKept()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        ShowInbox(window);
        Click(Tool(window, "new"));

        hud.Windows.Close(HudWindows.Mail);
        hud.Windows.Open(HudWindows.Mail);
        window.ShowPostList(0, "Mail", [Entry(1)], isMail: true, allowHighlight: false);
        Assert.True(window.ShowsList);

        Click(Tool(window, "new"));
        window.Form.FindChild<UITextBox>("Party")!.Text = "Kedian";
        Click(Tool(window, "send"));
        window.SendStarted();

        //the close ends the wait, so Send works at the next open, and an answer that does not come does not make each
        //exit ask; the acceptance that comes ends the send, and the mail does not come back
        hud.Windows.Close(HudWindows.Mail);
        Assert.False(window.IsSending);
        Assert.False(window.HasUnsentForm);
        window.SendAnswered(accepted: true);
        Assert.False(window.IsSending);
        Assert.False(window.HasUnsentForm);
        hud.Windows.Open(HudWindows.Mail);
        window.ShowPostList(0, "Mail", [Entry(1)], isMail: true, allowHighlight: false);

        Assert.True(window.ShowsList);
    }

    //a mail that the server refused after the window closed was lost
    [Fact]
    public void AMailRefusedAfterTheCloseOpensAgain()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        ShowInbox(window);
        Click(Tool(window, "new"));
        window.Form.FindChild<UITextBox>("Party")!.Text = "Kedian";
        window.Form.FindChild<UITextBox>("Body")!.Text = "Meet me at the docks.";
        Click(Tool(window, "send"));
        window.SendStarted();

        hud.Windows.Close(HudWindows.Mail);
        window.SendAnswered(accepted: false);
        Assert.False(window.IsSending);
        Assert.True(window.HasUnsentForm);

        hud.Windows.Open(HudWindows.Mail);
        window.ShowPostList(0, "Mail", [Entry(1)], isMail: true, allowHighlight: false);

        Assert.True(window.ShowsForm);
        Assert.Equal("Meet me at the docks.", window.Form.Body);
    }

    //Send worked again between the acceptance and the list, so a second click sent the mail again
    [Fact]
    public void AnAcceptedSendEndsWhenTheListShows()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        ShowInbox(window);
        Click(Tool(window, "new"));
        window.Form.FindChild<UITextBox>("Party")!.Text = "Kedian";
        Click(Tool(window, "send"));
        window.SendStarted();

        window.SendAnswered(accepted: true);
        Assert.True(window.IsSending);
        Assert.False(Tool(window, "send").Enabled);

        window.ShowPostList(0, "Mail", [Entry(1)], isMail: true, allowHighlight: false);
        Assert.False(window.IsSending);
        Assert.True(window.ShowsList);
    }

    //two clicks on Send sent two mails: Send waits for the server's answer
    [Fact]
    public void SendWaitsForTheAnswerOfTheServer()
    {
        var (_, window) = NewWindow();
        ShowInbox(window);
        window.ShowPost(0, isMail: true, Post(3, subject: "Trade"));
        Click(Tool(window, "reply"));

        Click(Tool(window, "send"));
        window.SendStarted();
        Click(Tool(window, "send"));

        Assert.Single(Sent);
        Assert.False(Tool(window, "send").Enabled);
        Assert.True(window.ShowsForm);

        //a refusal: the form stays, and Send works again
        window.SendAnswered(accepted: false);

        Assert.True(Tool(window, "send").Enabled);
        Assert.True(window.ShowsForm);
        Assert.Equal("Re: Trade", window.Form.Subject);
    }

    [Fact]
    public void TheBoardsModalSendWaitsForTheAnswerOfTheServer()
    {
        var modal = new BoardsModalControl();
        Owned.Add(modal);

        modal.Visible = true;
        modal.SendStarted();
        Assert.True(modal.IsSending);

        //an acceptance waits for the list while the modal shows; a refusal ends the send
        modal.SendAnswered(accepted: true);
        Assert.True(modal.IsSending);
        modal.SendAnswered(accepted: false);
        Assert.False(modal.IsSending);

        modal.SendStarted();
        modal.Hide();
        Assert.False(modal.IsSending);

        //a modal that opened again after the close does not wait for the list of the send
        modal.Visible = true;
        Assert.False(modal.SendAnswered(accepted: true));
    }

    //Hybrasyl sends its sent mail as board 65534: the Outbox opens it, and F7 opens the first public board
    [Fact]
    public void TheOutboxOpensTheSentMailOfTheServer()
    {
        List<(ushort, string)> boards = [(0, "Mail"), (MailWindowControl.SENT_MAIL_BOARD_ID, "Sent Messages"), (3, "Temuair")];
        var (hud, window) = NewWindow();

        window.OpenOn(MailOpenTarget.FirstBoard);
        hud.Windows.Open(HudWindows.Mail);
        window.ShowBoardIndex(boards);
        window.BindRowsNow();

        Assert.Equal(["list", "board 3"], Sent);
        Assert.Equal(["Inbox", "Outbox", "Temuair"], window.BoxesShownNow.Select(box => box.Name));

        var outbox = window.BoxRows.OrderBy(row => row.Y).ElementAt(1);
        Assert.False(outbox.IsDimmed);

        Sent.Clear();
        Click(outbox);
        Assert.Equal([$"board {MailWindowControl.SENT_MAIL_BOARD_ID}"], Sent);

        window.ShowPostList(MailWindowControl.SENT_MAIL_BOARD_ID, "Sent Messages", [Entry(1)], isMail: true, allowHighlight: false);
        window.BindRowsNow();

        Assert.Equal(["Outbox"], window.BoxRows.Where(row => row.IsSelected).Select(row => row.TextShown));
    }

    //the form of the last mail kept its selection, so the first key of a Diary draft replaced its start
    [Fact]
    public void ANewFormHasNoSelectionOfTheLastForm()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        ShowInbox(window);
        Click(Tool(window, "new"));
        var body = window.Form.FindChild<UITextBox>("Body")!;
        body.Text = "old mail";
        body.SelectAll();
        Click(Tool(window, "discard"));

        window.OpenWithDraft("Plans", "ABCDE");
        window.ShowPostList(0, "Mail", [Entry(1)], isMail: true, allowHighlight: false);

        Assert.Equal("ABCDE", body.Text);
        Assert.False(body.HasSelection);
    }

    //Hybrasyl sends the sent mail as a board: the Outbox is mail, with D and with no New, Reply or H, which the server
    //refuses there
    [Fact]
    public void TheOutboxIsMailWithNoNewOrReply()
    {
        var (hud, window) = NewWindow();
        GameMaster = true;
        hud.Windows.Open(HudWindows.Mail);
        window.ShowPostList(MailWindowControl.SENT_MAIL_BOARD_ID, "Sent Messages", [Entry(1, author: "Other")], isMail: false, allowHighlight: true);
        window.Posts.MoveSelection(1);

        Assert.Equal(["previous", "next", "delete"], ToolNames(window));

        window.ShowPost(MailWindowControl.SENT_MAIL_BOARD_ID, isMail: false, Post(1, author: "Other"));

        Assert.Equal(["up", "previous", "next", "delete"], ToolNames(window));
    }

    //a kept new mail came back with its recipient read-only, so a wrong name could not be changed
    [Fact]
    public void AKeptNewMailKeepsAnEditableRecipient()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        ShowInbox(window);
        Click(Tool(window, "new"));
        window.Form.FindChild<UITextBox>("Party")!.Text = "Bobb";

        hud.Windows.Close(HudWindows.Mail);
        hud.Windows.Open(HudWindows.Mail);
        window.ShowPostList(0, "Mail", [Entry(1)], isMail: true, allowHighlight: false);

        var party = window.Form.FindChild<UITextBox>("Party")!;
        Assert.Equal("Bobb", party.Text);
        Assert.False(party.IsReadOnly);
    }

    //the M of the Diary replaced a form that was not sent: a kept form, or the form that shows
    [Fact]
    public void TheMOfTheDiaryDoesNotReplaceAnUnsentForm()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        ShowInbox(window);
        Click(Tool(window, "new"));
        window.Form.FindChild<UITextBox>("Body")!.Text = "Mine.";

        Assert.False(window.OpenWithDraft("Note", "From the Diary."));
        Assert.True(window.ShowsForm);
        Assert.Equal("Mine.", window.Form.Body);

        hud.Windows.Close(HudWindows.Mail);
        Assert.False(window.OpenWithDraft("Note", "From the Diary."));

        hud.Windows.Open(HudWindows.Mail);
        window.ShowPostList(0, "Mail", [Entry(1)], isMail: true, allowHighlight: false);
        Assert.Equal("Mine.", window.Form.Body);

        //X keeps the mail, so the Diary still cannot replace it; D discards it
        Click(Tool(window, "cancel"));
        Assert.False(window.OpenWithDraft("Note", "From the Diary."));
        window.ShowPostList(0, "Mail", [Entry(1)], isMail: true, allowHighlight: false);
        Click(Tool(window, "discard"));
        Assert.True(window.OpenWithDraft("Note", "From the Diary."));
    }

    //while a letter waited, the Inbox could not be read: the letter covered the list, and X dropped it with no question
    [Fact]
    public void XKeepsTheFormAndShowsTheList()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        window.ShowBoardIndex(Boards);
        ShowInbox(window);
        Click(Tool(window, "new"));
        window.Form.FindChild<UITextBox>("Body")!.Text = "Go north.";

        Click(Tool(window, "cancel"));
        window.BindRowsNow();

        Assert.True(window.ShowsList);
        Assert.True(window.HasUnsentForm);
        Assert.Contains("Inbox (draft)", window.BoxRows.Select(row => row.TextShown));

        //the post opens over the list, and the next list of the box opens the letter again
        window.ShowPost(0, isMail: true, Post(1));
        Assert.True(window.ShowsPost);
        window.ShowPostList(0, "Mail", [Entry(1)], isMail: true, allowHighlight: false);
        Assert.True(window.ShowsForm);
        Assert.Equal("Go north.", window.Form.Body);

        Click(Tool(window, "discard"));
        Assert.True(window.ShowsList);
        Assert.False(window.HasUnsentForm);
    }

    //a second letter took the place of the first, which waited for the same box
    [Fact]
    public void ABoxKeepsEachFormThatWaits()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        window.ShowBoardIndex(Boards);
        ShowInbox(window);
        Click(Tool(window, "new"));
        window.Form.FindChild<UITextBox>("Body")!.Text = "First.";

        //a post that the player asked for before the form came: the form waits
        window.ShowPost(0, isMail: true, Post(1));
        Click(Tool(window, "reply"));
        window.Form.FindChild<UITextBox>("Body")!.Text = "Second.";
        hud.Windows.Close(HudWindows.Mail);

        hud.Windows.Open(HudWindows.Mail);
        window.ShowBoardIndex(Boards);
        window.BindRowsNow();
        Assert.Contains("Inbox (2 drafts)", window.BoxRows.Select(row => row.TextShown));

        window.ShowPostList(0, "Mail", [Entry(1)], isMail: true, allowHighlight: false);
        Assert.Equal("First.", window.Form.Body);

        Click(Tool(window, "discard"));
        window.ShowPostList(0, "Mail", [Entry(1)], isMail: true, allowHighlight: false);
        Assert.Equal("Second.", window.Form.Body);
    }

    //the form kept when a post arrives opens again with its own box only
    [Fact]
    public void APostThatArrivesKeepsTheFormForItsBox()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        window.ShowPostList(3, "Temuair", [Entry(7)], isMail: false, allowHighlight: false);
        Click(Tool(window, "new"));
        window.Form.FindChild<UITextBox>("Body")!.Text = "Go north.";

        window.ShowPost(3, isMail: false, Post(7));
        Assert.True(window.ShowsPost);
        Assert.True(window.HasUnsentForm);

        window.ShowPostList(4, "Medenia", [Entry(2)], isMail: false, allowHighlight: false);
        Assert.True(window.ShowsList);

        window.ShowPostList(3, "Temuair", [Entry(7)], isMail: false, allowHighlight: false);
        Assert.True(window.ShowsForm);
        Assert.Equal("Go north.", window.Form.Body);
    }

    //an answer that did not come kept Send off, also after a close
    [Fact]
    public void XEndsTheWaitForAnAnswerThatDoesNotCome()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        ShowInbox(window);
        Click(Tool(window, "new"));
        window.Form.FindChild<UITextBox>("Party")!.Text = "Kedian";
        Click(Tool(window, "send"));
        window.SendStarted();
        Assert.False(Tool(window, "discard").Enabled);

        //while the send waits, the mail is not sent, also when a list of another box takes the form's place: the exit
        //asks, and the Diary's M does not replace it
        window.ShowPostList(3, "Temuair", [Entry(7)], isMail: false, allowHighlight: false);
        Assert.True(window.IsSending);
        Assert.True(window.HasUnsentForm);
        Assert.False(window.OpenWithDraft("Note", "From the Diary."));

        //X ends the wait: an answer that does not come does not hold the exit or the M
        ShowInbox(window, selectFirst: false);
        Click(Tool(window, "new"));
        Click(Tool(window, "cancel"));
        Assert.False(window.IsSending);
        Assert.True(window.ShowsList);
        Assert.False(window.HasUnsentForm);

        //a second mail sends; the late refusal of the first keeps the first, and Send stays off for the second
        Click(Tool(window, "new"));
        window.Form.FindChild<UITextBox>("Party")!.Text = "Sabrael";
        Click(Tool(window, "send"));
        window.SendStarted();

        Assert.False(window.SendAnswered(accepted: false));
        Assert.True(window.IsSending);
        Assert.True(window.ShowsForm);
        Assert.Equal("Sabrael", window.Form.Recipient);

        Assert.True(window.SendAnswered(accepted: true));
        window.ShowPostList(0, "Mail", [Entry(1)], isMail: true, allowHighlight: false);

        Assert.False(window.IsSending);
        Assert.True(window.ShowsForm);
        Assert.Equal("Kedian", window.Form.Recipient);
    }

    //a mail goes to its recipient from each world server, so it opens on the next one
    [Fact]
    public void AMailOpensOnEachWorldServer()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        ShowInbox(window);
        Click(Tool(window, "new"));
        window.Form.FindChild<UITextBox>("Party")!.Text = "Kedian";
        hud.Windows.Close(HudWindows.Mail);

        WorldServer = MEDENIA_SERVER;
        hud.Windows.Open(HudWindows.Mail);
        window.ShowPostList(0, "Mail", [Entry(1)], isMail: true, allowHighlight: false);

        Assert.True(window.ShowsForm);
        Assert.Equal("Kedian", window.Form.Recipient);
    }

    [Theory]
    [InlineData(0, "Inbox")]
    [InlineData(1, "Inbox (draft)")]
    [InlineData(3, "Inbox (3 drafts)")]
    public void ABoxRowCountsItsDrafts(int drafts, string expected)
        => Assert.Equal(expected, MailWindowControl.BoxLabel("Inbox", drafts));

    //the world screen's exit: a form that is not sent makes the exit wait for OK
    [Fact]
    public void AnUnsentFormMakesTheExitWaitForOk()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        ShowInbox(window);
        var flow = new ExitFlow();
        using var report = ReportWindowTests.NewWindow();

        Assert.True(WorldScreen.BeginsExit(flow, closeClient: false, window, report));
        Assert.False(flow.WaitsForOk);
        flow.Cancel();

        Click(Tool(window, "new"));
        window.Form.FindChild<UITextBox>("Body")!.Text = "Go north.";
        hud.Windows.Close(HudWindows.Mail);

        Assert.True(WorldScreen.BeginsExit(flow, closeClient: false, window, report));
        Assert.True(flow.WaitsForOk);
    }

    //the world screen's redirect: the requests end, the window closes, and a board send that waited is kept for its
    //world server: the next server's board 3 is another board, and the post opens again back on its own server
    [Fact]
    public void ATransferEndsTheBoardRequestsAndKeepsThePostForItsServer()
    {
        var (hud, window) = NewWindow();
        var board = new Board();
        var packets = new List<BoardSend>();
        var session = new BoardSession(board, () => window, () => false, packets.Add);
        session.Wire(window);
        hud.Windows.Open(HudWindows.Mail);

        window.ShowBoardIndex([(0, "Mail"), (3, "Temuair")]);
        ShowInbox(window);
        Click(Tool(window, "new"));
        window.Form.FindChild<UITextBox>("Party")!.Text = "Kedian";
        window.ShowPostList(3, "Temuair", [Entry(7)], isMail: false, allowHighlight: false);
        Click(Tool(window, "new"));
        window.Form.FindChild<UITextBox>("Body")!.Text = "Go north.";
        Click(Tool(window, "send"));
        Assert.True(window.IsSending);
        Assert.Contains(window.BoxesShownNow, box => box.BoardId == 3);

        WorldScreen.EndBoardsAtTransfer(session, board, () => hud.Windows.Close(HudWindows.Mail));

        Assert.Empty(session.WaitingRequests);
        Assert.False(window.IsOpen);
        Assert.False(window.IsSending);

        WorldServer = MEDENIA_SERVER;
        hud.Windows.Open(HudWindows.Mail);

        //review of #92: a click on a post or a board of the last server asked the next server for that number
        Assert.Empty(window.Posts.Entries);
        window.BindRowsNow();
        Assert.Equal(["Inbox (draft)", "Outbox"], window.BoxRows.OrderBy(row => row.Y).Select(row => row.TextShown));

        window.ShowPostList(3, "Mythology", [Entry(1)], isMail: false, allowHighlight: false);
        Assert.True(window.ShowsList);

        window.ShowPostList(0, "Mail", [Entry(1)], isMail: true, allowHighlight: false);
        Assert.True(window.ShowsForm);
        Assert.Equal("Kedian", window.Form.Recipient);
        hud.Windows.Close(HudWindows.Mail);

        WorldServer = TEMUAIR_SERVER;
        hud.Windows.Open(HudWindows.Mail);
        window.ShowPostList(3, "Temuair", [Entry(7)], isMail: false, allowHighlight: false);
        Assert.True(window.ShowsForm);
        Assert.Equal("Go north.", window.Form.Body);
    }

    //the answer of an older send ended the wait of a later send whose form no longer showed: the exit then dropped it
    [Fact]
    public void AnOlderAnswerDoesNotEndTheWaitOfALaterSend()
    {
        var (hud, window) = NewWindow();
        hud.Windows.Open(HudWindows.Mail);
        ShowInbox(window);
        Click(Tool(window, "new"));
        window.Form.FindChild<UITextBox>("Party")!.Text = "Kedian";
        Click(Tool(window, "send"));
        window.SendStarted();
        Click(Tool(window, "cancel"));

        Click(Tool(window, "new"));
        window.Form.FindChild<UITextBox>("Party")!.Text = "Sabrael";
        Click(Tool(window, "send"));
        window.SendStarted();
        window.ShowPostList(3, "Temuair", [Entry(7)], isMail: false, allowHighlight: false);

        Assert.False(window.SendAnswered(accepted: true));

        Assert.True(window.IsSending);
        Assert.True(window.HasUnsentForm);
    }

    //a reply that the post opened over the sent form counted as the sent form: D was off, and the list after the
    //acceptance dropped the reply
    [Fact]
    public void AFormThatOpensOverTheSentFormIsNotTheSentForm()
    {
        var (_, window) = NewWindow();
        ShowInbox(window);
        Click(Tool(window, "reply"));
        Click(Tool(window, "new"));
        window.Form.FindChild<UITextBox>("Party")!.Text = "Kedian";
        Click(Tool(window, "send"));
        window.SendStarted();

        window.ShowPost(0, isMail: true, Post(3, subject: "Trade"));
        Assert.True(window.ShowsForm);
        Assert.True(Tool(window, "discard").Enabled);
        window.Form.FindChild<UITextBox>("Body")!.Text = "Yes.";

        window.SendAnswered(accepted: true);
        window.ShowPostList(0, "Mail", [Entry(1)], isMail: true, allowHighlight: false);

        Assert.True(window.ShowsForm);
        Assert.Equal("Yes.", window.Form.Body);
    }

    //a redirect that comes after the server closed the socket kept the post for no server
    [Fact]
    public void TheWorldServerStaysKnownAfterTheSocketCloses()
    {
        var known = WorldScreen.WorldServerOf(new System.Net.IPEndPoint(System.Net.IPAddress.Parse("203.0.113.5"), 2611), string.Empty);

        Assert.Equal("203.0.113.5:2611", known);
        Assert.Equal(known, WorldScreen.WorldServerOf(null, known));
    }
}
