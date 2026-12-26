#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World.Popups.Profile;

/// <summary>
///     A column of the Skills and the Events page of the status book (BRIG-156 E4): a header line over a list of
///     <see cref="StatusBookEntryRow{T}" />s with a scroll bar.
/// </summary>
internal sealed class StatusBookEntryList<T> : UIPanel where T : class
{
    private readonly UILabel Header;
    private readonly VirtualizedListView<T, StatusBookEntryRow<T>> List;

    /// <param name="show">Shows an entry in a row: its icon and its two lines.</param>
    public StatusBookEntryList(string name, Rectangle bounds, Action<StatusBookEntryRow<T>, T> show)
    {
        Name = name;
        base.SetBounds(bounds);

        Header = HudText.Label("header", ThemeRoles.TextTitle, HorizontalAlignment.Center);
        Header.SetBounds(new Rectangle(0, 0, bounds.Width, StatusBookLayout.HEADER_HEIGHT));
        AddChild(Header);

        List = new VirtualizedListView<T, StatusBookEntryRow<T>>(
            new Rectangle(0, StatusBookLayout.LIST_TOP, bounds.Width, bounds.Height - StatusBookLayout.LIST_TOP),
            StatusBookLayout.ROW_PITCH,
            (width, index) =>
            {
                var row = new StatusBookEntryRow<T>(width) { Name = $"row_{index}" };
                row.Clicked += entry => Clicked?.Invoke(entry);

                return row;
            },
            (row, slot) =>
            {
                row.Bind(slot.Kind == VirtualRowKind.Item ? slot.Item : null);

                if (row.Item is { } entry)
                    show(row, entry);
            },
            rowInsetRight: StatusBookLayout.ROW_BAR_GAP)
        {
            Name = "list"
        };

        AddChild(List);
    }

    public event Action<T>? Clicked;

    /// <summary>The entries of the list.</summary>
    public IReadOnlyList<T> Entries { get; private set; } = [];

    internal string HeaderShown => Header.Text;

    internal IReadOnlyList<StatusBookEntryRow<T>> Rows
    {
        get
        {
            List.BindRowsNow();

            return [.. List.Children.OfType<StatusBookEntryRow<T>>()];
        }
    }

    public void SetHeader(string text) => Header.Text = text;

    /// <summary>Shows <paramref name="entries" />, from the top when they are not the entries that show now.</summary>
    public void SetEntries(IReadOnlyList<T> entries)
    {
        var changed = !entries.SequenceEqual(Entries);
        Entries = entries;
        List.SetItems(entries, changed);
    }

    /// <summary>Shows the same entries again at the next draw, because what a row says of its entry changed.</summary>
    public void Refresh() => List.Refresh();
}

/// <summary>A row of a <see cref="StatusBookEntryList{T}" />: an icon, a name, and a line under the name.</summary>
internal sealed class StatusBookEntryRow<T> : HudRow<T> where T : class
{
    private const int ICON = 32;
    private const int TEXT_X = 48;
    private const int LINE = 14;

    private readonly UILabel NameLabel;
    private readonly UILabel DetailLabel;

    public StatusBookEntryRow(int width) : base(width, StatusBookLayout.ROW_HEIGHT)
    {
        var icon = new Rectangle(7, 5, ICON, ICON);
        Icon = new UIImage { Name = "icon", IsHitTestVisible = false };
        Icon.SetBounds(icon);
        AddChild(Icon);

        RoleMark = new RoleIcon { Name = "role_icon" };
        RoleMark.SetBounds(icon);
        AddChild(RoleMark);

        NameLabel = Line("name", ThemeRoles.Text, 6);
        DetailLabel = Line("detail", ThemeRoles.TextDisabled, 24);
    }

    /// <summary>The image of an entry that has a texture.</summary>
    public UIImage Icon { get; }

    /// <summary>The image of an entry that has an icon role.</summary>
    public RoleIcon RoleMark { get; }

    internal string NameShown => NameLabel.Text;

    internal string DetailShown => DetailLabel.Text;

    public void Bind(T? entry) => SetItem(entry);

    public void ShowText(string name, string detail)
    {
        NameLabel.Text = name;
        DetailLabel.Text = detail;
    }

    //the box of the row, then the hover fill over it
    protected override void DrawChrome(SpriteBatch spriteBatch, Rectangle bounds)
    {
        DrawSlotBox(spriteBatch, bounds, ThemeRoles.HudBox);

        if (Hovered)
            DrawRectClipped(spriteBatch, new Rectangle(bounds.X + 1, bounds.Y + 1, bounds.Width - 2, bounds.Height - 2), ThemeColor(ThemeRoles.RowHover));
    }

    private UILabel Line(string name, string role, int y)
    {
        var label = HudText.Label(name, role);
        label.SetBounds(new Rectangle(TEXT_X, y, Width - TEXT_X - 4, LINE));
        AddChild(label);

        return label;
    }
}
