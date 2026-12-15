#region
using System.Diagnostics.CodeAnalysis;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Controls.World.Popups.Profile;
using Brigid.Data.Models;
using Brigid.ViewModel;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     The Events window of the new HUD (BRIG-211, D63): a compact panel with no button. On a retail server it lists the
///     <c>SEvent</c> entries of <see cref="EventList" /> under a header for each circle, in the order of the files: the
///     icon of the state (<see cref="EventStateArt" />), the title, and the circle line under it. A click on a header folds
///     or opens its circle; a click on an event raises <see cref="RowClicked" />, and the world screen opens the details. A Hybrasyl server shows its world and seasonal
///     events here, not the <c>SEvent</c> list; no packet sends them yet, so the window shows that it has no events.
/// </summary>
internal sealed class EventsWindowControl : HudWindowContent
{
    public const int ROW_HEIGHT = 38;
    private const string NO_EVENTS = "No events yet.";

    private readonly EventList Events;
    private readonly bool ListsEntries;
    private readonly UILabel EmptyText;

    //the circles that the player folded, for the session of the window
    private readonly HashSet<int> Folded = [];
    private IReadOnlyList<EventRow> Shown = [];
    private VirtualizedListView<EventRow, EventRowControl>? List;

    /// <param name="events">The <c>SEvent</c> entries and their states.</param>
    /// <param name="listsEntries">False on a Hybrasyl server, which does not show the <c>SEvent</c> list.</param>
    public EventsWindowControl(EventList events, bool listsEntries)
    {
        Name = "events_window";
        Events = events;
        ListsEntries = listsEntries;

        EmptyText = HudText.Label("empty", ThemeRoles.TextDisabled, HorizontalAlignment.Center);
        EmptyText.Text = NO_EVENTS;
        AddChild(EmptyText);

        Events.Changed += Refresh;
    }

    /// <summary>A click on an event: the world screen shows its details.</summary>
    public event Action<EventMetadataEntry, EventState>? RowClicked;

    /// <summary>The rows now: a header for each circle, and the events of each circle that is not folded.</summary>
    internal IReadOnlyList<EventRow> RowsShown => Shown;

    /// <summary>The event rows now, with no header.</summary>
    internal IEnumerable<EventRow> EventsShown => Shown.Where(row => !row.IsHeader);

    /// <summary>Folds the events of a circle under its header, or shows them again.</summary>
    public void ToggleFold(int circle)
    {
        if (!Folded.Remove(circle))
            Folded.Add(circle);

        Refresh();
    }

    internal bool EmptyShown => EmptyText.Visible;

    internal IEnumerable<EventRowControl> Rows => List?.Children.OfType<EventRowControl>() ?? [];

    internal void BindRowsNow() => List?.BindRowsNow();

    /// <summary>Builds the rows again from the entries and their states now.</summary>
    public void Refresh()
    {
        Shown = ListsEntries ? RowsOf(Events, Folded) : [];
        List?.SetItems(Shown, resetScroll: false);
        EmptyText.Visible = Shown.Count == 0;
    }

    protected override void LayOut(int width, int height)
    {
        var list = new Rectangle(0, 0, width, height);
        EmptyText.SetBounds(list);

        //the window has one size, so the list and its rows are made once, at the first layout
        if (List is not null)
            return;

        List = new VirtualizedListView<EventRow, EventRowControl>(
            list,
            ROW_HEIGHT,
            (rowWidth, index) => NewRow(rowWidth, index),
            (row, slot) => row.Bind(slot.Kind == VirtualRowKind.Item ? slot.Item : null))
        {
            Name = "list"
        };

        AddChild(List);
        Refresh();
    }

    //the entries by circle, in the order of the files in each circle: a header, then the events unless it is folded
    internal static IReadOnlyList<EventRow> RowsOf(EventList events, IReadOnlySet<int> folded)
    {
        var rows = new List<EventRow>();

        foreach (var circle in events.Entries.GroupBy(entry => EventStateArt.CircleOf(entry.Page)).OrderBy(group => group.Key))
        {
            var isFolded = folded.Contains(circle.Key);
            rows.Add(EventRow.Header(circle.Key, isFolded));

            if (!isFolded)
                rows.AddRange(circle.Select(entry => new EventRow(entry, events.StateOf(entry), circle.Key)));
        }

        return rows;
    }

    private EventRowControl NewRow(int width, int index)
    {
        var row = new EventRowControl(width, ROW_HEIGHT) { Name = $"row_{index}" };
        row.Clicked += clicked =>
        {
            if (clicked.IsHeader)
                ToggleFold(clicked.Circle);
            else
                RowClicked?.Invoke(clicked.Entry, clicked.State);
        };

        return row;
    }

    public override void Dispose()
    {
        Events.Changed -= Refresh;
        base.Dispose();
    }
}

/// <summary>
///     A row of the Events window: an <c>SEvent</c> entry and its state for the player, or the header of a circle (no
///     entry), which shows whether the circle is folded.
/// </summary>
internal sealed record EventRow(EventMetadataEntry? Entry, EventState State, int Circle, bool Folded = false)
{
    [MemberNotNullWhen(false, nameof(Entry))]
    public bool IsHeader => Entry is null;

    /// <summary>The header of <paramref name="circle" />.</summary>
    public static EventRow Header(int circle, bool folded) => new(null, EventState.Available, circle, folded);
}

/// <summary>
///     A row of the Events window: the 32 px icon of the state, the title over the detail line. An unavailable row shows its
///     title in the disabled colour. A circle's header has no icon and no detail line: "-" or "+" (folded) and the name of
///     the circle, in the title colour. The pointer on it fills it with the row hover colour; a click raises
///     <see cref="Clicked" />.
/// </summary>
internal sealed class EventRowControl : HudRow<EventRow>
{
    private const int ICON = 32;
    private const int GAP = 4;

    private readonly RoleIcon Icon;
    private readonly UILabel TitleText;
    private readonly UILabel DetailText;

    public EventRowControl(int width, int height) : base(width, height)
    {
        Icon = new RoleIcon { Name = "icon" };
        Icon.SetBounds(new Rectangle(GAP, (height - ICON) / 2, ICON, ICON));
        AddChild(Icon);

        var textX = Icon.X + ICON + GAP;
        var line = TextRenderer.CHAR_HEIGHT + 2;
        var top = (height - 2 * line) / 2;

        TitleText = HudText.Label("title", ThemeRoles.Text);
        TitleText.SetBounds(new Rectangle(textX, top, width - textX - GAP, line));
        AddChild(TitleText);

        DetailText = HudText.Label("detail", ThemeRoles.TextDisabled);
        DetailText.SetBounds(new Rectangle(textX, top + line, width - textX - GAP, line));
        AddChild(DetailText);
    }

    internal string TitleShown => TitleText.Text;

    internal string DetailShown => DetailText.Text;

    internal string? IconShown => Icon.Role;

    internal string TitleRole { get; private set; } = ThemeRoles.Text;

    /// <summary>Shows a row, or hides the control for null.</summary>
    public void Bind(EventRow? row)
    {
        if (!SetItem(row))
            return;

        if (row.IsHeader)
        {
            Icon.Role = null;
            TitleText.Text = HudText.FoldHeader(EventStateArt.CircleName(row.Circle), row.Folded);
            DetailText.Text = string.Empty;
            TitleRole = ThemeRoles.TextTitle;
            TitleText.SetForegroundRole(TitleRole);

            return;
        }

        Icon.Role = EventStateArt.IconRole(row.State);
        TitleText.Text = row.Entry.Title;
        DetailText.Text = EventStateArt.CircleText(row.Entry.Page);
        TitleRole = row.State == EventState.Unavailable ? ThemeRoles.TextDisabled : ThemeRoles.Text;
        TitleText.SetForegroundRole(TitleRole);
    }
}
