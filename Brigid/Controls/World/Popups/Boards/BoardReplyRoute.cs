#region
using DALib.Networking.Packets.Server;
#endregion

namespace Brigid.Controls.World.Popups.Boards;

/// <summary>The request that a board result answers (BRIG-155).</summary>
internal enum BoardAnswer
{
    /// <summary>A view request (a list or a post) that the server refused: the reply shows nothing.</summary>
    View,

    /// <summary>A post or a mail of a form.</summary>
    Send,

    /// <summary>A delete or a highlight.</summary>
    Action
}

/// <summary>
///     Where a board reply that shows a list or a post goes (BRIG-155). Each HUD has its own board view, the Mail window or
///     the boards modal. A reply goes to the view that asked for it; after a switch of HUD that view does not show, so the
///     reply is dropped and the other view does not open. A reply to a view that was open at the request and closed before
///     the reply is dropped too, so the reply does not open it again. The route counts the replies that the view waits for,
///     so each reply of its requests is routed. A reply that no view asked for (a board that the server sends) goes to the
///     view that shows.
/// </summary>
internal sealed class BoardReplyRoute
{
    private IBoardView? Requester;
    private int Unanswered;
    private bool AskedWhileOpen;

    /// <summary>
    ///     The request that a result of <paramref name="type" /> answers. A delete and a highlight have their own result
    ///     types. A post or a mail has the end result, and so has a view request that Hybrasyl refuses ("There are no older
    ///     messages."); the server answers in the order of the requests, so an end result answers the send while a send
    ///     waits. A "No such post" post answers a view request.
    /// </summary>
    public static BoardAnswer AnswerOf(BoardResponseType type, bool sendWaits)
        => type switch
        {
            BoardResponseType.DeleteResult or BoardResponseType.HighlightResult => BoardAnswer.Action,
            BoardResponseType.EndResult when sendWaits                          => BoardAnswer.Send,
            _                                                                   => BoardAnswer.View
        };

    /// <summary><paramref name="view" /> sent a board request.</summary>
    public void Asked(IBoardView view)
    {
        if (Requester != view)
            Unanswered = 0;

        Requester = view;
        Unanswered++;
        AskedWhileOpen = view.IsOpen;
    }

    /// <summary>A reply came while <paramref name="shown" /> shows the boards. Returns true when the reply goes to it.</summary>
    public bool Take(IBoardView shown)
    {
        if (Requester is not { } requester)
            return true;

        var closedSinceAsked = AskedWhileOpen && !requester.IsOpen;

        if (--Unanswered <= 0)
            Requester = null;

        return (requester == shown) && !closedSinceAsked;
    }

    /// <summary>
    ///     A reply that shows nothing came: the server refused a view request. It goes to no view, and the requester waits
    ///     for one reply less, so a later board that the server sends is not dropped.
    /// </summary>
    public void Answered()
    {
        if ((Requester is not null) && (--Unanswered <= 0))
            Requester = null;
    }
}
