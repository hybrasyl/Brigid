#region
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Controls.World.Popups.Boards;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Networking;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using DALib.Networking.Packets.Server;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-155 review: the board requests wait in a queue with their view, their board and their post, and each reply takes
///     the first request that it answers. The packets that the session sends and the calls that it makes on the views are read
///     back.
/// </summary>
public sealed class BoardSessionTests
{
    private readonly Board Board = new();
    private readonly FakeView Modal = new();
    private readonly FakeView Mail = new();
    private readonly List<BoardSend> Sent = [];
    private readonly List<string> Messages = [];
    private readonly BoardSession Session;
    private FakeView Shown;

    public BoardSessionTests()
    {
        Shown = Mail;
        Session = new BoardSession(Board, () => Shown, () => false, Sent.Add);
        Session.Message += Messages.Add;
        Session.Wire(Modal);
        Session.Wire(Mail);
    }

    private void PostArrives(short postId, bool isPublic)
    {
        Board.ShowPost(postId, "Kedian", 3, 9, "Hello", "The body.", false, isPublic);
        Session.OnPost();
    }

    private void ListArrives(ushort boardId, bool isPublic)
    {
        Board.ShowPostList(boardId, [], isPublic);
        Session.OnPostList();
    }

    //review of #92: the view of the HUD that does not show kept the lists of the last server too
    [Fact]
    public void ATransferMakesEachViewForgetItsLists()
    {
        Session.ForgetLists();

        Assert.Equal(["forget lists"], Modal.Calls);
        Assert.Equal(["forget lists"], Mail.Calls);
    }

    //a reply to a mail went to a public board: the post took the board of the last request, not of its own
    [Fact]
    public void APostShowsOnTheBoardOfItsRequest()
    {
        Mail.Board = 3;
        Mail.SelectPost(5);
        Mail.Board = 4;
        Mail.SelectPost(9);
        Mail.Board = MailWindowControl.SENT_MAIL_BOARD_ID;
        Mail.SelectPost(2);

        //the list of board 4 comes between the request and the post
        ListArrives(4, isPublic: true);
        PostArrives(5, isPublic: true);
        PostArrives(9, isPublic: true);
        PostArrives(2, isPublic: true);

        Assert.Equal(["list 4", "post 3/5 public", "post 4/9 public", $"post {MailWindowControl.SENT_MAIL_BOARD_ID}/2 public"], Mail.Calls);
    }

    //one post request got no answer, and from then on each post showed on the board of the post before it: R and Send
    //then posted on the wrong board. A reply takes the request that it answers, and the requests before it leave the queue
    [Fact]
    public void ALostPostReplyDoesNotMoveTheNextPosts()
    {
        Mail.Board = 3;
        Mail.SelectPost(5);
        Mail.Board = 4;
        Mail.SelectPost(9);
        PostArrives(9, isPublic: true);

        Mail.Board = 6;
        Mail.SelectPost(7);
        PostArrives(7, isPublic: true);

        Assert.Equal(["post 4/9 public", "post 6/7 public"], Mail.Calls);
        Assert.Empty(Session.WaitingRequests);
    }

    [Fact]
    public void ALostListReplyDoesNotMoveTheNextList()
    {
        Mail.SelectBoard(3);
        Mail.SelectBoard(4);
        ListArrives(4, isPublic: true);

        Assert.Equal(["list 4"], Mail.Calls);
        Assert.Empty(Session.WaitingRequests);
    }

    //a step asks for the post past the current one, and the server skips a deleted post, so the reply can be further on
    [Theory]
    [InlineData(true, 7, true)]
    [InlineData(true, 9, true)]
    [InlineData(true, 10, false)]
    [InlineData(false, 13, true)]
    [InlineData(false, 11, true)]
    [InlineData(false, 10, false)]
    public void AStepTakesAPostInItsDirection(bool forward, short arrives, bool answers)
    {
        var request = new BoardRequest(BoardRequestKind.Post, Mail, 3, BoardText.StepTarget(10, forward), true, forward ? BoardControls.NextPage : BoardControls.PreviousPage);

        Assert.Equal(answers, BoardSession.AnswersPost(request, new Board.PostData(arrives, "Kedian", 3, 9, "Hello", "The body.", 3, true)));
    }

    //a mail answers only a mail request, and a public post only a request of a public board
    [Theory]
    [InlineData(Board.MAIL_BOARD_ID, false, true)]
    [InlineData(Board.MAIL_BOARD_ID, true, false)]
    [InlineData((ushort)3, true, true)]
    [InlineData((ushort)3, false, false)]
    public void APostAnswersARequestOfItsKind(ushort boardId, bool isPublic, bool answers)
    {
        var request = new BoardRequest(BoardRequestKind.Post, Mail, boardId, 5, true, BoardControls.RequestPost);

        Assert.Equal(answers, BoardSession.AnswersPost(request, new Board.PostData(5, "Kedian", 3, 9, "Hello", "The body.", boardId, isPublic)));
    }

    //a mail is always on the mailbox: the packet's kind decides, whatever board the request named
    [Fact]
    public void AMailIsAlwaysOnTheMailbox()
    {
        Mail.Board = 3;
        Mail.SelectPost(5);

        PostArrives(5, isPublic: false);

        Assert.Equal([$"post {Board.MAIL_BOARD_ID}/5 mail"], Mail.Calls);
    }

    //a refused read took the answer of a send: the refusal freed Send, and the acceptance asked for no list
    [Fact]
    public void ARefusedReadDoesNotTakeTheAnswerOfASend()
    {
        Mail.Board = 3;
        Mail.Step(1, forward: true);
        Mail.Submit(null, "Hello", "The body.");

        Session.OnResult("There are no older messages.", false, BoardResponseType.EndResult);
        Assert.True(Mail.IsSending);

        Session.OnResult("The message was posted.", true, BoardResponseType.EndResult);

        Assert.Equal(["send started", "send accepted"], Mail.Calls);
        Assert.Equal(BoardRequestType.ViewBoard, Sent[^1].Type);
        Assert.Equal((ushort)3, Sent[^1].BoardId);
        Assert.Equal(["There are no older messages.", "The message was posted."], Messages);
    }

    //the list after a send went only after a success, and a refused send keeps the form
    [Fact]
    public void ARefusedSendAsksForNoList()
    {
        Mail.Board = 3;
        Mail.Submit(null, "Hello", "The body.");
        var sent = Sent.Count;

        Session.OnResult("You cannot post here.", false, BoardResponseType.EndResult);

        Assert.Equal(sent, Sent.Count);
        Assert.Equal(["send started", "send refused"], Mail.Calls);
        Assert.False(Mail.IsSending);
    }

    //an accepted send in a view that closed asks for no list, so the list does not open the view again
    [Fact]
    public void AnAcceptedSendInAClosedViewAsksForNoList()
    {
        Mail.Submit("Kedian", "Hello", "The body.");
        Mail.IsOpen = false;
        var sent = Sent.Count;

        Session.OnResult("The message was sent.", true, BoardResponseType.EndResult);

        Assert.Equal(sent, Sent.Count);
    }

    //a mark that has a plain form goes to the connection, which folds it; a letter that the wire cannot send stops the
    //send with a message
    [Fact]
    public void TheSendRefusesOnlyALetterThatTheWireCannotSend()
    {
        Mail.Submit("Kedian", "\u201CHi\u201D", "It\u2019s done \u2014 see you.");

        Assert.Equal(("Kedian", "\u201CHi\u201D", "It\u2019s done \u2014 see you."), (Sent[^1].To, Sent[^1].Subject, Sent[^1].Message));
        Assert.Equal(BoardRequestType.SendMail, Sent[^1].Type);

        Sent.Clear();
        Mail.Calls.Clear();
        Mail.Submit("Kedian", "10 \u20AC", "Hi \U0001F600");

        Assert.Empty(Sent);
        Assert.Empty(Mail.Calls);
        Assert.Equal(WireText.UnsendableMessage(["\u20AC", "\U0001F600"]), Messages[^1]);
    }

    //a delete waits for OK, and its result removes the post of the board that it named, also after a change of board
    [Fact]
    public void ADeleteGoesOnlyAfterOkAndRemovesThePostOfItsBoard()
    {
        Mail.Board = 3;
        Mail.Delete(7);
        Assert.Empty(Sent);

        Session.CancelDelete();
        Session.ConfirmDelete();
        Assert.Empty(Sent);

        Mail.Delete(7);
        Session.ConfirmDelete();
        Assert.Equal((BoardRequestType.Delete, (ushort)3, (short)7), (Sent[^1].Type, Sent[^1].BoardId, Sent[^1].PostId));

        Mail.Board = 4;
        Session.OnResult("The post was deleted.", true, BoardResponseType.DeleteResult);

        Assert.Equal(["remove 3/7"], Mail.Calls);
    }

    //a failed highlight changes nothing; a highlight result does not take the answer of a delete
    [Fact]
    public void AResultTakesTheRequestOfItsKind()
    {
        Mail.Board = 3;
        Mail.Delete(7);
        Session.ConfirmDelete();
        Mail.Highlight(8);

        Session.OnResult("Highlighted.", true, BoardResponseType.HighlightResult);
        Session.OnResult("You cannot delete that.", false, BoardResponseType.DeleteResult);

        Assert.Equal(["highlight 3/8"], Mail.Calls);
        Assert.Empty(Session.WaitingRequests);
    }

    //after a switch of HUD the reply goes to no view, so the other view does not open
    [Fact]
    public void AReplyToAViewThatDoesNotShowIsDropped()
    {
        Shown = Modal;
        Modal.SelectBoard(3);
        Shown = Mail;

        ListArrives(3, isPublic: true);

        Assert.Empty(Modal.Calls);
        Assert.Empty(Mail.Calls);
    }

    //a reply to a view that closed after the request does not open it again; a board that the server sends goes to the view
    //that shows
    [Fact]
    public void AReplyToAClosedViewIsDroppedAndAServerBoardShows()
    {
        Mail.SelectBoard(3);
        Mail.IsOpen = false;
        ListArrives(3, isPublic: true);
        Assert.Empty(Mail.Calls);

        ListArrives(4, isPublic: true);
        Assert.Equal(["list 4"], Mail.Calls);
    }

    //a world transfer: the next server answers none of the requests that wait, and an armed delete does not go
    [Fact]
    public void AResetForgetsTheRequestsThatWait()
    {
        Mail.SelectBoard(3);
        Mail.Delete(7);
        Session.Reset();

        Assert.Empty(Session.WaitingRequests);
        Session.ConfirmDelete();
        Assert.Single(Sent);
    }

    [Fact]
    public void TheQueueHasALimit()
    {
        for (var i = 0; i < BoardSession.MAX_WAITING + 5; i++)
            Mail.SelectBoard((ushort)i);

        Assert.Equal(BoardSession.MAX_WAITING, Session.WaitingRequests.Count);
        Assert.Equal((ushort)5, Session.WaitingRequests[0].BoardId);
    }

    //the limit removed a send that waited, so its answer was lost and Send stayed disabled
    [Fact]
    public void TheLimitKeepsASendThatWaits()
    {
        Mail.Board = 3;
        Mail.Submit(null, "Hello", "The body.");

        for (var i = 0; i < BoardSession.MAX_WAITING + 5; i++)
            Mail.SelectBoard((ushort)i);

        Assert.Equal(BoardRequestKind.Send, Session.WaitingRequests[0].Kind);
        Assert.Equal(BoardSession.MAX_WAITING, Session.WaitingRequests.Count);
    }

    //a world transfer while a send waited left Send disabled for the session: the send ends as refused, which keeps its form
    [Fact]
    public void AResetEndsASendThatWaits()
    {
        Mail.Submit(null, "Hello", "The body.");

        Session.Reset();

        Assert.Equal(["send started", "send refused"], Mail.Calls);
        Assert.False(Mail.IsSending);
    }

    //a list or a post request that the server did not answer took the acceptance of a later send
    [Fact]
    public void AnAcceptanceTakesTheSendAndDropsAnUnansweredViewRequest()
    {
        Mail.Board = 3;
        Mail.SelectPost(9);
        Mail.Submit(null, "Hello", "The body.");

        Session.OnResult("The message was posted.", true, BoardResponseType.EndResult);

        Assert.Equal(["send started", "send accepted"], Mail.Calls);
        Assert.Equal(BoardRequestKind.List, Assert.Single(Session.WaitingRequests).Kind);
    }

    //the list after a send replaced a new form that the player wrote while the send waited
    [Fact]
    public void AnAcceptedSendAsksForNoListWhenItsFormNoLongerShows()
    {
        Mail.Board = 3;
        Mail.Submit(null, "Hello", "The body.");
        Mail.ShowsSentForm = false;
        var sent = Sent.Count;

        Session.OnResult("The message was posted.", true, BoardResponseType.EndResult);

        Assert.Equal(sent, Sent.Count);
        Assert.False(Mail.IsSending);
    }

    private sealed class FakeView : IBoardView
    {
        public readonly List<string> Calls = [];
        public ushort Board { get; set; }

        public ushort BoardId => Board;
        public bool IsOpen { get; set; } = true;
        public bool IsSending { get; private set; }

        public void SendStarted()
        {
            IsSending = true;
            Calls.Add("send started");
        }

        public bool SendAnswered(bool accepted)
        {
            IsSending = accepted && IsOpen && ShowsSentForm;
            Calls.Add(accepted ? "send accepted" : "send refused");

            return IsSending;
        }

        //false when the player left the sent form before the answer
        public bool ShowsSentForm { get; set; } = true;

        public bool IsPagingFor(ushort boardId) => false;
        public bool IsListing(ushort boardId) => false;

        public bool ShowBoardIndex(List<(ushort BoardId, string Name)> boards)
        {
            Calls.Add("boards");

            return true;
        }

        public void ShowPostList(ushort boardId, string? boardName, List<MailEntry> posts, bool isMail, bool allowHighlight)
            => Calls.Add($"list {boardId}");

        public void AppendPosts(List<MailEntry> posts) => Calls.Add("append");
        public void CancelPaging() => Calls.Add("cancel paging");
        public void ForgetLists() => Calls.Add("forget lists");
        public void ShowPost(ushort boardId, bool isMail, BoardPost post) => Calls.Add($"post {boardId}/{post.PostId} {(isMail ? "mail" : "public")}");
        public void RemovePost(ushort boardId, short postId) => Calls.Add($"remove {boardId}/{postId}");
        public void ToggleHighlight(ushort boardId, short postId) => Calls.Add($"highlight {boardId}/{postId}");

        public void SelectBoard(ushort boardId) => BoardSelected?.Invoke(boardId);
        public void SelectPost(short postId) => PostSelected?.Invoke(postId);
        public void Step(short postId, bool forward) => StepRequested?.Invoke(postId, forward);
        public void Delete(short postId) => DeleteRequested?.Invoke(postId);
        public void Highlight(short postId) => HighlightRequested?.Invoke(postId);
        public void More(short lastPostId) => LoadMoreRequested?.Invoke(lastPostId);
        public void Submit(string? recipient, string subject, string body) => SubmitRequested?.Invoke(recipient, subject, body);

        public event ViewBoardHandler? BoardSelected;
        public event ViewPostHandler? PostSelected;
        public event StepPostHandler? StepRequested;
        public event DeletePostHandler? DeleteRequested;
        public event HighlightPostHandler? HighlightRequested;
        public event LoadMorePostsHandler? LoadMoreRequested;
        public event SubmitPostHandler? SubmitRequested;
    }

    //a post that fit no request left the post request, and a later refusal took it in place of the send that it answered
    [Fact]
    public void APostThatFitsNoRequestStillAnswersOne()
    {
        Mail.Board = 3;
        Mail.SelectPost(5);

        //a post of the mailbox does not fit a request of a public board
        PostArrives(5, isPublic: false);
        Assert.Empty(Session.WaitingRequests);

        Mail.Submit(null, "Plans", "Go north.");
        Session.OnResult("Refused.", success: false, BoardResponseType.EndResult);

        Assert.False(Mail.IsSending);
    }
}
