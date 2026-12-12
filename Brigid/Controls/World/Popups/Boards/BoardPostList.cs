#region
using Brigid.Models;
using Brigid.Networking;
#endregion

namespace Brigid.Controls.World.Popups.Boards;

/// <summary>
///     The posts of one board or of the mailbox that a view shows, and the retail scroll-back paging (BRIG-155). The boards
///     modal and the Mail window of the new HUD each hold one, so both views use one rule. It holds no layout.
///     <para>
///         The posts are newest first: a post id grows with recency. A full first page means that older posts can exist.
///         Retail's next page includes the cursor post, so a page overlaps the list by one; the list asks for more while a
///         page adds at least one new post, and stops when a page adds none. A page is de-duplicated, because a server
///         that ignores the cursor sends the same posts again.
///     </para>
/// </summary>
internal sealed class BoardPostList
{
    private readonly List<MailEntry> Entries = [];
    private bool LoadingMore;
    private bool MoreMayExist;

    //board 0 is the mailbox, so a default board id is a real one: the list knows whether it holds a board
    private bool Bound;

    /// <summary>The posts, newest first.</summary>
    public IReadOnlyList<MailEntry> Posts => Entries;

    /// <summary>The board of the posts. The mailbox is the board whose id the server gives.</summary>
    public ushort BoardId { get; private set; }

    /// <summary>True when the posts are the player's mail, not a public board.</summary>
    public bool IsMail { get; private set; }

    /// <summary>True when the list holds the posts of <paramref name="boardId" />.</summary>
    public bool IsShowing(ushort boardId) => Bound && (BoardId == boardId);

    /// <summary>True while a page of <paramref name="boardId" /> is asked for, so its reply goes to <see cref="Append" />.</summary>
    public bool IsPagingFor(ushort boardId) => LoadingMore && IsShowing(boardId);

    /// <summary>Replaces the posts with the first page of a board.</summary>
    public void Set(ushort boardId, IEnumerable<MailEntry> posts, bool isMail)
    {
        BoardId = boardId;
        Bound = true;
        IsMail = isMail;
        Entries.Clear();
        Entries.AddRange(posts);
        SortNewestFirst();
        MoreMayExist = Entries.Count >= BoardProtocol.PageSize;
        LoadingMore = false;
    }

    /// <summary>Adds a scroll-back page, with no post twice. Returns the count of new posts.</summary>
    public int Append(IEnumerable<MailEntry> posts)
    {
        LoadingMore = false;

        var held = Entries.Select(entry => entry.PostId).ToHashSet();
        var added = 0;

        foreach (var post in posts)
            if (held.Add(post.PostId))
            {
                Entries.Add(post);
                added++;
            }

        if (added > 0)
            SortNewestFirst();

        MoreMayExist = added > 0;

        return added;
    }

    /// <summary>The paging request was not answered here (the player left the list): the list can ask again.</summary>
    public void CancelPaging() => LoadingMore = false;

    /// <summary>
    ///     The cursor of the next page (the oldest post held) when older posts can exist and no page is asked for; the list
    ///     then waits for the page. Null when there is nothing to ask.
    /// </summary>
    public short? TryRequestOlder()
    {
        if (!MoreMayExist || LoadingMore || (Entries.Count == 0))
            return null;

        LoadingMore = true;

        return Entries[^1].PostId;
    }

    /// <summary>The index of <paramref name="postId" />, or -1.</summary>
    private int IndexOf(short postId) => Entries.FindIndex(entry => entry.PostId == postId);

    /// <summary>Removes a post that the server deleted. Returns false when the list does not hold it.</summary>
    public bool Remove(short postId)
    {
        var index = IndexOf(postId);

        if (index < 0)
            return false;

        Entries.RemoveAt(index);

        return true;
    }

    /// <summary>Changes the highlight of a post after the server confirms it. Returns false when the list does not hold it.</summary>
    public bool ToggleHighlight(short postId)
    {
        var index = IndexOf(postId);

        if (index < 0)
            return false;

        Entries[index] = Entries[index] with { IsHighlighted = !Entries[index].IsHighlighted };

        return true;
    }

    private void SortNewestFirst() => Entries.Sort(static (a, b) => b.PostId.CompareTo(a.PostId));
}

/// <summary>
///     A post that a view shows: the reply to a post request. <paramref name="EnablePrev" /> is true when a newer post exists.
/// </summary>
internal sealed record BoardPost(
    short PostId,
    string Author,
    int Month,
    int Day,
    string Subject,
    string Message,
    bool EnablePrev);

/// <summary>The text rules of the boards and the mail that each view uses (BRIG-155).</summary>
internal static class BoardText
{
    /// <summary>The most characters of a subject (the compose field).</summary>
    public const int SUBJECT_MAX_LENGTH = 60;

    private const string REPLY_PREFIX = "Re: ";

    /// <summary>The date of a post: the month and the day. The wire has no year.</summary>
    public static string Date(int month, int day) => $"{month}/{day}";

    /// <summary>The subject of a reply: "Re: " and the subject, once, cut to <see cref="SUBJECT_MAX_LENGTH" />.</summary>
    public static string ReplySubject(string subject)
    {
        var reply = subject.StartsWith("Re:", StringComparison.OrdinalIgnoreCase) ? subject : REPLY_PREFIX + subject;

        return reply.Length <= SUBJECT_MAX_LENGTH ? reply : reply[..SUBJECT_MAX_LENGTH];
    }

    /// <summary>
    ///     The post id that a step asks for. Post ids grow with recency, so the next (older) post is one less and the
    ///     previous (newer) post is one more; the server finds the post next to it.
    /// </summary>
    public static short StepTarget(short currentPostId, bool forward)
        => forward ? (short)Math.Max(currentPostId - 1, 1) : (short)Math.Min(currentPostId + 1, short.MaxValue);

    /// <summary>
    ///     The first letter of the texts that the wire cannot send, or null. The wire sends a text in Latin-1, so a letter
    ///     after U+00FF would arrive as "?".
    /// </summary>
    public static string? FirstUnsendable(params string?[] texts)
    {
        foreach (var text in texts)
            foreach (var rune in (text ?? string.Empty).EnumerateRunes())
                if (rune.Value > 0xFF)
                    return rune.ToString();

        return null;
    }

    /// <summary>The message of a send that has a letter that the wire cannot send.</summary>
    public static string UnsendableMessage(string letter) => $"\"{letter}\" cannot be sent. Change it, then send again.";
}
