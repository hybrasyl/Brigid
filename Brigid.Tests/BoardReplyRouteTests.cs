using System.Reflection;
using Brigid.Controls.World.Popups.Boards;
using DALib.Networking.Packets.Server;
using Xunit;

namespace Brigid.Tests;

// BRIG-155: a board reply goes to the board view that asked for it. After a switch of HUD that view does not show, so the
// reply is dropped and the other HUD's view does not open; a reply that no view asked for goes to the view that shows. A
// view that closed after its request does not open again at the reply.
public sealed class BoardReplyRouteTests
{
    //a board view whose only state is whether it shows
    public class View : DispatchProxy
    {
        public bool Open;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
            => targetMethod?.Name == "get_IsOpen" ? Open
                : targetMethod?.ReturnType is { IsValueType: true } type && (type != typeof(void)) ? Activator.CreateInstance(type) : null;
    }

    private static IBoardView NewView(bool open = false)
    {
        var view = DispatchProxy.Create<IBoardView, View>();
        ((View)(object)view).Open = open;

        return view;
    }

    private static void SetOpen(IBoardView view, bool open) => ((View)(object)view).Open = open;

    private readonly IBoardView Mail = NewView();
    private readonly IBoardView Modal = NewView();

    [Fact]
    public void AReplyGoesToTheViewThatAsked()
    {
        var route = new BoardReplyRoute();
        route.Asked(Mail);

        Assert.True(route.Take(Mail));
    }

    [Fact]
    public void AReplyAfterASwitchIsDropped()
    {
        var route = new BoardReplyRoute();
        route.Asked(Mail);

        Assert.False(route.Take(Modal));
    }

    //the reply ends the request: the next reply, which no view asked for, goes to the view that shows
    [Fact]
    public void AReplyThatNoViewAskedForGoesToTheViewThatShows()
    {
        var route = new BoardReplyRoute();
        Assert.True(route.Take(Modal));

        route.Asked(Mail);
        route.Take(Modal);

        Assert.True(route.Take(Modal));
    }

    //the player closed the window after a request: the list does not open it again
    [Fact]
    public void AReplyToAViewThatClosedAfterItsRequestIsDropped()
    {
        var route = new BoardReplyRoute();
        var mail = NewView(open: true);
        route.Asked(mail);
        SetOpen(mail, false);

        Assert.False(route.Take(mail));
        Assert.True(route.Take(mail));
    }

    //a request from a closed view (F7, the Mail button) opens the view at its reply
    [Fact]
    public void AReplyToAViewThatWasClosedAtItsRequestGoesToIt()
    {
        var route = new BoardReplyRoute();
        route.Asked(Mail);

        Assert.True(route.Take(Mail));
    }

    //two requests, then a switch of HUD: each of the two replies is dropped, so the second does not open the other view
    [Fact]
    public void EachReplyOfTheRequestsIsRoutedAfterASwitch()
    {
        var route = new BoardReplyRoute();
        route.Asked(Mail);
        route.Asked(Mail);

        Assert.False(route.Take(Modal));
        Assert.False(route.Take(Modal));
        Assert.True(route.Take(Modal));
    }

    //a refused view request (Hybrasyl: "There are no older messages.") answered the request; the route waited for it, and
    //a board that the server sent later was dropped
    [Fact]
    public void ARefusedRequestEndsTheWait()
    {
        var route = new BoardReplyRoute();
        var mail = NewView(open: true);
        route.Asked(mail);
        SetOpen(mail, false);

        route.Answered();

        Assert.True(route.Take(Modal));
    }

    //each result answers its own request: a delete and a highlight their action, an end result the send while one waits,
    //and else a view request that the server refused
    [Theory]
    [InlineData(BoardResponseType.DeleteResult, true, "Action")]
    [InlineData(BoardResponseType.HighlightResult, true, "Action")]
    [InlineData(BoardResponseType.EndResult, true, "Send")]
    [InlineData(BoardResponseType.EndResult, false, "View")]
    [InlineData(BoardResponseType.PublicPost, true, "View")]
    [InlineData(BoardResponseType.PrivatePost, false, "View")]
    public void AResultAnswersItsOwnRequest(BoardResponseType type, bool sendWaits, string answer)
        => Assert.Equal(answer, BoardReplyRoute.AnswerOf(type, sendWaits).ToString());
}
