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
#endregion

namespace Brigid.Controls.LobbyLogin;

/// <summary>
///     The lobby server list as a themed primitive modal (BRIG-217). It replaces the legacy prefab list (<c>_nsvr</c>) and
///     reads no legacy art. The lobby shows it when the server table lists more than one server.
///     <para>
///         Each server has a row with its name and its description. The row under the pointer has the
///         <see cref="ThemeRoles.RowHover" /> fill, and the key selection has the <see cref="ThemeRoles.RowSelected" />
///         fill. A click on a row, or Enter, picks the server and raises <see cref="OnServerSelected" />. Up and Down move
///         the selection; the first server is selected when the list is set. A long list scrolls. Cancel or Escape raises
///         <see cref="Cancelled" />: the lobby cannot go on with no server, so it closes the connection.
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

    /// <summary>The width of the name column; the description takes the rest of the row.</summary>
    internal const int NAME_W = 110;

    //the space above and below the list
    private const int LIST_GAP = 4;

    private IReadOnlyList<ServerEntry> Servers = [];

    /// <summary>The list of the rows. Internal for the tests.</summary>
    internal VirtualizedListView<ServerEntry, ServerRow> List { get; }

    internal TextButton CancelButton { get; }

    /// <summary>Raised with the id of the server that the player picks.</summary>
    public event ServerSelectedHandler? OnServerSelected;

    /// <summary>Raised when the player closes the list with no server: Cancel or Escape.</summary>
    public event Action? Cancelled;

    /// <param name="title">The title; the debug list says that it is a test list.</param>
    public ServerSelectControl(string title = "Servers")
        //the list is a child of the lobby root, not of the menu, so it sets the theme itself
        : base(title, PANEL_W, 0, useTheme: true)
    {
        Name = "serverselect";
        IsModal = true;

        //Cancel says what the close does: the connection closes
        CloseButton.Visible = false;
        CancelButton = AddBottomBarButton("Cancel", ACTION_W, CloseByPlayer, "cancel");

        List = new VirtualizedListView<ServerEntry, ServerRow>(
            Rectangle.Empty,
            ROW_H,
            (rowWidth, index) => NewRow(rowWidth, index),
            static (row, slot) => row.Bind(slot))
        {
            Name = "list",
            Selectable = true
        };

        AddChild(List);
        FitRows();
    }

    /// <summary>The index of the selected server, or -1.</summary>
    internal int SelectedIndex => List.SelectedIndex;

    /// <summary>Sets the servers of the list, fits the height to them, and selects the first.</summary>
    public void SetServers(IList<ServerEntry> entries)
    {
        Servers = entries.ToList();
        FitRows();
        List.SetItems(Servers);
        List.SetSelectedIndex(Servers.Count > 0 ? 0 : -1);
    }

    //the panel is as tall as the rows of the servers, up to MAX_ROWS, and the list fills the content
    private void FitRows()
    {
        var rows = Math.Clamp(Servers.Count, 1, MAX_ROWS);

        SetContentHeight(rows * ROW_H + 2 * LIST_GAP);

        var content = ContentBounds;
        List.SetBounds(new Rectangle(content.X, content.Y + LIST_GAP, content.Width, content.Height - 2 * LIST_GAP));
    }

    //a new frame border moves the content, so the rows fit again
    protected override void LayoutContent() => FitRows();

    private ServerRow NewRow(int rowWidth, int index)
    {
        var row = new ServerRow(rowWidth, ROW_H) { Name = $"row{index}" };
        row.Clicked += Pick;

        return row;
    }

    /// <summary>
    ///     Picks the server at <paramref name="index" />: hides the list and raises <see cref="OnServerSelected" />. A hidden
    ///     list picks nothing, so a click that ends after Enter picked a server does not pick a second one.
    /// </summary>
    internal void Pick(int index)
    {
        if (!Visible || (index < 0) || (index >= Servers.Count))
            return;

        var id = Servers[index].Id;

        Hide();
        OnServerSelected?.Invoke(id);
    }

    //a close by the player is a cancel; a hide by the screen is quiet
    protected override void CloseByPlayer()
    {
        if (!Visible)
            return;

        Hide();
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

    /// <summary>
    ///     One row of the list: the name and the description of a server. It has the selected fill on the key selection, with
    ///     the name in the selected text colour, and the hover fill under the pointer. A left click raises
    ///     <see cref="Clicked" /> with the index of its server.
    /// </summary>
    internal sealed class ServerRow : UIPanel
    {
        private readonly UILabel NameLabel;
        private readonly UILabel DescriptionLabel;
        private int Index = -1;

        public ServerRow(int width, int height)
        {
            Width = width;
            Height = height;
            Visible = false;

            NameLabel = AddText("name", 0, NAME_W, ThemeRoles.Text);
            DescriptionLabel = AddText("description", NAME_W, width - NAME_W, ThemeRoles.TextDisabled);
        }

        public bool IsSelected { get; private set; }

        /// <summary>True while the pointer is on the row.</summary>
        internal bool Hovered { get; private set; }

        public event Action<int>? Clicked;

        /// <summary>The name of the server that the row shows.</summary>
        internal string ServerName => NameLabel.Text;

        /// <summary>The description of the server that the row shows.</summary>
        internal string Description => DescriptionLabel.Text;

        protected internal override Color? DrawnBackgroundColor
            => IsSelected ? ThemeColor(ThemeRoles.RowSelected)
                : Hovered ? ThemeColor(ThemeRoles.RowHover) : null;

        public void Bind(VirtualRow<ServerEntry> slot)
        {
            Visible = slot.Kind == VirtualRowKind.Item;

            if (!Visible)
            {
                Index = -1;
                IsSelected = false;

                return;
            }

            var (name, description) = slot.Item.SplitNameDescription();
            Index = slot.Index;
            IsSelected = slot.Selected;
            NameLabel.SetForegroundRole(IsSelected ? ThemeRoles.TextSelected : ThemeRoles.Text);
            NameLabel.Text = name;
            DescriptionLabel.Text = description;
        }

        public override void OnMouseEnter() => Hovered = true;

        public override void OnMouseLeave() => Hovered = false;

        public override void ResetInteractionState()
        {
            Hovered = false;
            base.ResetInteractionState();
        }

        //a click picks at once, as on retail. The row takes the click, so the click of the list does not run; Selectable
        //only gives the selected flag to the bind
        public override void OnClick(ClickEvent e)
        {
            if ((e.Button == MouseButton.Left) && (Index >= 0))
                Clicked?.Invoke(Index);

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
