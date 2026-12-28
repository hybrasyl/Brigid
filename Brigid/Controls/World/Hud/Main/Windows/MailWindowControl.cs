#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Controls.World.Popups.Boards;
using Brigid.Models;
using Brigid.ViewModel;
using Chaos.Extensions.Common;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>The box that the Mail window shows when the board list comes (BRIG-155).</summary>
internal enum MailOpenTarget
{
    /// <summary>The window keeps what it shows.</summary>
    None,

    /// <summary>The mailbox (W, the Mail button, the mail box of the top bar).</summary>
    Inbox,

    /// <summary>The first board of the list (F7).</summary>
    FirstBoard
}

/// <summary>
///     A box of the left column of the Mail window: the Inbox, the Outbox (no board id when the server sends no sent mail)
///     or a board.
/// </summary>
internal sealed record MailBox(ushort? BoardId, string Name);

/// <summary>
///     A form that was not sent: a mail or a post that the player wrote, which the window kept when it closed or when a list
///     or a post took its place, or a new mail of the Diary's M (not <paramref name="Written" />: a close drops it, because
///     the Diary keeps its text). It opens again when the list of its box shows: a post on its world server
///     (<paramref name="Server" />), whose board ids it names, and a mail on any server. <paramref name="Title" /> is the
///     form's title, or null for the title of a new form.
/// </summary>
internal sealed record UnsentForm(
    ushort? BoardId,
    bool IsMail,
    string? Recipient,
    string Subject,
    string Body,
    BoardPost? Original,
    bool Written,
    string? Title,
    string Server);

/// <summary>
///     The Mail window of the new HUD (BRIG-155), in Communicate mode: a large panel in place of the boards modal of the
///     retail layouts. At the left, the boxes: Inbox, Outbox and the boards of the board list. At the right, the toolbar over
///     the post list, a post, or the form of a new post or a reply. The window is a <see cref="IBoardView" />: the world
///     screen fills it from the <c>Board</c> model and sends its actions, as for the modal, and it shares the panes and the
///     paging of the modal.
///     <para>
///         The Outbox opens the sent mail of a server that lists it as a board (Hybrasyl's board 65534), and is dimmed on a
///         server that does not. A reply shows its original over the form; ^ hides it and V shows it again. X closes the
///         form, and a form with text waits for the list of its box (a box can have more than one); D in the form discards
///         it. In the list and in a post, D is enabled for the mail, for the player's own post, and for a game master, who
///         also has H on a public board. A board or a post that the server sends opens the window
///         (<see cref="OpenRequested" />); a board list that comes while the window is closed does not.
///     </para>
/// </summary>
internal sealed class MailWindowControl : HudWindowContent, IBoardView
{
    private enum MailView
    {
        List,
        Read,
        Compose
    }

    //the boxes: not asked for in this open, asked for, or shown
    private enum BoxState
    {
        None,
        Asked,
        Shown
    }

    internal const string OUTBOX_TOOLTIP = "This server sends no sent mail";

    /// <summary>The form title of a new mail whose text (a Diary journal or note) was cut to the most of a body.</summary>
    internal const string CUT_MAIL_TITLE = "New Mail (the text is cut to 10,000 characters)";

    /// <summary>The board of the sent mail on Hybrasyl: the Outbox opens it, and F7 does not.</summary>
    internal const ushort SENT_MAIL_BOARD_ID = 65534;

    //the caret of Comic Shanns touches the top border of a Small button
    internal const int CARET_DROP = 1;

    private static readonly MailBox Inbox = new(Board.MAIL_BOARD_ID, "Inbox");
    private static readonly MailBox NoOutbox = new(null, "Outbox");
    private static readonly MailBox Outbox = new(SENT_MAIL_BOARD_ID, "Outbox");

    private readonly Func<string> PlayerName;
    private readonly Func<bool> IsGameMaster;
    private readonly Func<string> Server;
    private readonly PostListPane ListPane;
    private readonly PostReadPane ReadPane;
    private readonly PostReadPane OriginalPane;
    private readonly PostComposePane ComposePane;
    private readonly DividerLine ReplyDivider;

    private readonly TextButton UpButton;
    private readonly TextButton PrevButton;
    private readonly TextButton NextButton;
    private readonly TextButton HighlightButton;
    private readonly TextButton DeleteButton;
    private readonly TextButton ReplyButton;
    private readonly TextButton NewButton;
    private readonly TextButton CancelButton;
    private readonly TextButton DiscardButton;
    private readonly TextButton OriginalButton;
    private readonly TextButton SendButton;
    private readonly UILabel FormTitle;

    private VirtualizedListView<MailBox, HudTextRow<MailBox>>? BoxList;
    private List<MailBox> Boxes = [Inbox, NoOutbox];
    private MailLayout Layout = MainHudLayout.MailIn(0, 0);

    private MailView View = MailView.List;
    private BoxState Boxed;
    private MailOpenTarget Target;
    private bool AllowHighlight;
    private bool IsMail;

    //the board whose list or post shows, or null before the server sends one in this open
    private ushort? Active;

    //R in the list asks for the post, and the reply opens when that post comes
    private short? ReplyWhenShown;

    //the forms that wait for the list of their box, oldest first (WaitsFor). A box can have more than one, and its list
    //opens the oldest
    private readonly List<UnsentForm> Drafts = [];

    //the forms of the sends that wait for their answers, oldest first: the server answers in order, and a refused send
    //keeps its form
    private readonly Queue<UnsentForm> SendingForms = new();

    //true while the form that shows is the form of the last send: a list, a post or another form ends it
    private bool SentFormShows;

    //the texts that the form opened with: a form with other texts, or a form that the player wrote before (a kept form),
    //has text that a close keeps
    private (string Recipient, string Subject, string Body) FormOpenedWith;
    private bool FormWritten;

    //the post that the form replies to, or null for a new post; the player can hide it
    private BoardPost? Original;
    private bool OriginalHidden;
    private MailView FormReturn = MailView.List;

    /// <param name="playerName">The player's name.</param>
    /// <param name="isGameMaster">True for a game master.</param>
    /// <param name="server">
    ///     The world server now. A world transfer changes it: a kept post opens again only on its server, whose board ids it
    ///     names.
    /// </param>
    public MailWindowControl(Func<string> playerName, Func<bool> isGameMaster, Func<string> server)
    {
        Name = "mail_window";
        PlayerName = playerName;
        IsGameMaster = isGameMaster;
        Server = server;

        ListPane = new PostListPane(Rectangle.Empty, showsPostId: false) { Name = "posts" };
        ListPane.PostActivated += RequestPost;
        ListPane.SelectionChanged += RefreshActions;
        ListPane.LoadMoreRequested += id => LoadMoreRequested?.Invoke(id);
        AddChild(ListPane);

        ReadPane = new PostReadPane(Rectangle.Empty, slots: true) { Name = "post" };
        AddChild(ReadPane);

        OriginalPane = new PostReadPane(Rectangle.Empty, slots: true) { Name = "original" };
        AddChild(OriginalPane);

        ComposePane = new PostComposePane(Rectangle.Empty, hudWindow: true) { Name = "form" };
        AddChild(ComposePane);

        ReplyDivider = new DividerLine(Rectangle.Empty) { Name = "reply_divider", Visible = false };
        AddChild(ReplyDivider);

        UpButton = HudText.Tool(this, "up", "U", "Back to the list", GoUp);
        PrevButton = HudText.Tool(this, "previous", "<", "Previous", () => Step(forward: false));
        NextButton = HudText.Tool(this, "next", ">", "Next", () => Step(forward: true));
        HighlightButton = HudText.Tool(this, "highlight", "H", "Highlight the post", RaiseHighlight);
        DeleteButton = HudText.Tool(this, "delete", "D", "Delete", RaiseDelete);
        ReplyButton = HudText.Tool(this, "reply", "R", "Reply", Reply);
        NewButton = HudText.Tool(this, "new", "+", "New", () => ShowForm(null));
        CancelButton = HudText.Tool(this, "cancel", "X", "Close the form (it opens again with its box)", CancelForm);
        DiscardButton = HudText.Tool(this, "discard", "D", "Discard the form", DiscardForm);
        OriginalButton = HudText.Tool(this, "original", "^", "Hide the original", ToggleOriginal);
        SendButton = HudText.Tool(this, "send", "Send", "Send", Submit);

        FormTitle = HudText.Label("form_title", ThemeRoles.TextTitle);
        AddChild(FormTitle);

        SetView(MailView.List);
    }

    // ── state the host and the tests read ──

    /// <inheritdoc />
    public ushort BoardId => Active ?? Inbox.BoardId!.Value;

    public bool IsOpen { get; private set; }

    public bool IsSending
    {
        get;
        private set
        {
            field = value;
            RefreshActions();
        }
    }

    /// <summary>The boxes of the left column now.</summary>
    internal IReadOnlyList<MailBox> BoxesShownNow => Boxes;

    /// <summary>The box whose list or post shows, or null.</summary>
    internal ushort? SelectedBoardId => Active;

    internal bool ShowsList => View == MailView.List;

    internal bool ShowsPost => View == MailView.Read;

    internal bool ShowsForm => View == MailView.Compose;

    /// <summary>True while a reply shows its original over the form.</summary>
    internal bool OriginalShown => OriginalPane.Visible;

    /// <summary>The line between a reply's original and the reply bar, or null while it does not show.</summary>
    internal Rectangle? ReplyDividerShown => ReplyDivider.Visible ? ReplyDivider.Bounds : null;

    internal string FormTitleText => FormTitle.Text;

    internal PostListPane Posts => ListPane;

    internal PostComposePane Form => ComposePane;

    /// <summary>The tool buttons that show now, from the left.</summary>
    internal IEnumerable<TextButton> ToolsShown => Tools.Where(tool => tool.Visible).OrderBy(tool => tool.X);

    internal IEnumerable<HudTextRow<MailBox>> BoxRows => BoxList?.Children.OfType<HudTextRow<MailBox>>().Where(row => row.Visible) ?? [];

    /// <summary>Binds the box rows now, as the next draw does.</summary>
    internal void BindRowsNow() => BoxList?.BindRowsNow();

    private IEnumerable<TextButton> Tools
        => [UpButton, PrevButton, NextButton, HighlightButton, DeleteButton, ReplyButton, NewButton, CancelButton, DiscardButton, OriginalButton, SendButton];

    // ── events ──

    public event ViewBoardHandler? BoardSelected;
    public event ViewPostHandler? PostSelected;
    public event StepPostHandler? StepRequested;
    public event DeletePostHandler? DeleteRequested;
    public event HighlightPostHandler? HighlightRequested;
    public event LoadMorePostsHandler? LoadMoreRequested;
    public event SubmitPostHandler? SubmitRequested;

    /// <summary>The window needs the board list, for its boxes or for the box that it opens on.</summary>
    public event Action? BoardListRequested;

    /// <summary>The server sent a board or a post: the host opens the panel, or keeps it open.</summary>
    public event Action? OpenRequested;

    // ── the panel ──

    /// <summary>
    ///     The panel opened. With nothing from the server yet, the window opens on the Inbox. It asks for the board list for
    ///     its boxes.
    /// </summary>
    public void Opened()
    {
        IsOpen = true;

        if (Active is null && (Target == MailOpenTarget.None))
            Target = MailOpenTarget.Inbox;

        GoToTarget();
    }

    /// <summary>
    ///     The panel closed: the form gives up the keys, and the next open starts again. A form with text that was not sent is
    ///     kept with the forms that wait, and opens again when the list of its box shows. A new mail of the Diary's M that
    ///     did not open is dropped. A form whose send waits for its answer is not kept: a refused send keeps it, so a sent
    ///     mail does not come back. The close ends the wait for the answer, so Send works at the next open, also when the
    ///     answer does not come. A scroll-back page that was asked for is forgotten.
    /// </summary>
    public void Closed()
    {
        KeepShownForm();
        Drafts.RemoveAll(draft => !draft.Written);
        IsSending = false;

        ListPane.CancelPaging();
        IsOpen = false;
        Active = null;
        Boxed = BoxState.None;
        Target = MailOpenTarget.None;
        ReplyWhenShown = null;
        SetView(MailView.List);
        BoxList?.Refresh();
    }

    /// <summary>Opens the window on <paramref name="target" />: F7 on the first board, the mail box of the top bar on the Inbox.</summary>
    public void OpenOn(MailOpenTarget target)
    {
        Target = target;
        GoToTarget();
    }

    /// <summary>
    ///     Opens a new mail with <paramref name="subject" /> and <paramref name="body" /> (the M of the Diary window), when the
    ///     Inbox shows: the host opens the window after the call, or the window is open. The recipient is empty. A mail that
    ///     is not sent (the mail form that shows, a mail that waits, or a mail whose send waits for its answer) is not
    ///     replaced: the method returns false, and the player sends or cancels that mail first. A post that shows waits for
    ///     the list of its board.
    /// </summary>
    public bool OpenWithDraft(string subject, string body)
    {
        if (HasUnsentMail)
            return false;

        //only the M of the Diary makes a form that the player did not write: it replaces the last one
        Drafts.RemoveAll(draft => !draft.Written);
        Drafts.Add(new UnsentForm(Inbox.BoardId, IsMail: true, Recipient: null, subject, body, Original: null, Written: false, Title: null, Server()));
        Target = MailOpenTarget.Inbox;

        if (IsOpen)
            GoToTarget();

        return true;
    }

    /// <summary>
    ///     A form with text that is not sent: the form that shows, a form that waits for the list of its box (also a post of
    ///     another world server, which the exit drops too), or a form whose send waits for its answer. An exit asks before it
    ///     drops one. A send whose wait X or a close ended does not count, so an answer that does not come does not make
    ///     each exit ask; a refusal that comes later keeps its form.
    /// </summary>
    internal bool HasUnsentForm
        => Drafts.Any(draft => draft.Written) || ShowsFormWithText || (IsSending && (SendingForms.Count > 0));

    private bool HasUnsentMail
        => Drafts.Any(draft => draft.Written && draft.IsMail) || (ShowsFormWithText && IsMail) || (IsSending && SendingForms.Any(form => form.IsMail));

    private bool ShowsFormWithText => (View == MailView.Compose) && FormHasText();

    //the key of the mailbox in the forms that wait
    private const ushort MAIL_BOX = Board.MAIL_BOARD_ID;

    /// <summary>The number of forms that the player wrote that wait for the list of <paramref name="box" /> on this server.</summary>
    internal int DraftsFor(MailBox box)
        => box.BoardId is { } boardId ? Drafts.Count(draft => draft.Written && WaitsFor(draft, boardId)) : 0;

    //a form with text that a list, a post, a close or X takes the place of waits for the list of its box; a form whose
    //send waits for its answer does not
    private void KeepShownForm()
    {
        if (ShowsFormWithText && !SentFormShows)
            Drafts.Add(KeepForm());
    }

    //true when form waits for the list of box: a mail for the mailbox on any server, a post for its board on its world
    //server (the next server's board 3 is another board)
    private bool WaitsFor(UnsentForm form, ushort box)
        => form.IsMail ? box == MAIL_BOX : (form.BoardId == box) && (form.Server == Server());

    //the target box now, or when the board list comes
    private void GoToTarget()
    {
        if (Boxed == BoxState.Shown)
            ApplyTarget();
        else
            AskForBoards();
    }

    private void AskForBoards()
    {
        if (Boxed != BoxState.None)
            return;

        Boxed = BoxState.Asked;
        BoardListRequested?.Invoke();
    }

    private void ApplyTarget()
    {
        var target = Target;
        Target = MailOpenTarget.None;

        ushort? boardId = target switch
        {
            MailOpenTarget.Inbox => Inbox.BoardId,
            MailOpenTarget.FirstBoard => Boxes.FirstOrDefault(box => box.BoardId is > 0 and not SENT_MAIL_BOARD_ID)?.BoardId ?? Inbox.BoardId,
            _ => null
        };

        if (boardId is { } id)
            RequestBoard(id);
    }

    // ── IBoardView ──

    public bool IsPagingFor(ushort boardId) => ListPane.IsPagingFor(boardId);

    public bool IsListing(ushort boardId) => IsOpen && (View == MailView.List) && ListPane.IsShowing(boardId);

    /// <summary>
    ///     The boxes: Inbox, Outbox, then the boards. The mailbox of the list is the Inbox. A list that comes while the window
    ///     is closed (the player closed it before the reply) shows nothing, and the method returns false.
    /// </summary>
    public bool ShowBoardIndex(List<(ushort BoardId, string Name)> boards)
    {
        if (!IsOpen)
            return false;

        //the board of the sent mail is the Outbox, not a box of its own
        Boxes =
        [
            Inbox,
            boards.Any(board => board.BoardId == SENT_MAIL_BOARD_ID) ? Outbox : NoOutbox,
            ..boards.Where(board => board.BoardId is not (Board.MAIL_BOARD_ID or SENT_MAIL_BOARD_ID)).Select(board => new MailBox(board.BoardId, board.Name))
        ];
        Boxed = BoxState.Shown;
        BoxList?.SetItems(Boxes, resetScroll: false);
        ApplyTarget();

        return true;
    }

    public void ShowPostList(
        ushort boardId,
        string? boardName,
        List<MailEntry> posts,
        bool isMail,
        bool allowHighlight)
    {
        KeepShownForm();

        //the list after an accepted send ends the send
        if (SendingForms.Count == 0)
            IsSending = false;

        //Hybrasyl sends the sent mail as a board; it is mail, with no New, Reply or H (the server refuses them there)
        IsMail = isMail || (boardId == SENT_MAIL_BOARD_ID);
        Active = boardId;
        AllowHighlight = allowHighlight && !IsMail;
        ReplyWhenShown = null;

        ListPane.SetPosts(boardId, posts, IsMail, boardId == SENT_MAIL_BOARD_ID ? Outbox.Name : IsMail ? Inbox.Name : boardName ?? "Board");
        SetView(MailView.List);
        BoxList?.Refresh();
        OpenRequested?.Invoke();

        //the oldest form that waits for this box opens again, only on its server
        var box = IsMail ? MAIL_BOX : boardId;

        if ((boardId != SENT_MAIL_BOARD_ID) && Drafts.Find(waiting => WaitsFor(waiting, box)) is { } draft)
        {
            Drafts.Remove(draft);
            OpenForm(draft.Original, draft.IsMail ? draft.Recipient : PlayerName(), draft.Subject, draft.Body, draft.Title, draft.Written);
        }
    }

    public void AppendPosts(List<MailEntry> posts) => ListPane.AppendEntries(posts);

    public void ForgetLists()
    {
        Boxes = [Inbox, NoOutbox];
        BoxList?.SetItems(Boxes);
        ListPane.Clear();
    }

    public void CancelPaging() => ListPane.CancelPaging();

    /// <summary>Shows a post; a post that R in the list asked for opens its reply.</summary>
    public void ShowPost(ushort boardId, bool isMail, BoardPost post)
    {
        KeepShownForm();
        IsMail = isMail || (boardId == SENT_MAIL_BOARD_ID);
        Active = boardId;
        ReadPane.SetPost(post);

        var reply = ReplyWhenShown == post.PostId;
        ReplyWhenShown = null;

        if (reply)
            ShowForm(post);
        else
            SetView(MailView.Read);

        BoxList?.Refresh();
        OpenRequested?.Invoke();
    }

    /// <summary>Removes a deleted post; a delete of the post that shows goes back to the list.</summary>
    public void RemovePost(ushort boardId, short postId)
    {
        ListPane.RemoveEntry(boardId, postId);

        if ((View == MailView.Read) && (Active == boardId) && (ReadPane.CurrentPostId == postId))
            GoUp();
    }

    public void ToggleHighlight(ushort boardId, short postId)
    {
        ListPane.ToggleHighlight(boardId, postId);
    }

    // ── views ──

    private void SetView(MailView view)
    {
        View = view;

        if (view != MailView.Compose)
        {
            SentFormShows = false;
            Original = null;
            ComposePane.ClearFocus();
        }

        ListPane.Visible = view == MailView.List;
        ReadPane.Visible = view == MailView.Read;
        ComposePane.Visible = view == MailView.Compose;
        OriginalPane.Visible = Original is not null && !OriginalHidden;

        PlaceForm();
        RefreshActions();
    }

    //the tool buttons of the view, from the left, and their states: one place, so a view shows no action that it cannot do
    private void RefreshActions()
    {
        foreach (var tool in Tools)
            tool.Visible = false;

        FormTitle.Visible = View == MailView.Compose;

        switch (View)
        {
            case MailView.List:
            {
                //before the first list of the open, no box is known, so no action can name one
                var listed = Active is not null;
                var selected = ListPane.SelectedPost;
                PrevButton.TooltipLines = ButtonTooltip.Text("Previous page");
                NextButton.TooltipLines = ButtonTooltip.Text("Next page");
                PlaceTools(PrevButton, NextButton, AllowHighlight ? HighlightButton : null, DeleteButton, Writable(ReplyButton), Writable(NewButton));
                PrevButton.SetEnabled(listed);
                NextButton.SetEnabled(listed);
                NewButton.SetEnabled(listed);
                HighlightButton.SetEnabled(listed && selected is not null);
                DeleteButton.SetEnabled(listed && selected is { } post && CanDelete(post.Author));
                ReplyButton.SetEnabled(listed && selected is not null);

                break;
            }

            case MailView.Read:
                PrevButton.TooltipLines = ButtonTooltip.Text("Previous post");
                NextButton.TooltipLines = ButtonTooltip.Text("Next post");
                PlaceTools(UpButton, PrevButton, NextButton, DeleteButton, Writable(ReplyButton), Writable(NewButton));
                PrevButton.SetEnabled(ReadPane.EnablePrev);
                NextButton.SetEnabled(true);
                NewButton.SetEnabled(true);
                DeleteButton.SetEnabled(CanDelete(ReadPane.CurrentAuthor));
                ReplyButton.SetEnabled(true);

                break;

            case MailView.Compose:
                //the bar of the reply is above the form: under the original's divider, else in the toolbar's row
                var bar = ReplyLayout.Bar;
                var tools = HudText.PlaceTools(bar, fromRight: false, CancelButton, DiscardButton, Original is not null ? OriginalButton : null);

                //the form of a send that waits for its answer is not discarded: a refused send keeps it
                DiscardButton.SetEnabled(!SentFormShows);
                SendButton.Visible = true;
                SendButton.SetEnabled(!IsSending);
                SendButton.SetBounds(MainHudLayout.MailSendIn(bar));

                var titleX = MainHudLayout.ToolAt(bar, tools).X;
                FormTitle.SetBounds(new Rectangle(titleX, bar.Y, Math.Max(0, SendButton.X - titleX), bar.Height));

                break;
        }
    }

    private int PlaceTools(params TextButton?[] tools) => HudText.PlaceTools(Layout.Toolbar, fromRight: false, tools);

    //R and +: not in the Outbox, where nothing can be sent
    private TextButton? Writable(TextButton tool) => Active == SENT_MAIL_BOARD_ID ? null : tool;

    private MailReplyLayout ReplyLayout => MainHudLayout.MailReplyIn(Layout, OriginalPane.Visible);

    //D: the player's mail, the player's own post, or a game master
    private bool CanDelete(string author)
        => IsMail || IsGameMaster() || author.EqualsI(PlayerName());

    // ── actions ──

    private void RequestBoard(ushort boardId)
    {
        ReplyWhenShown = null;
        BoardSelected?.Invoke(boardId);
    }

    private void RequestPost(short postId)
    {
        ReplyWhenShown = null;
        PostSelected?.Invoke(postId);
    }

    private void Step(bool forward)
    {
        if (View == MailView.List)
            ListPane.Page(forward);
        else if (View == MailView.Read)
            StepRequested?.Invoke(ReadPane.CurrentPostId, forward);
    }

    private void GoUp()
    {
        if (ListPane.IsShowing(BoardId))
            SetView(MailView.List);
        else
            RequestBoard(BoardId);
    }

    private void RaiseHighlight()
    {
        if (ListPane.SelectedPostId is { } postId)
            HighlightRequested?.Invoke(postId);
    }

    private void RaiseDelete()
    {
        var postId = View == MailView.Read ? ReadPane.CurrentPostId : ListPane.SelectedPostId;

        if (postId is { } id)
            DeleteRequested?.Invoke(id);
    }

    //R: the reply opens under the post that shows; in the list, the window asks for the selected post first
    private void Reply()
    {
        if ((View == MailView.Read) && ReadPane.Current is { } post)
        {
            ShowForm(post);

            return;
        }

        if (ListPane.SelectedPostId is { } postId)
        {
            RequestPost(postId);
            ReplyWhenShown = postId;
        }
    }

    /// <summary>
    ///     Opens the form: a reply to <paramref name="original" />, or a new post or mail for null. The reply's subject is
    ///     "Re: " and the original's; a mail reply goes to the original's author.
    /// </summary>
    private void ShowForm(BoardPost? original)
    {
        if (original is { } post)
            OpenForm(post, IsMail ? post.Author : PlayerName(), BoardText.ReplySubject(post.Subject), string.Empty);
        else
            OpenForm(null, IsMail ? null : PlayerName(), string.Empty, string.Empty);
    }

    //the form with its texts: a new form, a new mail of the Diary, or a form that was kept. The party is the recipient of
    //a mail, or the author of a board post. A kept form keeps its title, and stays a form that the player wrote
    private void OpenForm(BoardPost? original, string? party, string subject, string body, string? title = null, bool written = false)
    {
        //X goes back to the view that the form opened from
        if (View != MailView.Compose)
            FormReturn = View;

        if (original is { } post)
            OriginalPane.SetPost(post);

        ComposePane.Reset(IsMail, party, subject, body, newMail: original is null);
        FormTitle.Text = title ?? (original is not null ? "Reply" : !IsMail ? "New Post" : ComposePane.BodyWasCut ? CUT_MAIL_TITLE : "New Mail");
        FormOpenedWith = (ComposePane.Recipient, ComposePane.Subject, ComposePane.Body);
        FormWritten = written;
        Original = original;
        OriginalHidden = false;

        //the form that shows now is not the form of a send
        SentFormShows = false;
        ShowOriginalButton();
        SetView(MailView.Compose);
    }

    private void ToggleOriginal()
    {
        OriginalHidden = !OriginalHidden;
        ShowOriginalButton();
        SetView(MailView.Compose);
    }

    //^ hides the original, V shows it again
    private void ShowOriginalButton()
    {
        OriginalButton.SetText(OriginalHidden ? "V" : "^");
        OriginalButton.TextDrop = OriginalHidden ? 0 : CARET_DROP;
        OriginalButton.TooltipLines = ButtonTooltip.Text(OriginalHidden ? "Show the original" : "Hide the original");
    }

    //X: a form with text waits for the list of its box, so the player can read the box and lose nothing. X ends the
    //wait for the answer of a send, as a close does, so an answer that does not come does not keep Send off
    private void CancelForm()
    {
        KeepShownForm();
        IsSending = false;
        GoBackFromForm();
        BoxList?.Refresh();
    }

    //D: the form is dropped
    private void DiscardForm() => GoBackFromForm();

    //back to the view that the form opened from
    private void GoBackFromForm() => SetView((FormReturn == MailView.Read) && ReadPane.Current is not null ? MailView.Read : MailView.List);

    //the player wrote in the form: a text that is not the text that the form opened with (a reply fills its subject and
    //its recipient, and the Diary's M its subject and its body), or a form that the player wrote before
    private bool FormHasText()
        => FormWritten || ((ComposePane.Recipient, ComposePane.Subject, ComposePane.Body) != FormOpenedWith);

    private UnsentForm KeepForm()
        => new(Active, IsMail, IsMail ? ComposePane.Recipient : null, ComposePane.Subject, ComposePane.Body, Original, Written: true, FormTitle.Text, Server());

    public void SendStarted()
    {
        SendingForms.Enqueue(KeepForm());
        SentFormShows = true;
        IsSending = true;
    }

    public bool SendAnswered(bool accepted)
    {
        SendingForms.TryDequeue(out var form);

        //the form that shows is the form of the last send, so it is the form of this send only when no later send waits
        var later = SendingForms.Count > 0;
        var shows = IsOpen && SentFormShows && !later;

        //an accepted send whose form shows ends when the list of its board shows; else it ends at once
        if (accepted && shows)
            return true;

        //a later send still waits for its answer
        if (!later)
        {
            SentFormShows = false;
            IsSending = false;
        }

        //a refused send keeps its form: in the window while it shows, else with the forms that wait
        if (!accepted && (form is not null) && !shows)
        {
            Drafts.Add(form);
            BoxList?.Refresh();
        }

        return false;
    }

    private void Submit()
    {
        if (!IsSending && ComposePane.CanSend)
            SubmitRequested?.Invoke(IsMail ? ComposePane.Recipient : null, ComposePane.Subject, ComposePane.Body);
    }

    // ── layout ──

    protected override void LayOut(int width, int height)
    {
        Layout = MainHudLayout.MailIn(width, height);

        ListPane.SetBounds(Layout.Body);
        ReadPane.SetBounds(Layout.Body);
        PlaceForm();
        RefreshActions();

        if (BoxList is not null)
        {
            BoxList.SetBounds(Layout.Boxes);

            return;
        }

        BoxList = new VirtualizedListView<MailBox, HudTextRow<MailBox>>(
            Layout.Boxes,
            MainHudLayout.WINDOW_ROW,
            NewBoxRow,
            BindBoxRow)
        {
            Name = "boxes"
        };

        AddChild(BoxList);
        BoxList.SetItems(Boxes);
    }

    //the reply's original and its divider over the reply bar and the form, or the form in the whole body
    private void PlaceForm()
    {
        var reply = ReplyLayout;

        if (OriginalPane.Visible)
            OriginalPane.SetBounds(reply.Original);

        ReplyDivider.Visible = OriginalPane.Visible;
        ReplyDivider.SetBounds(reply.Divider);
        ComposePane.SetBounds(reply.Form);
    }

    //the box of the list or the post that shows is selected (an Outbox with no board id never is); an Outbox with no
    //board id is dimmed: the server sends no sent mail
    private void BindBoxRow(HudTextRow<MailBox> row, VirtualRow<MailBox> slot)
    {
        var box = slot.Kind == VirtualRowKind.Item ? slot.Item : null;
        //a box with forms that wait says so
        var name = box is null ? string.Empty : BoxLabel(box.Name, DraftsFor(box));
        row.Bind(box, name, Active is { } active && (box?.BoardId == active), box is { BoardId: null });
    }

    /// <summary>The text of a box row: its name, and the number of forms that wait for it.</summary>
    internal static string BoxLabel(string name, int drafts) => drafts switch
    {
        0 => name,
        1 => $"{name} (draft)",
        _ => $"{name} ({drafts} drafts)"
    };

    private HudTextRow<MailBox> NewBoxRow(int width, int index)
    {
        var row = new HudTextRow<MailBox>(width, MainHudLayout.WINDOW_ROW) { Name = $"box_{index}" };
        row.Clicked += SelectBox;

        //an Outbox with no board id says why it does nothing; the other boxes have no tooltip
        row.PointerEntered += _ =>
        {
            if (row.Item is { BoardId: null })
                ITooltipHost.Above(row)?.ShowTooltip(row, ButtonTooltip.Text(OUTBOX_TOOLTIP));
        };
        row.PointerLeft += _ => ITooltipHost.Above(row)?.HideTooltip(row);

        return row;
    }

    //a click on a box asks for its first page; an Outbox with no board id does nothing
    private void SelectBox(MailBox box)
    {
        if (box.BoardId is { } boardId)
            RequestBoard(boardId);
    }
}
