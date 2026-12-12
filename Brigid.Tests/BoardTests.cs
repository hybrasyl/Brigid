#region
using Brigid.ViewModel;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     Guards the board session lifecycle the modal-exclusivity guard relies on: <see cref="Board.SessionOpened" />
///     must fire only on the closed→open transition, so a board-list refresh while already open does not re-close the
///     other toggle panels, while a fresh open (by any route) still does.
/// </summary>
public sealed class BoardTests
{
    private static void Post(Board board, bool isPublic)
        => board.ShowPost(7, "Kedian", 3, 9, "secret", "The body.", false, isPublic);

    //a mail opened before the list of a public board came showed as a post of that board, and its reply went to the board
    [Fact]
    public void APostTakesItsKindFromThePacketAndItsBoardFromItsRequest()
    {
        var board = new Board();
        board.AskedForPost(Board.MAIL_BOARD_ID);
        board.ShowPostList(3, [], isPublic: true);
        Post(board, isPublic: false);

        Assert.Equal((Board.MAIL_BOARD_ID, false), (board.CurrentPost!.Value.BoardId, board.CurrentPost.Value.IsPublic));

        //a private post that the server sends with no request is mail, also after a public list
        Post(board, isPublic: false);
        Assert.Equal((Board.MAIL_BOARD_ID, false), (board.CurrentPost!.Value.BoardId, board.CurrentPost.Value.IsPublic));

        //a public post with no request is on the board of the last list
        Post(board, isPublic: true);
        Assert.Equal((3, true), ((int)board.CurrentPost!.Value.BoardId, board.CurrentPost.Value.IsPublic));

        //an answer that the post does not exist forgets the request
        board.AskedForPost(5);
        board.AskedForPost(null);
        Post(board, isPublic: true);
        Assert.Equal(3, board.CurrentPost!.Value.BoardId);
    }

    [Fact]
    public void OpenSession_FiresSessionOpenedOncePerTransition()
    {
        var board = new Board();
        var opened = 0;
        board.SessionOpened += () => opened++;

        board.OpenSession();
        board.OpenSession(); //already open — a board-list refresh must not re-fire

        Assert.Equal(1, opened);
        Assert.True(board.IsSessionOpen);
    }

    [Fact]
    public void CloseThenOpen_FiresSessionOpenedAgain()
    {
        var board = new Board();
        var opened = 0;
        board.SessionOpened += () => opened++;

        board.OpenSession();
        board.CloseSession();
        board.OpenSession();

        Assert.Equal(2, opened);
        Assert.True(board.IsSessionOpen);
    }
}
