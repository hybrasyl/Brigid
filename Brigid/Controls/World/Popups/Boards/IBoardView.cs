#region
using Brigid.Models;
#endregion

namespace Brigid.Controls.World.Popups.Boards;

/// <summary>
///     A view of the boards and the mail that the world screen fills from the <c>Board</c> model and whose actions it sends
///     (BRIG-155): the boards modal of the retail layouts, and the Mail window of the new HUD. The world screen uses the view of
///     the HUD that shows, so the packets and the replies have one path.
/// </summary>
internal interface IBoardView
{
    /// <summary>The board of the view now: the target of each action that the host sends.</summary>
    ushort BoardId { get; }

    /// <summary>True while the view shows.</summary>
    bool IsOpen { get; }

    /// <summary>
    ///     True while a post or a mail of the form waits for the server's answer, and after an accepted send until the list
    ///     of its board shows. Send is disabled while it is true, so a second click does not send it again.
    /// </summary>
    bool IsSending { get; }

    /// <summary>The form went to the server: <see cref="IsSending" /> is true.</summary>
    void SendStarted();

    /// <summary>
    ///     The server answered the send. Returns true when the view still shows the sent form and waits for the list of its
    ///     board, which the host asks for; the list ends the send. Else an accepted send ends at once. A refused send keeps
    ///     the form, so the player can change it and send it again.
    /// </summary>
    bool SendAnswered(bool accepted);

    /// <summary>True while a scroll-back page of <paramref name="boardId" /> is asked for.</summary>
    bool IsPagingFor(ushort boardId);

    /// <summary>True while the post list of <paramref name="boardId" /> shows.</summary>
    bool IsListing(ushort boardId);

    /// <summary>
    ///     Shows the boards of the board list, which can be empty. Returns false when the view does not show them (the player
    ///     closed it before the reply, or the boards modal got no boards), so the host does not open the board session.
    /// </summary>
    bool ShowBoardIndex(List<(ushort BoardId, string Name)> boards);

    /// <summary>Shows the first page of a board, or of the mailbox.</summary>
    void ShowPostList(
        ushort boardId,
        string? boardName,
        List<MailEntry> posts,
        bool isMail,
        bool allowHighlight);

    /// <summary>Adds a scroll-back page to the post list.</summary>
    void AppendPosts(List<MailEntry> posts);

    /// <summary>
    ///     Forgets the boards and the posts that the view holds, after the client left their server: the rows take a click
    ///     before the first list of the next server comes, and a post of the last server is another post there.
    /// </summary>
    void ForgetLists();

    /// <summary>Clears the paging request without a page (the reply came after the player left the list).</summary>
    void CancelPaging();

    /// <summary>Shows a post of <paramref name="boardId" />.</summary>
    void ShowPost(ushort boardId, bool isMail, BoardPost post);

    /// <summary>
    ///     Removes a post of <paramref name="boardId" /> after the server confirms its delete. The result carries no board, so
    ///     a list or a post of another board that shows now does not change.
    /// </summary>
    void RemovePost(ushort boardId, short postId);

    /// <summary>Changes the highlight of a post of <paramref name="boardId" /> after the server confirms it.</summary>
    void ToggleHighlight(ushort boardId, short postId);

    event ViewBoardHandler? BoardSelected;
    event ViewPostHandler? PostSelected;
    event StepPostHandler? StepRequested;
    event DeletePostHandler? DeleteRequested;
    event HighlightPostHandler? HighlightRequested;
    event LoadMorePostsHandler? LoadMoreRequested;
    event SubmitPostHandler? SubmitRequested;
}
