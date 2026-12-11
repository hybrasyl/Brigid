#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.LobbyLogin;

/// <summary>
///     The base of the lobby's server lists (BRIG-217, BRIG-218): a themed primitive modal with a scrolled list of rows. It
///     reads no legacy art. <see cref="WorldSelectControl" /> lists the worlds of the server table, and
///     <see cref="SavedServersControl" /> the saved lobby servers.
///     <para>
///         Each row has a name, a second column (the detail) and an optional "Current" mark. The row under the pointer has
///         the <see cref="ThemeRoles.RowHover" /> fill, and the key selection has the <see cref="ThemeRoles.RowSelected" />
///         fill. Up and Down move the selection, and Enter picks it; a key that the OS repeats does not pick, so a held Enter
///         from a form under the list does not pick a row. The height fits the rows up to <see cref="MAX_ROWS" />, and a
///         longer list scrolls. A subclass decides what a click, a double click and a pick do.
///     </para>
/// </summary>
public abstract class ServerListModal : CenteredModalPanel
{
    private const int PANEL_W = 400;

    /// <summary>The width of a bottom bar button.</summary>
    protected const int ACTION_W = 64;

    /// <summary>The height of a row.</summary>
    internal const int ROW_H = 20;

    /// <summary>The most rows that show; a longer list scrolls.</summary>
    internal const int MAX_ROWS = 10;

    /// <summary>The width of the name column; the detail takes the rest of the row.</summary>
    internal const int NAME_W = 110;

    /// <summary>The width of the mark of the current server, at the right end of its row.</summary>
    internal const int MARK_W = 56;

    internal const string CURRENT_MARK = "Current";

    //the space above and below the list
    private const int LIST_GAP = 4;

    /// <summary>The rows that the list shows, in the order of the subclass's items.</summary>
    private protected IReadOnlyList<Row> Rows { get; private set; } = [];

    /// <summary>The list of the rows. Internal for the tests.</summary>
    internal VirtualizedListView<Row, ServerRow> List { get; }

    internal TextButton CancelButton { get; }

    protected ServerListModal(string title, string name)
        //the list is a child of the lobby root, not of the menu, so it sets the theme itself
        : base(title, PANEL_W, 0, useTheme: true)
    {
        Name = name;
        IsModal = true;

        //Cancel says what the close does
        CloseButton.Visible = false;
        CancelButton = AddBottomBarButton("Cancel", ACTION_W, CloseByPlayer, "cancel");

        List = new VirtualizedListView<Row, ServerRow>(
            Rectangle.Empty,
            ROW_H,
            (rowWidth, index) => NewRow(rowWidth, index),
            static (row, slot) => row.Bind(slot))
        {
            Name = "list",
            Selectable = true
        };

        List.SelectionChanged += _ => OnSelectionChanged();

        AddChild(List);
        FitRows();
    }

    /// <summary>The index of the selected row, or -1.</summary>
    internal int SelectedIndex => List.SelectedIndex;

    /// <summary>True when <paramref name="index" /> is a row of the list.</summary>
    protected bool IsRow(int index) => (index >= 0) && (index < Rows.Count);

    /// <summary>Sets the rows, fits the height to them, and selects the row at <paramref name="select" /> when it is a row.</summary>
    private protected void SetRows(IReadOnlyList<Row> rows, int select)
    {
        Rows = rows;
        FitRows();
        List.SetItems(Rows);
        List.SetSelectedIndex(IsRow(select) ? select : -1);
        List.EnsureVisible(List.SelectedIndex);
        OnSelectionChanged();
    }

    /// <summary>Selects the row at <paramref name="index" />, as a click does.</summary>
    protected void Select(int index)
    {
        if (!IsRow(index))
            return;

        List.SetSelectedIndex(index);
        OnSelectionChanged();
    }

    /// <summary>The selection changed: by a key, a click or new rows.</summary>
    protected virtual void OnSelectionChanged() { }

    /// <summary>A left click on the row at <paramref name="index" />.</summary>
    protected abstract void OnRowClicked(int index);

    /// <summary>A left double click on the row at <paramref name="index" />. The click before it came first.</summary>
    protected virtual void OnRowDoubleClicked(int index) { }

    /// <summary>Picks the row at <paramref name="index" />: Enter, or the subclass's own pick.</summary>
    internal abstract void Pick(int index);

    //the panel is as tall as the rows, up to MAX_ROWS, and the list fills the content
    private void FitRows()
    {
        var rows = Math.Clamp(Rows.Count, 1, MAX_ROWS);

        SetContentHeight(rows * ROW_H + 2 * LIST_GAP);

        var content = ContentBounds;
        List.SetBounds(new Rectangle(content.X, content.Y + LIST_GAP, content.Width, content.Height - 2 * LIST_GAP));
    }

    //a new frame border moves the content, so the rows fit again
    protected override void LayoutContent() => FitRows();

    private ServerRow NewRow(int rowWidth, int index)
    {
        var row = new ServerRow(rowWidth, ROW_H) { Name = $"row{index}" };
        row.Clicked += OnRowClicked;
        row.DoubleClicked += OnRowDoubleClicked;

        return row;
    }

    public override void OnKeyDown(KeyDownEvent e)
    {
        switch (e.Key)
        {
            case Keys.Up:
                List.MoveSelection(-1);
                e.Handled = true;

                return;
            case Keys.Down:
                List.MoveSelection(1);
                e.Handled = true;

                return;

            //Alt+Enter changes the window size, and a repeat comes from a key held down for something else: neither picks
            case Keys.Enter when !e.Alt:
                if (!e.IsRepeat)
                    Pick(List.SelectedIndex);

                e.Handled = true;

                return;
        }

        base.OnKeyDown(e);
    }

    /// <summary>The text of one row: the name, the detail, and whether the row is the current server.</summary>
    internal sealed record Row(string Name, string Detail, bool Current);

    /// <summary>
    ///     One row of the list: the name, the detail, and the "Current" mark of the current server. It has the selected fill
    ///     on the key selection, with the name in the selected text colour, and the hover fill under the pointer. A left click
    ///     raises <see cref="Clicked" />, and a double click <see cref="DoubleClicked" />, with the index of its row.
    /// </summary>
    internal sealed class ServerRow : UIPanel
    {
        private readonly UILabel NameLabel;
        private readonly UILabel DetailLabel;
        private readonly UILabel MarkLabel;
        private int Index = -1;

        public ServerRow(int width, int height)
        {
            Width = width;
            Height = height;
            Visible = false;

            NameLabel = AddText("name", 0, NAME_W, ThemeRoles.Text);
            DetailLabel = AddText("detail", NAME_W, width - NAME_W, ThemeRoles.TextDisabled);
            MarkLabel = AddText("current", width - MARK_W, MARK_W, ThemeRoles.TextTitle);
            MarkLabel.HorizontalAlignment = HorizontalAlignment.Right;
        }

        public bool IsSelected { get; private set; }

        /// <summary>True while the pointer is on the row.</summary>
        internal bool Hovered { get; private set; }

        public event Action<int>? Clicked;

        public event Action<int>? DoubleClicked;

        /// <summary>The name that the row shows.</summary>
        internal string ServerName => NameLabel.Text;

        /// <summary>The detail that the row shows: a world's description, or a saved server's <c>host:port</c>.</summary>
        internal string Detail => DetailLabel.Text;

        /// <summary>The mark of the current server, or empty.</summary>
        internal string Mark => MarkLabel.Text;

        protected internal override Color? DrawnBackgroundColor
            => IsSelected ? ThemeColor(ThemeRoles.RowSelected)
                : Hovered ? ThemeColor(ThemeRoles.RowHover) : null;

        public void Bind(VirtualRow<Row> slot)
        {
            Visible = slot.Kind == VirtualRowKind.Item;

            if (!Visible)
            {
                Index = -1;
                IsSelected = false;

                return;
            }

            Index = slot.Index;
            IsSelected = slot.Selected;
            NameLabel.SetForegroundRole(IsSelected ? ThemeRoles.TextSelected : ThemeRoles.Text);
            NameLabel.Text = slot.Item.Name;
            DetailLabel.Text = slot.Item.Detail;
            MarkLabel.Text = slot.Item.Current ? CURRENT_MARK : string.Empty;

            //the detail ends before the mark, so a long host does not run under it
            DetailLabel.Width = Width - NAME_W - (slot.Item.Current ? MARK_W : 0);
        }

        public override void OnMouseEnter() => Hovered = true;

        public override void OnMouseLeave() => Hovered = false;

        public override void ResetInteractionState()
        {
            Hovered = false;
            base.ResetInteractionState();
        }

        //the row takes the click, so the click of the list does not run; Selectable only gives the selected flag to the
        //bind
        public override void OnClick(ClickEvent e)
        {
            if ((e.Button == MouseButton.Left) && (Index >= 0))
                Clicked?.Invoke(Index);

            e.Handled = true;
        }

        public override void OnDoubleClick(DoubleClickEvent e)
        {
            if ((e.Button == MouseButton.Left) && (Index >= 0))
                DoubleClicked?.Invoke(Index);

            e.Handled = true;
        }

        private UILabel AddText(string name, int x, int width, string role)
        {
            var label = new UILabel
            {
                Name = name,
                X = x,
                Y = 0,
                Width = width,
                Height = Height,
                VerticalAlignment = VerticalAlignment.Center,
                PaddingLeft = 4,
                PaddingRight = 4,
                IsHitTestVisible = false
            };

            label.SetForegroundRole(role);
            AddChild(label);

            return label;
        }
    }
}
