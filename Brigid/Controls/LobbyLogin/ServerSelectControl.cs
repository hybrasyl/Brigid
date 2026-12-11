#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Definitions;
using Brigid.Extensions;
using Brigid.Rendering;
using DALib.Networking.Packets.Server;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using SavedServer = Brigid.Systems.ServerEntry;
#endregion

namespace Brigid.Controls.LobbyLogin;

/// <summary>The view of a <see cref="ServerSelectControl" />, which its constructor sets.</summary>
public enum ServerListView
{
    /// <summary>The worlds of the lobby's server table (0x56). A pick selects the world on the same connection.</summary>
    Worlds,

    /// <summary>The lobby servers that the player saved (BRIG-218). A pick of another server connects to it.</summary>
    Servers
}

/// <summary>
///     A server list as a themed primitive modal (BRIG-217, BRIG-218). It replaces the legacy prefab list (<c>_nsvr</c>) and
///     reads no legacy art. The view is set at the construction, and the title says it: "Worlds" or "Servers".
///     <para>
///         Each row has a name and a second column. The row under the pointer has the <see cref="ThemeRoles.RowHover" />
///         fill, and the key selection has the <see cref="ThemeRoles.RowSelected" /> fill. Up and Down move the selection,
///         and Enter picks it. A long list scrolls.
///     </para>
///     <para>
///         <b>Worlds:</b> the lobby shows it when the server table lists more than one world. The second column is the
///         world's description. A click on a row picks the world at once and raises <see cref="OnServerSelected" />. Cancel
///         or Escape raises <see cref="Cancelled" />: the lobby cannot go on with no world, so it closes the connection.
///     </para>
///     <para>
///         <b>Servers:</b> the Servers icon of the main menu opens it. The second column is <c>host:port</c>, and the
///         current lobby server has a "Current" mark. A click selects a row, and a double click, Enter or Connect picks it.
///         A pick of another server raises <see cref="ServerChosen" />; a pick of the current server only closes the
///         window. Add raises <see cref="AddRequested" />, and Remove raises <see cref="RemoveRequested" /> for the selected
///         server; the current server cannot be removed. Cancel or Escape closes the window, and the connection stays.
///     </para>
/// </summary>
public sealed class ServerSelectControl : CenteredModalPanel
{
    private const int PANEL_W = 400;
    private const int ACTION_W = 64;

    /// <summary>The height of a row.</summary>
    internal const int ROW_H = 20;

    /// <summary>The most rows that show; a longer list scrolls.</summary>
    internal const int MAX_ROWS = 10;

    /// <summary>The width of the name column; the second column takes the rest of the row.</summary>
    internal const int NAME_W = 110;

    /// <summary>The width of the mark of the current server, at the right end of its row.</summary>
    internal const int MARK_W = 56;

    internal const string CURRENT_MARK = "Current";

    //the space above and below the list
    private const int LIST_GAP = 4;

    private IReadOnlyList<ServerEntry> Worlds = [];
    private IReadOnlyList<SavedServer> Saved = [];
    private IReadOnlyList<Row> Rows = [];

    /// <summary>The view of the window.</summary>
    public ServerListView View { get; }

    /// <summary>The list of the rows. Internal for the tests.</summary>
    internal VirtualizedListView<Row, ServerRow> List { get; }

    internal TextButton CancelButton { get; }

    /// <summary>The Servers view's buttons; null in the Worlds view.</summary>
    internal TextButton? AddButton { get; }

    internal TextButton? RemoveButton { get; }

    internal TextButton? ConnectButton { get; }

    /// <summary>Raised with the id of the world that the player picks (the Worlds view).</summary>
    public event ServerSelectedHandler? OnServerSelected;

    /// <summary>Raised when the player closes the Worlds view with no world: Cancel or Escape.</summary>
    public event Action? Cancelled;

    /// <summary>Raised with the saved server that the player picks, when it is not the current server (the Servers view).</summary>
    public event Action<SavedServer>? ServerChosen;

    /// <summary>Raised when the player clicks Add (the Servers view).</summary>
    public event Action? AddRequested;

    /// <summary>Raised with the selected server when the player clicks Remove (the Servers view).</summary>
    public event Action<SavedServer>? RemoveRequested;

    public ServerSelectControl(ServerListView view = ServerListView.Worlds)
        //the list is a child of the lobby root, not of the menu, so it sets the theme itself
        : base(view == ServerListView.Servers ? "Servers" : "Worlds", PANEL_W, 0, useTheme: true)
    {
        View = view;
        Name = view == ServerListView.Servers ? "servers" : "serverselect";
        IsModal = true;

        //Cancel says what the close does: in the Worlds view the connection closes
        CloseButton.Visible = false;
        CancelButton = AddBottomBarButton("Cancel", ACTION_W, CloseByPlayer, "cancel");

        if (view == ServerListView.Servers)
        {
            ConnectButton = AddBottomBarButton("Connect", ACTION_W, () => Pick(List!.SelectedIndex), "connect");
            RemoveButton = AddBottomBarButton("Remove", ACTION_W, RequestRemove, "remove");
            AddButton = AddBottomBarButton("Add", ACTION_W, () => AddRequested?.Invoke(), "add");
        }

        List = new VirtualizedListView<Row, ServerRow>(
            Rectangle.Empty,
            ROW_H,
            (rowWidth, index) => NewRow(rowWidth, index),
            static (row, slot) => row.Bind(slot))
        {
            Name = "list",
            Selectable = true
        };

        List.SelectionChanged += _ => UpdateButtons();

        AddChild(List);
        FitRows();
    }

    /// <summary>The index of the selected row, or -1.</summary>
    internal int SelectedIndex => List.SelectedIndex;

    /// <summary>Sets the worlds of the Worlds view, fits the height to them, and selects the first.</summary>
    public void SetServers(IList<ServerEntry> entries)
    {
        Worlds = entries.ToList();
        SetRows(Worlds.Select(world => world.SplitNameDescription()).Select(pair => new Row(pair.Name, pair.Description, false)).ToList(), 0);
    }

    /// <summary>
    ///     Sets the saved servers of the Servers view and shows it. The row of <paramref name="selectKey" /> is selected, else
    ///     the row of the current server, else the first.
    /// </summary>
    /// <param name="servers">The saved servers, in their saved order.</param>
    /// <param name="currentKey">The <c>host:port</c> of the lobby server now; the host ignores case.</param>
    /// <param name="selectKey">The <c>host:port</c> of the server to select, for example the server that Add saved.</param>
    public void ShowServers(IReadOnlyList<SavedServer> servers, string currentKey, string? selectKey = null)
    {
        Saved = servers.ToList();

        var rows = Saved.Select(server => new Row(NameOf(server), server.Key, IsSameKey(server.Key, currentKey))).ToList();
        var select = IndexOfKey(selectKey);

        if (select < 0)
            select = rows.FindIndex(row => row.Current);

        SetRows(rows, Math.Max(select, 0));
        ShowOrRaise();
    }

    /// <summary>True when two <c>host:port</c> keys name one server: the host ignores case, as DNS does.</summary>
    internal static bool IsSameKey(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    //a saved server shows its name, else its host
    private static string NameOf(SavedServer server) => string.IsNullOrWhiteSpace(server.Name) ? server.Host : server.Name;

    private int IndexOfKey(string? key)
    {
        for (var i = 0; i < Saved.Count; i++)
            if (IsSameKey(Saved[i].Key, key))
                return i;

        return -1;
    }

    private void SetRows(IReadOnlyList<Row> rows, int select)
    {
        Rows = rows;
        FitRows();
        List.SetItems(Rows);
        List.SetSelectedIndex(Rows.Count > 0 ? select : -1);
        List.EnsureVisible(List.SelectedIndex);
        UpdateButtons();
    }

    //Connect and Remove need a selected server that is not the current one
    private void UpdateButtons()
    {
        if (View != ServerListView.Servers)
            return;

        var other = (SelectedIndex >= 0) && (SelectedIndex < Rows.Count) && !Rows[SelectedIndex].Current;

        if (ConnectButton!.Enabled != other)
            ConnectButton.SetEnabled(other);

        if (RemoveButton!.Enabled != other)
            RemoveButton.SetEnabled(other);
    }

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

    //a world picks at once, as on retail; a saved server selects, so that Remove can act on it
    private void OnRowClicked(int index)
    {
        if (View == ServerListView.Worlds)
        {
            Pick(index);

            return;
        }

        if ((index < 0) || (index >= Rows.Count))
            return;

        List.SetSelectedIndex(index);
        UpdateButtons();
    }

    private void OnRowDoubleClicked(int index)
    {
        if (View == ServerListView.Servers)
            Pick(index);
    }

    /// <summary>
    ///     Picks the row at <paramref name="index" />: hides the window and raises <see cref="OnServerSelected" /> for a world,
    ///     or <see cref="ServerChosen" /> for a saved server that is not the current one.
    /// </summary>
    internal void Pick(int index)
    {
        if ((index < 0) || (index >= Rows.Count))
            return;

        Hide();

        if (View == ServerListView.Worlds)
            OnServerSelected?.Invoke(Worlds[index].Id);
        else if (!Rows[index].Current)
            ServerChosen?.Invoke(Saved[index]);
    }

    private void RequestRemove()
    {
        if ((SelectedIndex >= 0) && (SelectedIndex < Rows.Count) && !Rows[SelectedIndex].Current)
            RemoveRequested?.Invoke(Saved[SelectedIndex]);
    }

    //a close by the player is a cancel; a hide by the screen is quiet. Only the Worlds view's cancel closes the connection
    protected override void CloseByPlayer()
    {
        if (!Visible)
            return;

        Hide();

        if (View == ServerListView.Worlds)
            Cancelled?.Invoke();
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

            //Alt+Enter changes the window size; it must not pick a server
            case Keys.Enter when !e.Alt:
                Pick(List.SelectedIndex);
                e.Handled = true;

                return;
        }

        base.OnKeyDown(e);
    }

    /// <summary>The text of one row: the name, the second column, and whether the row is the current server.</summary>
    internal sealed record Row(string Name, string Detail, bool Current);

    /// <summary>
    ///     One row of the list: the name, the second column, and the "Current" mark of the current server. It has the
    ///     selected fill on the key selection, with the name in the selected text colour, and the hover fill under the
    ///     pointer. A left click raises <see cref="Clicked" />, and a double click <see cref="DoubleClicked" />, with the
    ///     index of its row.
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
            DetailLabel = AddText("description", NAME_W, width - NAME_W, ThemeRoles.TextDisabled);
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

        /// <summary>The second column that the row shows: a world's description, or a saved server's <c>host:port</c>.</summary>
        internal string Description => DetailLabel.Text;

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

            //the second column ends before the mark, so a long host does not run under it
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
