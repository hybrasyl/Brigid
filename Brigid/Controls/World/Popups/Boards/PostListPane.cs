#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Models;
using Brigid.Networking;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Popups.Boards;

/// <summary>
///     The post list for one board or the player's mailbox — the single pane replacing both
///     <c>ArticleListControl</c> (<c>_narlist</c>) and <c>MailListControl</c> (<c>_nmaill</c>), which were
///     line-for-line the same panel over different art. Mode is per-bind (<see cref="IsMail" />), not per-instance.
///     <para>
///         Rows are <see cref="PostRowView" />s with real per-column labels, so the columns are laid out in pixels
///         rather than padded to a character count against a specific bitmap — this is what retires the legacy
///         panels' <c>POSTID_CHARS</c>/<c>AUTHOR_CHARS</c>/<c>DATE_CHARS</c>, <c>TEXT_INDENT</c>, and the
///         <c>ROW_OFFSET_X/Y</c> art nudge. The subject runs to the pane edge and is clipped there.
///     </para>
///     <para>
///         The posts and the retail scroll-back paging are a <see cref="BoardPostList" />, which the Mail window of the new
///         HUD also uses: reaching the oldest loaded row raises <see cref="LoadMoreRequested" /> with the oldest post id.
///     </para>
/// </summary>
internal sealed class PostListPane : UIPanel
{
    private const int ROW_HEIGHT = Constants.BOARD_ROW_HEIGHT;
    private const int HEADER_H = 16;
    private const int ROW_INSET_X = 4;

    private readonly UILabel HeaderLabel;
    private readonly bool ShowsPostId;
    private readonly VirtualizedListView<MailEntry, PostRowView> ListView;

    private readonly BoardPostList List = new();

    /// <summary>The posts of the list, newest first.</summary>
    internal IReadOnlyList<MailEntry> Entries => List.Posts;

    /// <summary>The board this list is showing. Mail is just the board whose id the server hands back.</summary>
    public ushort BoardId => List.BoardId;

    /// <summary>Whether this pane has been bound to <paramref name="boardId" />'s posts at least once.</summary>
    public bool IsShowing(ushort boardId) => List.IsShowing(boardId);

    /// <summary>True when this is the player's mailbox rather than a public bulletin board.</summary>
    public bool IsMail => List.IsMail;

    /// <summary>Whether a row is selected — gates the modal's View/Reply/Delete/Hilight actions.</summary>
    public bool HasSelection => TrySelected(out _);

    /// <summary>The selected post's author, for pre-filling a mail reply.</summary>
    public string SelectedAuthor => TrySelected(out var i) ? Entries[i].Author : string.Empty;

    /// <summary>Rows visible at once — the paging step for PageUp/PageDown.</summary>
    public int VisibleRows => ListView.VisibleRows;

    public event ViewPostHandler? PostActivated;
    public event Action? SelectionChanged;

    /// <summary>
    ///     Raised when the view scrolls to the oldest loaded row and more posts may exist. The parameter is the
    ///     oldest post id held, used as the next page's cursor.
    /// </summary>
    public event LoadMorePostsHandler? LoadMoreRequested;

    /// <param name="pane">The bounds of the pane.</param>
    /// <param name="showsPostId">
    ///     False for the Mail window of the new HUD: a row shows the date, the author and the subject, and no post id.
    /// </param>
    public PostListPane(Rectangle pane, bool showsPostId = true)
    {
        ShowsPostId = showsPostId;

        HeaderLabel = new UILabel
        {
            Name = "header",
            X = ROW_INSET_X,
            Y = 0,
            Height = HEADER_H,
            PaddingLeft = 0,
            PaddingTop = 0,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        HeaderLabel.SetForegroundRole(ThemeRoles.TextTitle);
        AddChild(HeaderLabel);

        ListView = new VirtualizedListView<MailEntry, PostRowView>(
            ListIn(pane),
            ROW_HEIGHT,
            (w, i) => new PostRowView(w, ShowsPostId) { Name = $"row_{i}" },
            BindRow,
            ROW_INSET_X)
        {
            Name = "post_rows",
            Selectable = true
        };

        ListView.SelectionChanged += _ => SelectionChanged?.Invoke();

        ListView.ItemActivated += i =>
        {
            if ((i >= 0) && (i < Entries.Count))
                PostActivated?.Invoke(Entries[i].PostId);
        };

        ListView.ReachedEnd += MaybeRequestOlder;
        AddChild(ListView);
        SetBounds(pane);
    }

    /// <summary>Places the pane: the header, and the list below it, which keeps its posts, scroll and selection.</summary>
    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);
        HeaderLabel.Width = Math.Max(0, bounds.Width - ROW_INSET_X);
        ListView.SetBounds(ListIn(bounds));
    }

    private static Rectangle ListIn(Rectangle pane) => new(0, HEADER_H, pane.Width, Math.Max(0, pane.Height - HEADER_H));

    /// <summary>The rows of the list, for the tests.</summary>
    internal IEnumerable<UIElement> Rows => ListView.Children.Where(child => child.Name.StartsWith("row_", StringComparison.Ordinal));

    /// <summary>Binds the rows now, as the next draw does.</summary>
    internal void BindRowsNow() => ListView.BindRowsNow();

    private bool TrySelected(out int index)
    {
        index = ListView.SelectedIndex;

        return (index >= 0) && (index < Entries.Count);
    }

    private void BindRow(PostRowView row, VirtualRow<MailEntry> slot)
    {
        if (slot.Kind != VirtualRowKind.Item)
        {
            row.BindEmpty();

            return;
        }

        row.Bind(slot.Item, slot.Selected);
    }

    /// <summary>Replaces the list with a board's first page.</summary>
    public void SetPosts(ushort boardId, List<MailEntry> entries, bool isMail, string header)
    {
        List.Set(boardId, entries, isMail);
        ShowList(header);
    }

    /// <summary>Forgets the board and its posts: the client left their server.</summary>
    public void Clear()
    {
        List.Clear();
        ShowList(string.Empty);
    }

    private void ShowList(string header)
    {
        HeaderLabel.Text = header;

        ListView.SetItems(Entries);
        ListView.SetSelectedIndex(-1);
        SelectionChanged?.Invoke();
    }

    /// <summary>Appends a scroll-back page, de-duplicated against the posts already held.</summary>
    public void AppendEntries(List<MailEntry> entries)
    {
        List.Append(entries);
        ListView.Refresh();
    }

    /// <summary>Clears the in-flight paging flag without appending (a reply that arrived after the user left).</summary>
    public void CancelPaging() => List.CancelPaging();

    /// <summary>
    ///     Whether a page request for <paramref name="boardId" /> is in flight. Qualified by board so an in-flight
    ///     request on one board can never claim another board's reply — the legacy panels got this from having a
    ///     separate flag per family.
    /// </summary>
    public bool IsPagingFor(ushort boardId) => List.IsPagingFor(boardId);

    private void MaybeRequestOlder()
    {
        if (List.TryRequestOlder() is { } cursor)
            LoadMoreRequested?.Invoke(cursor);
    }

    /// <summary>Activates the selected post (the modal's View action).</summary>
    public void ActivateSelected()
    {
        if (TrySelected(out var index))
            PostActivated?.Invoke(Entries[index].PostId);
    }

    /// <summary>The selected post's id, or null when nothing is selected.</summary>
    public short? SelectedPostId => SelectedPost?.PostId;

    /// <summary>The selected post, or null when nothing is selected.</summary>
    public MailEntry? SelectedPost => TrySelected(out var index) ? Entries[index] : null;

    /// <summary>
    ///     The page buttons of the Mail window: the list scrolls by the rows that show. A page down at the end asks for the
    ///     older posts, also when the list has no scroll (a first page that fits).
    /// </summary>
    public void Page(bool down)
    {
        var moved = ListView.PageBy(down ? 1 : -1);

        if (down && !moved)
            MaybeRequestOlder();
    }

    /// <summary>
    ///     Removes a post of <paramref name="boardId" /> by id and re-clamps the selection. A list of another board does
    ///     not change: a delete result carries no board.
    /// </summary>
    public void RemoveEntry(ushort boardId, short postId)
    {
        if (!List.IsShowing(boardId) || !List.Remove(postId))
            return;

        if (ListView.SelectedIndex >= Entries.Count)
            ListView.SetSelectedIndex(Entries.Count - 1);

        ListView.Refresh();
        SelectionChanged?.Invoke();
    }

    /// <summary>Flips a post's highlighted flag (the GM Hilight action, after the server confirms).</summary>
    public void ToggleHighlight(ushort boardId, short postId)
    {
        if (List.IsShowing(boardId) && List.ToggleHighlight(postId))
            ListView.Refresh();
    }

    /// <summary>Moves the selection by <paramref name="delta" /> rows, keeping it on screen.</summary>
    public void MoveSelection(int delta) => ListView.MoveSelection(delta);

    /// <summary>
    ///     One post row: id, author, date and subject as separate labels at fixed pixel columns. Highlighted posts
    ///     render yellow, the selected row in the palette's selection colour.
    /// </summary>
    private sealed class PostRowView : UIPanel
    {
        private const int ID_W = 34;
        private const int AUTHOR_W = 104;
        private const int DATE_W = 44;
        private const int COLUMN_GAP = 6;

        private readonly UILabel IdLabel;
        private readonly UILabel AuthorLabel;
        private readonly UILabel DateLabel;
        private readonly UILabel SubjectLabel;

        //the selected fill is part of the look; the blue text stays literal, to keep the row apart from the yellow
        //unread row
        protected internal override Color? DrawnBackgroundColor
            => BackgroundColor is { } fill ? ThemeColor(ThemeRoles.RowSelected, fill) : null;

        public PostRowView(int width, bool showsPostId)
        {
            Width = width;
            Height = ROW_HEIGHT;

            //the row has no interactive children (every column is IsHitTestVisible = false), so it must not absorb
            //its own clicks — DispatchBubble stops click events at the first UIPanel. Pass-through lets the hit-test
            //resolve to the list, whose OnClick/OnDoubleClick drive selection and open-on-double. Without this,
            //mouse selection silently no-ops on post rows (they are panels) while it works on the plain-label index.
            IsPassThrough = true;

            //the modal's order is the id, the author and the date; the Mail window's is the date and the author, with no id
            int authorX, dateX, subjectX;

            if (showsPostId)
            {
                authorX = ID_W + COLUMN_GAP;
                dateX = authorX + AUTHOR_W + COLUMN_GAP;
                subjectX = dateX + DATE_W + COLUMN_GAP;
            } else
            {
                dateX = 0;
                authorX = DATE_W + COLUMN_GAP;
                subjectX = authorX + AUTHOR_W + COLUMN_GAP;
            }

            IdLabel = AddColumn("id", 0, showsPostId ? ID_W : 0, HorizontalAlignment.Right);
            IdLabel.Visible = showsPostId;
            AuthorLabel = AddColumn("author", authorX, AUTHOR_W, HorizontalAlignment.Left);
            DateLabel = AddColumn("date", dateX, DATE_W, showsPostId ? HorizontalAlignment.Right : HorizontalAlignment.Left);

            //the subject is the final column and runs to the pane edge, where the label's clip trims it — so the
            //cutoff tracks the control rectangle exactly, independent of font size.
            SubjectLabel = AddColumn("subject", subjectX, Math.Max(0, width - subjectX), HorizontalAlignment.Left);
        }

        private UILabel AddColumn(string name, int x, int width, HorizontalAlignment alignment)
        {
            var label = new UILabel
            {
                Name = name,
                X = x,
                Y = 0,
                Width = width,
                Height = ROW_HEIGHT,
                PaddingLeft = 0,
                PaddingRight = 0,
                PaddingTop = 0,
                HorizontalAlignment = alignment,
                VerticalAlignment = VerticalAlignment.Center,
                //fixed pixel columns: clip at the column edge instead of squishing the text to fit
                ShrinkToFit = false,
                IsHitTestVisible = false
            };

            AddChild(label);

            return label;
        }

        public void BindEmpty()
        {
            IdLabel.Text = string.Empty;
            AuthorLabel.Text = string.Empty;
            DateLabel.Text = string.Empty;
            SubjectLabel.Text = string.Empty;
            BackgroundColor = null;
        }

        public void Bind(MailEntry entry, bool selected)
        {
            IdLabel.Text = entry.PostId.ToString();
            AuthorLabel.Text = entry.Author;
            DateLabel.Text = BoardText.Date(entry.Month, entry.Day);
            SubjectLabel.Text = entry.Subject;

            //the wire Highlight bit is dual-purpose: the GM "Hilight" affordance on public boards and the
            //"unread" marker on personal mail. Both render yellow. Selected wins and shows light blue. Both carry
            //meaning, so they stay literal; a plain row takes the theme's text colour.
            Paint(IdLabel);
            Paint(AuthorLabel);
            Paint(DateLabel);
            Paint(SubjectLabel);

            void Paint(UILabel label)
            {
                if (selected)
                    label.ForegroundColor = BoardPalette.SelectedText;
                else if (entry.IsHighlighted)
                    label.ForegroundColor = DialogPalette.Unread;
                else
                    label.SetForegroundRole(ThemeRoles.Text);
            }

            BackgroundColor = selected ? BoardPalette.RowSelectedFill : null;
        }
    }
}
