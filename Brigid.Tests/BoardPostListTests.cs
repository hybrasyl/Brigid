using Brigid.Controls.World.Popups.Boards;
using Brigid.Models;
using Brigid.Networking;
using Xunit;

namespace Brigid.Tests;

// BRIG-155: the posts and the retail paging that the boards modal and the Mail window share, and the text rules of the
// boards. Retail's next page includes the cursor post, so the list asks for more while a page adds a post.
public sealed class BoardPostListTests
{
    private static MailEntry Entry(short id, bool highlighted = false) => new(id, "Kedian", 3, 9, $"Post {id}", highlighted);

    private static List<MailEntry> Page(int from, int to) => Enumerable.Range(from, to - from + 1).Select(id => Entry((short)id)).ToList();

    private static short[] Ids(BoardPostList list) => list.Posts.Select(post => post.PostId).ToArray();

    [Fact]
    public void ThePostsAreNewestFirst()
    {
        var list = new BoardPostList();

        list.Set(3, [Entry(2), Entry(5), Entry(1)], isMail: false);

        Assert.Equal([5, 2, 1], Ids(list));
        Assert.True(list.IsShowing(3));
        Assert.False(list.IsShowing(0));
    }

    //board 0 is the mailbox: a new list holds no board, not board 0
    [Fact]
    public void ANewListShowsNoBoard()
    {
        var list = new BoardPostList();

        Assert.False(list.IsShowing(0));
        Assert.Null(list.TryRequestOlder());
    }

    [Fact]
    public void AShortFirstPageAsksForNoMore()
    {
        var list = new BoardPostList();

        list.Set(3, Page(1, BoardProtocol.PageSize - 1), isMail: false);

        Assert.Null(list.TryRequestOlder());
    }

    //a full first page asks once from the oldest post, and waits for the page
    [Fact]
    public void AFullFirstPageAsksFromTheOldestPostOnce()
    {
        var list = new BoardPostList();
        list.Set(3, Page(21, 36), isMail: false);

        Assert.Equal((short)21, list.TryRequestOlder());
        Assert.True(list.IsPagingFor(3));
        Assert.False(list.IsPagingFor(5));
        Assert.Null(list.TryRequestOlder());
    }

    //review of #92: a page that the last server did not answer took the first page of the next server's board 3
    [Fact]
    public void AClearedListHoldsNoBoardAndWaitsForNoPage()
    {
        var list = new BoardPostList();
        list.Set(3, Page(21, 36), isMail: false);
        list.TryRequestOlder();
        Assert.True(list.IsPagingFor(3));

        list.Clear();

        Assert.Empty(list.Posts);
        Assert.False(list.IsShowing(3));
        Assert.False(list.IsPagingFor(3));
    }

    //the page includes the cursor post: it is not added twice, and the list asks again while a page adds posts
    [Fact]
    public void APageThatAddsPostsLetsTheListAskAgain()
    {
        var list = new BoardPostList();
        list.Set(3, Page(21, 36), isMail: false);
        list.TryRequestOlder();

        var added = list.Append(Page(6, 21));

        Assert.Equal(15, added);
        Assert.Equal(31, list.Posts.Count);
        Assert.False(list.IsPagingFor(3));
        Assert.Equal((short)6, list.TryRequestOlder());
    }

    //a page with no new post (a server that ignores the cursor sends the same posts) ends the paging
    [Fact]
    public void APageThatAddsNoPostEndsThePaging()
    {
        var list = new BoardPostList();
        list.Set(3, Page(21, 36), isMail: false);
        list.TryRequestOlder();

        Assert.Equal(0, list.Append(Page(21, 36)));
        Assert.Null(list.TryRequestOlder());
    }

    [Fact]
    public void ACancelLetsTheListAskAgain()
    {
        var list = new BoardPostList();
        list.Set(3, Page(21, 36), isMail: false);
        list.TryRequestOlder();

        list.CancelPaging();

        Assert.False(list.IsPagingFor(3));
        Assert.Equal((short)21, list.TryRequestOlder());
    }

    [Fact]
    public void ANewFirstPageEndsThePaging()
    {
        var list = new BoardPostList();
        list.Set(3, Page(21, 36), isMail: false);
        list.TryRequestOlder();

        list.Set(5, [Entry(1)], isMail: false);

        Assert.False(list.IsPagingFor(5));
        Assert.False(list.IsPagingFor(3));
    }

    [Fact]
    public void ARemoveAndAHighlightChangeOnlyAHeldPost()
    {
        var list = new BoardPostList();
        list.Set(3, [Entry(1), Entry(2)], isMail: false);

        Assert.True(list.ToggleHighlight(2));
        Assert.True(list.Posts[0].IsHighlighted);
        Assert.False(list.ToggleHighlight(9));
        Assert.True(list.Remove(1));
        Assert.False(list.Remove(1));
        Assert.Equal([2], Ids(list));
    }

    //the wire has no year: the date is the month and the day
    [Fact]
    public void TheDateIsTheMonthAndTheDay() => Assert.Equal("3/9", BoardText.Date(3, 9));

    [Theory]
    [InlineData("Trade", "Re: Trade")]
    [InlineData("Re: Trade", "Re: Trade")]
    [InlineData("RE:Trade", "RE:Trade")]
    [InlineData("", "Re: ")]
    public void AReplySubjectHasOneRe(string subject, string reply) => Assert.Equal(reply, BoardText.ReplySubject(subject));

    [Fact]
    public void AReplySubjectIsCutToTheLimit()
    {
        var reply = BoardText.ReplySubject(new string('a', BoardText.SUBJECT_MAX_LENGTH));

        Assert.Equal(BoardText.SUBJECT_MAX_LENGTH, reply.Length);
        Assert.StartsWith("Re: aaa", reply);
    }

    [Fact]
    public void AStepAsksForTheNeighbourPost()
    {
        Assert.Equal((short)4, BoardText.StepTarget(5, forward: true));
        Assert.Equal((short)6, BoardText.StepTarget(5, forward: false));
        Assert.Equal((short)1, BoardText.StepTarget(1, forward: true));
        Assert.Equal(short.MaxValue, BoardText.StepTarget(short.MaxValue, forward: false));
    }
}
