namespace Brigid.Controls.World.Popups.Boards;

/// <summary>
///     Where a board reply that shows a list or a post goes (BRIG-155). Each HUD has its own board view, the Mail window or
///     the boards modal. A reply goes to the view that asked for it; after a switch of HUD that view does not show, so the
///     reply is dropped and the other view does not open. A reply that no view asked for (a board that the server sends)
///     goes to the view that shows.
/// </summary>
internal sealed class BoardReplyRoute
{
    private IBoardView? Requester;

    /// <summary><paramref name="view" /> sent a board request.</summary>
    public void Asked(IBoardView view) => Requester = view;

    /// <summary>A reply came while <paramref name="shown" /> shows the boards. Returns true when the reply goes to it.</summary>
    public bool Take(IBoardView shown)
    {
        var requester = Requester;
        Requester = null;

        return requester is null || (requester == shown);
    }
}
