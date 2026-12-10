using System.Reflection;
using Brigid.Controls.World.Popups.Boards;
using Xunit;

namespace Brigid.Tests;

// BRIG-155: a board reply goes to the board view that asked for it. After a switch of HUD that view does not show, so the
// reply is dropped and the other HUD's view does not open; a reply that no view asked for goes to the view that shows.
public sealed class BoardReplyRouteTests
{
    private static readonly IBoardView Mail = DispatchProxy.Create<IBoardView, NoView>();
    private static readonly IBoardView Modal = DispatchProxy.Create<IBoardView, NoView>();

    public class NoView : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => null;
    }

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
}
