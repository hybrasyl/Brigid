#region
using Brigid.Models;
using Brigid.Networking;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using DALib.Networking.Packets.Server;
#endregion

namespace Brigid.Controls.World.Popups.Boards;

/// <summary>The kind of a board request, and so the kind of reply that answers it (BRIG-155).</summary>
internal enum BoardRequestKind
{
    BoardList,
    List,
    Post,
    Send,
    Delete,
    Highlight
}

/// <summary>
///     A board request that waits for its reply: the view that sent it, and the board, the post and the post step that it
///     named. A reply carries no board for a post or a result, so the request gives it.
/// </summary>
internal sealed record BoardRequest(BoardRequestKind Kind, IBoardView View, ushort BoardId, short PostId, bool AskedWhileOpen, BoardControls? Controls);

/// <summary>A board packet for the connection to send.</summary>
internal readonly record struct BoardSend(
    BoardRequestType Type,
    ushort BoardId = 0,
    short PostId = 0,
    short StartPostId = 0,
    BoardControls? Controls = null,
    string? To = null,
    string? Subject = null,
    string? Message = null);

/// <summary>
///     The board requests and their replies (BRIG-155). Each request waits in a queue with its view, its board and its post,
///     and a reply takes the first request of its kind that it answers: a list the request of its board, a post the request
///     of its kind (public or mail) and its post. The server answers in the order of the requests, so the list and post
///     requests before the match got no answer (the client drops a packet that it cannot read), and they leave the queue;
///     one lost reply does not put each later post on the board of the post before it. A post that fits no request still
///     answers one, so the oldest post request leaves, and the post is on the board of the last list. So a post shows on
///     the board that its request named, and a result changes the post that its request named, also when the player
///     selected another box before the reply. The kind of a post (public or mail) is the packet's.
///     <para>
///         A reply goes to the view that asked for it. After a switch of HUD that view does not show, so the reply is
///         dropped and the other view does not open. A reply to a view that was open at the request and closed before the
///         reply is dropped too, so the reply does not open it again. A reply that no request waits for (a board that the
///         server sends) goes to the view that shows.
///     </para>
///     <para>
///         A send disables the view's Send until the answer. An accepted send asks for the list of its board, if the view
///         is open, and that list ends the send; a refused send keeps the form. An end result answers the first view or
///         send request, so a view request that the server refuses ("There are no older messages.") does not take the
///         answer of a send that comes after it.
///     </para>
/// </summary>
internal sealed class BoardSession
{
    /// <summary>The most requests that wait: a server that does not answer some requests does not grow the queue.</summary>
    internal const int MAX_WAITING = 32;

    private readonly Board Board;
    private readonly Func<IBoardView> Shown;
    private readonly Func<bool> IsGameMaster;
    private readonly Action<BoardSend> SendPacket;
    private readonly List<BoardRequest> Waiting = [];
    private readonly List<IBoardView> Views = [];

    //the delete that waits for the player's OK
    private (IBoardView View, BoardSend Packet)? ArmedDelete;

    /// <param name="board">The board model, which the packets fill.</param>
    /// <param name="shown">The board view of the HUD that shows.</param>
    /// <param name="isGameMaster">True for a game master, who can highlight.</param>
    /// <param name="send">Sends a board packet.</param>
    public BoardSession(Board board, Func<IBoardView> shown, Func<bool> isGameMaster, Action<BoardSend> send)
    {
        Board = board;
        Shown = shown;
        IsGameMaster = isGameMaster;
        SendPacket = send;
    }

    /// <summary>The text of a popup: the server's answer, or a send that the client refuses.</summary>
    public event Action<string>? Message;

    /// <summary>A delete waits for the player's OK: the host shows the question and calls <see cref="ConfirmDelete" />.</summary>
    public event Action<string>? DeleteConfirmRequested;

    /// <summary>The requests that wait for a reply, oldest first. Internal for the tests.</summary>
    internal IReadOnlyList<BoardRequest> WaitingRequests => Waiting;

    /// <summary>Sends the requests of <paramref name="view" />.</summary>
    public void Wire(IBoardView view)
    {
        Views.Add(view);

        view.BoardSelected += boardId => AskList(view, boardId, short.MaxValue);
        view.PostSelected += postId => Ask(view, new BoardSend(BoardRequestType.ViewPost, view.BoardId, postId, Controls: BoardControls.RequestPost));

        view.StepRequested += (currentPostId, forward) => Ask(
            view,
            new BoardSend(
                BoardRequestType.ViewPost,
                view.BoardId,
                BoardText.StepTarget(currentPostId, forward),
                Controls: forward ? BoardControls.NextPage : BoardControls.PreviousPage));

        view.DeleteRequested += postId =>
        {
            ArmedDelete = (view, new BoardSend(BoardRequestType.Delete, view.BoardId, postId));
            DeleteConfirmRequested?.Invoke("Delete this post?");
        };

        view.HighlightRequested += postId => Ask(view, new BoardSend(BoardRequestType.Highlight, view.BoardId, postId));
        view.LoadMoreRequested += lastPostId => AskList(view, view.BoardId, lastPostId);

        view.SubmitRequested += (recipient, subject, body) => Submit(view, recipient, subject, body);
    }

    /// <summary>Asks for the board list for the view that shows: the mail button, the bulletin button, F7, the Mail window.</summary>
    public void RequestBoardList() => Ask(Shown(), new BoardSend(BoardRequestType.BoardList));

    /// <summary>The player pressed OK on the delete question: the delete goes.</summary>
    public void ConfirmDelete()
    {
        if (ArmedDelete is not { } armed)
            return;

        ArmedDelete = null;
        Ask(armed.View, armed.Packet);
    }

    /// <summary>The delete question closed with no OK, or the board session ended: the delete does not go.</summary>
    public void CancelDelete() => ArmedDelete = null;

    /// <summary>
    ///     A world transfer: the new server answers none of the requests that wait. A send that waits counts as refused, so
    ///     its form is kept and Send works again.
    /// </summary>
    public void Reset()
    {
        foreach (var request in Waiting.ToList())
            Drop(request);

        ArmedDelete = null;
    }

    /// <summary>
    ///     A world transfer, after the views closed: each view, also the one of the HUD that does not show, forgets the
    ///     boards and the posts of the last server. A close before this keeps the form that shows with its board.
    /// </summary>
    public void ForgetLists()
    {
        foreach (var view in Views)
            view.ForgetLists();
    }

    private void Submit(IBoardView view, string? recipient, string subject, string body)
    {
        //a letter with no Latin-1 form would arrive as "?", so the player changes it first; the connection sends a
        //typographic quote or dash as its plain form
        if (WireText.Unsendable(recipient, subject, body) is { Count: > 0 } letters)
        {
            Message?.Invoke(BoardText.UnsendableMessage(letters));

            return;
        }

        view.SendStarted();

        Ask(view, new BoardSend(recipient is null ? BoardRequestType.NewPost : BoardRequestType.SendMail, view.BoardId, To: recipient, Subject: subject, Message: body));
    }

    private void AskList(IBoardView view, ushort boardId, short startPostId)
        => Ask(view, new BoardSend(BoardRequestType.ViewBoard, boardId, StartPostId: startPostId));

    //sends the packet; its request waits with its view, and the kind of reply that answers it follows from the packet
    private void Ask(IBoardView view, BoardSend packet)
    {
        //the oldest view request goes first: a send stays until its answer
        if (Waiting.Count >= MAX_WAITING)
            Drop(Waiting.Find(request => request.Kind != BoardRequestKind.Send) ?? Waiting[0]);

        var kind = packet.Type switch
        {
            BoardRequestType.BoardList                          => BoardRequestKind.BoardList,
            BoardRequestType.ViewBoard                          => BoardRequestKind.List,
            BoardRequestType.ViewPost                           => BoardRequestKind.Post,
            BoardRequestType.Delete                             => BoardRequestKind.Delete,
            BoardRequestType.Highlight                          => BoardRequestKind.Highlight,
            _                                                   => BoardRequestKind.Send
        };

        Waiting.Add(new BoardRequest(kind, view, packet.BoardId, packet.PostId, view.IsOpen, packet.Controls));
        SendPacket(packet);
    }

    //a request that no reply will answer leaves the queue; a send of it ends as a refusal, which keeps its form
    private void Drop(BoardRequest request)
    {
        Waiting.Remove(request);

        if (request.Kind == BoardRequestKind.Send)
            request.View.SendAnswered(false);
    }

    //the first request that a reply of these kinds answers, out of the queue; null when none waits
    private BoardRequest? Take(params BoardRequestKind[] kinds)
    {
        var index = Waiting.FindIndex(request => kinds.Contains(request.Kind));

        if (index < 0)
            return null;

        var request = Waiting[index];
        Waiting.RemoveAt(index);

        return request;
    }

    //the first request that a reply answers (answers), out of the queue, with the list and post requests before it, which
    //got no answer; null when none matches, and then the queue does not change
    private BoardRequest? TakeMatch(Predicate<BoardRequest> answers)
    {
        var index = Waiting.FindIndex(answers);

        if (index < 0)
            return null;

        var request = Waiting[index];

        foreach (var stale in Waiting.Take(index).Where(waiting => waiting.Kind is BoardRequestKind.List or BoardRequestKind.Post).ToList())
            Drop(stale);

        Waiting.Remove(request);

        return request;
    }

    /// <summary>
    ///     True when <paramref name="post" /> answers <paramref name="request" />: a post request of the same kind (a public
    ///     board or the mailbox), for its post, or for a post past it in the direction of its step.
    /// </summary>
    internal static bool AnswersPost(BoardRequest request, Board.PostData post)
        => (request.Kind == BoardRequestKind.Post)
           && (post.IsPublic == (request.BoardId != Board.MAIL_BOARD_ID))
           && request.Controls switch
           {
               BoardControls.NextPage     => post.PostId <= request.PostId,
               BoardControls.PreviousPage => post.PostId >= request.PostId,
               _                          => post.PostId == request.PostId
           };

    //true when a reply to request goes to the view that shows: a reply that no request waited for goes to it too
    private bool GoesToShown(BoardRequest? request)
        => request is not { } asked || ((asked.View == Shown()) && !(asked.AskedWhileOpen && !asked.View.IsOpen));

    // ── replies ──

    /// <summary>The board list came.</summary>
    public void OnBoardList()
    {
        var request = Take(BoardRequestKind.BoardList);

        if (!GoesToShown(request) || Board.AvailableBoards is not { } boards)
            return;

        if (Shown().ShowBoardIndex(boards.Select(board => (board.BoardId, board.Name)).ToList()))
            Board.OpenSession();
    }

    /// <summary>
    ///     A post list came. A scroll-back page that the view asked for adds to its list while the list shows, else it is
    ///     dropped: a new list would take the player out of a post, or open a view that the player closed. Each other list
    ///     is a new open (a box or a board that the player selected, the list after a send, or a board that the server sent
    ///     with no request) and takes the view.
    /// </summary>
    public void OnPostList()
    {
        var request = TakeMatch(asked => (asked.Kind == BoardRequestKind.List) && (asked.BoardId == Board.BoardId));

        if (!GoesToShown(request))
            return;

        var view = Shown();
        var posts = Board.Posts.ToList();

        if (view.IsPagingFor(Board.BoardId))
        {
            if (view.IsListing(Board.BoardId))
                view.AppendPosts(posts);
            else
                view.CancelPaging();

            return;
        }

        //the server can send a board with no board list first
        if (!Board.IsSessionOpen)
            Board.OpenSession();

        view.ShowPostList(Board.BoardId, Board.GetBoardName(Board.BoardId), posts, !Board.IsPublicBoard, IsGameMaster());
    }

    /// <summary>
    ///     A post came. Its board is the board that its request named; a post with no request is on the board of the last
    ///     list. A mail is always on the mailbox: the packet's kind decides, so a mail never shows as a post of a board.
    /// </summary>
    public void OnPost()
    {
        if (Board.CurrentPost is not { } post)
            return;

        var request = TakeMatch(asked => AnswersPost(asked, post));

        //a post that fits no request (the server answers in order) answers the oldest post request: that request
        //leaves, so a later refusal does not take it in place of a send, and the post is on the board of the last list
        if (request is null)
            Take(BoardRequestKind.Post);

        if (!GoesToShown(request))
            return;

        if (!Board.IsSessionOpen)
            Board.OpenSession();

        var boardId = post.IsPublic && request is { } asked ? asked.BoardId : post.BoardId;

        Shown().ShowPost(
            boardId,
            !post.IsPublic,
            new BoardPost(post.PostId, post.Author, post.MonthOfYear, post.DayOfMonth, post.Subject, post.Message, Board.EnablePrevButton));
    }

    /// <summary>
    ///     A result came: the answer to a send, a delete or a highlight, or to a view request that the server refused (an
    ///     end result, or a "No such post" post). The popup shows the server's message.
    /// </summary>
    public void OnResult(string message, bool success, BoardResponseType type)
    {
        var request = type switch
        {
            BoardResponseType.DeleteResult    => Take(BoardRequestKind.Delete),
            BoardResponseType.HighlightResult => Take(BoardRequestKind.Highlight),
            BoardResponseType.EndResult       => TakeEndResult(success),
            _                                 => Take(BoardRequestKind.Post)
        };

        switch (request)
        {
            case { Kind: BoardRequestKind.Delete } delete when success:
                delete.View.RemovePost(delete.BoardId, delete.PostId);

                break;

            case { Kind: BoardRequestKind.Highlight } highlight when success:
                highlight.View.ToggleHighlight(highlight.BoardId, highlight.PostId);

                break;

            //the list of the board replaces the form while the view shows it; a view that closed or shows another form or
            //list asks for nothing, so the list does not open it or take the player's place
            case { Kind: BoardRequestKind.Send } send:
                if (send.View.SendAnswered(success))
                    AskList(send.View, send.BoardId, short.MaxValue);

                break;
        }

        Message?.Invoke(message);
    }

    /// <summary>
    ///     The request that an end result answers. A refused view request ("There are no older messages.") and the answer to
    ///     a send are both end results, and the server answers in order, so a refusal takes the first list, post or send.
    ///     A success answers only a send (a view request that the server answers sends its list or post): it takes the first
    ///     send, and a list or a post request before that send gets no answer now, so it leaves the queue.
    /// </summary>
    private BoardRequest? TakeEndResult(bool success)
    {
        if (!success)
            return Take(BoardRequestKind.List, BoardRequestKind.Post, BoardRequestKind.Send);

        return TakeMatch(request => request.Kind == BoardRequestKind.Send);
    }
}
