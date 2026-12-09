#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Controls.World.Popups.Boards;
using Brigid.Models;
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

/// <summary>A box of the left column of the Mail window: the Inbox, the Outbox (no board id) or a board.</summary>
internal sealed record MailBox(ushort? BoardId, string Name);

/// <summary>
///     The Mail window of the new HUD (BRIG-155), in Communicate mode: a large panel in place of the boards modal of the
///     classic HUDs. At the left, the boxes: Inbox, Outbox and the boards of the board list. At the right, the toolbar over
///     the post list, a post, or the form of a new post or a reply. The window is a <see cref="IBoardView" />: the world
///     screen fills it from the <c>Board</c> model and sends its actions, as for the modal, and it shares the panes and the
///     paging of the modal.
///     <para>
///         The Outbox is dimmed: no protocol sends the sent mail. A reply shows its original over the form; ^ hides it and V
///         shows it again. D is enabled for the mail, for the player's own post, and for a game master, who also has H on a
///         public board. A board or a post that the server sends opens the window (<see cref="OpenRequested" />); a board
///         list that comes while the window is closed does not.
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

    internal const string OUTBOX_TOOLTIP = "No server sends sent mail yet";

    private static readonly MailBox Inbox = new(0, "Inbox");
    private static readonly MailBox Outbox = new(null, "Outbox");

    private readonly Func<string> PlayerName;
    private readonly Func<bool> IsGameMaster;
    private readonly PostListPane ListPane;
    private readonly PostReadPane ReadPane;
    private readonly PostReadPane OriginalPane;
    private readonly PostComposePane ComposePane;

    private readonly TextButton UpButton;
    private readonly TextButton PrevButton;
    private readonly TextButton NextButton;
    private readonly TextButton HighlightButton;
    private readonly TextButton DeleteButton;
    private readonly TextButton ReplyButton;
    private readonly TextButton NewButton;
    private readonly TextButton CancelButton;
    private readonly TextButton OriginalButton;
    private readonly TextButton SendButton;
    private readonly UILabel FormTitle;

    private VirtualizedListView<MailBox, MailBoxRow>? BoxList;
    private List<MailBox> Boxes = [Inbox, Outbox];
    private MailLayout Layout = MainHudLayout.MailIn(0, 0);

    private MailView View = MailView.List;
    private BoxState Boxed;
    private MailOpenTarget Target;
    private bool IsOpen;
    private bool AllowHighlight;
    private bool IsMail;

    //the board whose list or post shows, or null before the server sends one in this open
    private ushort? Active;

    //R in the list asks for the post, and the reply opens when that post comes
    private short? ReplyWhenShown;

    //the post that the form replies to, or null for a new post; the player can hide it
    private BoardPost? Original;
    private bool OriginalHidden;
    private MailView FormReturn = MailView.List;

    public MailWindowControl(Func<string> playerName, Func<bool> isGameMaster)
    {
        Name = "mail_window";
        PlayerName = playerName;
        IsGameMaster = isGameMaster;

        ListPane = new PostListPane(Rectangle.Empty, showsPostId: false) { Name = "posts" };
        ListPane.PostActivated += RequestPost;
        ListPane.SelectionChanged += RefreshActions;
        ListPane.LoadMoreRequested += id => LoadMoreRequested?.Invoke(id);
        AddChild(ListPane);

        ReadPane = new PostReadPane(Rectangle.Empty) { Name = "post" };
        AddChild(ReadPane);

        OriginalPane = new PostReadPane(Rectangle.Empty) { Name = "original" };
        AddChild(OriginalPane);

        ComposePane = new PostComposePane(Rectangle.Empty, hudWindow: true) { Name = "form" };
        AddChild(ComposePane);

        UpButton = AddTool("up", "U", "Back to the list", GoUp);
        PrevButton = AddTool("previous", "<", "Previous", () => Step(forward: false));
        NextButton = AddTool("next", ">", "Next", () => Step(forward: true));
        HighlightButton = AddTool("highlight", "H", "Highlight the post", RaiseHighlight);
        DeleteButton = AddTool("delete", "D", "Delete", RaiseDelete);
        ReplyButton = AddTool("reply", "R", "Reply", Reply);
        NewButton = AddTool("new", "+", "New", () => ShowForm(null));
        CancelButton = AddTool("cancel", "X", "Cancel", CancelForm);
        OriginalButton = AddTool("original", "^", "Hide the original", ToggleOriginal);
        SendButton = AddTool("send", "Send", "Send", Submit);

        FormTitle = HudText.Label("form_title", ThemeRoles.TextTitle);
        AddChild(FormTitle);

        SetView(MailView.List);
    }

    // ── state the host and the tests read ──

    /// <inheritdoc />
    public ushort BoardId => Active ?? Inbox.BoardId!.Value;

    /// <summary>The boxes of the left column now.</summary>
    internal IReadOnlyList<MailBox> BoxesShownNow => Boxes;

    /// <summary>The box whose list or post shows, or null.</summary>
    internal ushort? SelectedBoardId => Active;

    internal bool ShowsList => View == MailView.List;

    internal bool ShowsPost => View == MailView.Read;

    internal bool ShowsForm => View == MailView.Compose;

    /// <summary>True while a reply shows its original over the form.</summary>
    internal bool OriginalShown => OriginalPane.Visible;

    internal string FormTitleText => FormTitle.Text;

    internal PostListPane Posts => ListPane;

    internal PostComposePane Form => ComposePane;

    /// <summary>The tool buttons that show now, from the left.</summary>
    internal IEnumerable<TextButton> ToolsShown => Tools.Where(tool => tool.Visible).OrderBy(tool => tool.X);

    internal IEnumerable<MailBoxRow> BoxRows => BoxList?.Children.OfType<MailBoxRow>().Where(row => row.Visible) ?? [];

    /// <summary>Binds the box rows now, as the next draw does.</summary>
    internal void BindRowsNow() => BoxList?.BindRowsNow();

    private IEnumerable<TextButton> Tools
        => [UpButton, PrevButton, NextButton, HighlightButton, DeleteButton, ReplyButton, NewButton, CancelButton, OriginalButton, SendButton];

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

        if (Boxed == BoxState.Shown)
            ApplyTarget();
        else
            AskForBoards();
    }

    /// <summary>The panel closed: the form gives up the keys, and the next open starts again.</summary>
    public void Closed()
    {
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
            MailOpenTarget.FirstBoard => Boxes.FirstOrDefault(box => box.BoardId is > 0)?.BoardId ?? Inbox.BoardId,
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

        Boxes = [Inbox, Outbox, ..boards.Where(board => board.BoardId != Inbox.BoardId).Select(board => new MailBox(board.BoardId, board.Name))];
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
        IsMail = isMail;
        Active = boardId;
        AllowHighlight = allowHighlight && !isMail;
        ReplyWhenShown = null;

        ListPane.SetPosts(boardId, posts, isMail, isMail ? Inbox.Name : boardName ?? "Board");
        SetView(MailView.List);
        BoxList?.Refresh();
        OpenRequested?.Invoke();
    }

    public void AppendPosts(List<MailEntry> posts) => ListPane.AppendEntries(posts);

    public void CancelPaging() => ListPane.CancelPaging();

    /// <summary>Shows a post; a post that R in the list asked for opens its reply.</summary>
    public void ShowPost(ushort boardId, bool isMail, BoardPost post)
    {
        IsMail = isMail;
        Active = boardId;
        ReadPane.SetPost(post);

        var reply = ReplyWhenShown == post.PostId;
        ReplyWhenShown = null;

        if (reply)
        {
            FormReturn = MailView.List;
            ShowForm(post);
        } else
            SetView(MailView.Read);

        BoxList?.Refresh();
        OpenRequested?.Invoke();
    }

    /// <summary>Removes a deleted post; a delete of the post that shows goes back to the list.</summary>
    public void RemovePost(short postId)
    {
        ListPane.RemoveEntry(postId);

        if ((View == MailView.Read) && (ReadPane.CurrentPostId == postId))
            GoUp();
    }

    public void ToggleHighlight(short postId) => ListPane.ToggleHighlight(postId);

    // ── views ──

    private void SetView(MailView view)
    {
        View = view;

        if (view != MailView.Compose)
        {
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
                var selected = ListPane.SelectedPost;
                PrevButton.TooltipLines = ButtonTooltip.Text("Previous page");
                NextButton.TooltipLines = ButtonTooltip.Text("Next page");
                PlaceTools(PrevButton, NextButton, AllowHighlight ? HighlightButton : null, DeleteButton, ReplyButton, NewButton);
                PrevButton.SetEnabled(true);
                HighlightButton.SetEnabled(selected is not null);
                DeleteButton.SetEnabled(selected is { } post && CanDelete(post.Author));
                ReplyButton.SetEnabled(selected is not null);

                break;
            }

            case MailView.Read:
                PrevButton.TooltipLines = ButtonTooltip.Text("Previous post");
                NextButton.TooltipLines = ButtonTooltip.Text("Next post");
                PlaceTools(UpButton, PrevButton, NextButton, DeleteButton, ReplyButton, NewButton);
                PrevButton.SetEnabled(ReadPane.EnablePrev);
                DeleteButton.SetEnabled(CanDelete(ReadPane.CurrentAuthor));
                ReplyButton.SetEnabled(true);

                break;

            case MailView.Compose:
                var tools = PlaceTools(CancelButton, Original is not null ? OriginalButton : null);
                SendButton.Visible = true;
                SendButton.SetBounds(MainHudLayout.MailSendIn(Layout.Toolbar));

                var titleX = MainHudLayout.MailToolAt(Layout.Toolbar, tools).X;
                FormTitle.SetBounds(new Rectangle(titleX, Layout.Toolbar.Y, Math.Max(0, SendButton.X - titleX), Layout.Toolbar.Height));

                break;
        }
    }

    //shows the tools from the left of the toolbar, and returns their count; a null tool is left out
    private int PlaceTools(params TextButton?[] tools)
    {
        var index = 0;

        foreach (var tool in tools)
        {
            if (tool is null)
                continue;

            tool.Visible = true;
            tool.SetBounds(MainHudLayout.MailToolAt(Layout.Toolbar, index++));
        }

        return index;
    }

    //D: the player's mail, the player's own post, or a game master
    private bool CanDelete(string author)
        => IsMail || IsGameMaster() || string.Equals(author, PlayerName(), StringComparison.OrdinalIgnoreCase);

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
            FormReturn = MailView.Read;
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
        if (original is null && (View != MailView.Compose))
            FormReturn = View;

        if (original is { } post)
        {
            OriginalPane.SetPost(post);
            ComposePane.Reset(IsMail, IsMail ? post.Author : PlayerName(), BoardText.ReplySubject(post.Subject));
            FormTitle.Text = "Reply";
        } else
        {
            ComposePane.Reset(IsMail, IsMail ? null : PlayerName());
            FormTitle.Text = IsMail ? "New Mail" : "New Post";
        }

        Original = original;
        OriginalHidden = false;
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
        OriginalButton.TooltipLines = ButtonTooltip.Text(OriginalHidden ? "Show the original" : "Hide the original");
    }

    private void CancelForm() => SetView((FormReturn == MailView.Read) && ReadPane.Current is not null ? MailView.Read : MailView.List);

    private void Submit()
    {
        if (ComposePane.CanSend)
            SubmitRequested?.Invoke(IsMail ? ComposePane.Recipient : null, ComposePane.Subject, ComposePane.Body);
    }

    // ── layout ──

    private TextButton AddTool(string name, string text, string tooltip, Action clicked)
    {
        var tool = new TextButton(text, MainHudLayout.MAIL_TOOL, MainHudLayout.MAIL_TOOL)
        {
            Name = name,
            TooltipLines = ButtonTooltip.Text(tooltip)
        };

        tool.Clicked += () => clicked();
        AddChild(tool);

        return tool;
    }

    protected override void LayOut(int width, int height)
    {
        Layout = MainHudLayout.MailIn(width, height);

        ListPane.SetBounds(Layout.Body);
        ReadPane.SetBounds(Layout.Body);
        PlaceForm();
        RefreshActions();

        //the box list holds the rows that fit its height, so a new height makes it again
        if (BoxList is not null && (BoxList.Height == Layout.Boxes.Height))
            return;

        if (BoxList is not null)
            RemoveChild(BoxList.Name);

        BoxList = new VirtualizedListView<MailBox, MailBoxRow>(
            Layout.Boxes,
            MainHudLayout.MAIL_ROW,
            NewBoxRow,
            (row, slot) => row.Bind(slot.Kind == VirtualRowKind.Item ? slot.Item : null, slot.Kind == VirtualRowKind.Item && (slot.Item.BoardId == Active)))
        {
            Name = "boxes"
        };

        AddChild(BoxList);
        BoxList.SetItems(Boxes);
    }

    //the reply's original over the form, or the form in the whole body
    private void PlaceForm()
    {
        var (original, form) = MainHudLayout.MailReplyIn(Layout.Body, OriginalPane.Visible);

        if (OriginalPane.Visible)
            OriginalPane.SetBounds(original);

        ComposePane.SetBounds(form);
    }

    private MailBoxRow NewBoxRow(int width, int index)
    {
        var row = new MailBoxRow(width, MainHudLayout.MAIL_ROW) { Name = $"box_{index}" };
        row.Clicked += SelectBox;

        //the Outbox says why it does nothing; the other boxes have no tooltip
        row.PointerEntered += _ =>
        {
            if (row.Box is { BoardId: null })
                ITooltipHost.Above(row)?.ShowTooltip(row, ButtonTooltip.Text(OUTBOX_TOOLTIP));
        };
        row.PointerLeft += _ => ITooltipHost.Above(row)?.HideTooltip(row);

        return row;
    }

    //a click on a box asks for its first page; the Outbox does nothing
    private void SelectBox(MailBox box)
    {
        if (box.BoardId is { } boardId)
            RequestBoard(boardId);
    }
}

/// <summary>
///     A box row of the Mail window: its name, with the selected fill while its list or post shows and the row hover colour
///     under the pointer. The Outbox shows in the disabled colour, with no hover. A click raises <see cref="Clicked" />.
/// </summary>
internal sealed class MailBoxRow : UIPanel
{
    private const int PAD = 4;

    private readonly UILabel Text;
    private bool Hovered;

    public MailBoxRow(int width, int height)
    {
        Width = width;
        Height = height;
        Visible = false;

        Text = HudText.Label("text", ThemeRoles.Text);
        Text.SetBounds(new Rectangle(PAD, 0, Math.Max(0, width - 2 * PAD), height));
        AddChild(Text);
    }

    /// <summary>The box that the row shows, or null.</summary>
    public MailBox? Box { get; private set; }

    /// <summary>True while the list or a post of the box shows.</summary>
    public bool IsSelected { get; private set; }

    /// <summary>True for the Outbox, which no server fills yet.</summary>
    public bool IsDimmed => Box is { BoardId: null };

    internal string TextShown => Text.Text;

    public event Action<MailBox>? Clicked;

    protected internal override Color? DrawnBackgroundColor
        => IsSelected ? ThemeColor(ThemeRoles.RowSelected)
            : Hovered && !IsDimmed ? ThemeColor(ThemeRoles.RowHover) : null;

    /// <summary>Shows a box, or hides the row for null.</summary>
    public void Bind(MailBox? box, bool selected)
    {
        Box = box;
        Visible = box is not null;
        IsSelected = selected;

        if (box is null)
            return;

        Text.Text = box.Name;
        Text.SetForegroundRole(IsDimmed ? ThemeRoles.TextDisabled : selected ? ThemeRoles.TextSelected : ThemeRoles.Text);
    }

    public override void OnMouseEnter() => Hovered = true;

    public override void OnMouseLeave() => Hovered = false;

    public override void ResetInteractionState()
    {
        Hovered = false;
        base.ResetInteractionState();
    }

    public override void OnClick(ClickEvent e)
    {
        if ((e.Button == MouseButton.Left) && Box is { } box)
            Clicked?.Invoke(box);

        e.Handled = true;
    }
}
