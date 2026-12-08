#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Controls.World.Hud.Main;
using Brigid.Data.Models;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Popups.Social;

/// <summary>
///     The Friends modal and the Ignore modal of the new HUD (BRIG-154, D55): the shape of the Currency modal, a row for each
///     name with N (the note editor) and - (remove), and + in the title row (a name entry). A row's tooltip shows its note.
///     The modal shows the list that it is given and raises the player's requests; the world screen changes the list.
/// </summary>
internal sealed class SocialListModal : TooltipModal
{
    public const int WIDTH = 230;
    public const int ROW_HEIGHT = 20;
    public const int ROWS = 10;

    private readonly VirtualizedListView<SocialEntry, SocialListRow> List;
    private readonly UILabel EmptyText;
    private readonly string EmptyLine;

    /// <param name="name">The panel name.</param>
    /// <param name="title">"Friends" or "Ignored Aislings".</param>
    /// <param name="emptyLine">The line of an empty list.</param>
    public SocialListModal(string name, string title, string emptyLine)
        : base(title, WIDTH, 0)
    {
        Name = name;
        IsModal = true;
        EmptyLine = emptyLine;
        SetContentHeight(ROWS * ROW_HEIGHT);

        AddTitleButton("+", () => AddRequested?.Invoke(), "add").TooltipLines = ButtonTooltip.Text("Add");

        List = new VirtualizedListView<SocialEntry, SocialListRow>(
            ContentBounds,
            ROW_HEIGHT,
            (width, index) => WatchRow(new SocialListRow(width, ROW_HEIGHT) { Name = $"row_{index}" }),
            (row, slot) => row.Bind(slot.Kind == VirtualRowKind.Item ? slot.Item : null))
        {
            Name = "list"
        };

        AddChild(List);

        EmptyText = HudText.Label("empty", ThemeRoles.TextDisabled, HorizontalAlignment.Center);
        EmptyText.SetBounds(ContentBounds);
        AddChild(EmptyText);
    }

    /// <summary>+: the player adds a name.</summary>
    public event Action? AddRequested;

    /// <summary>N on a row: the player edits the note of the name.</summary>
    public event Action<SocialEntry>? NoteRequested;

    /// <summary>- on a row: the player removes the name.</summary>
    public event Action<SocialEntry>? RemoveRequested;

    public IReadOnlyList<SocialEntry> Entries { get; private set; } = [];

    internal IEnumerable<SocialListRow> Rows => List.Children.OfType<SocialListRow>();

    internal string EmptyShown => EmptyText.Visible ? EmptyText.Text : string.Empty;

    internal void BindRowsNow() => List.BindRowsNow();

    /// <summary>Shows the list, and opens the modal when it is closed.</summary>
    public void Open(IReadOnlyList<SocialEntry> entries)
    {
        SetEntries(entries);
        ShowOrRaise();
    }

    /// <summary>The list changed: the rows show it, at the same scroll.</summary>
    public void SetEntries(IReadOnlyList<SocialEntry> entries)
    {
        Entries = entries;
        List.SetItems(entries, false);
        EmptyText.Text = EmptyLine;
        EmptyText.Visible = entries.Count == 0;
    }

    //a row shows its note in the modal's tooltip; its buttons raise the requests of their name
    private SocialListRow WatchRow(SocialListRow row)
    {
        //the row's entry is read while the tooltip shows: the list can change or scroll under a still pointer
        row.PointerEntered += _ => ShowTooltip(row, () => row.Entry is { Note.Length: > 0 } entry ? NoteLines(entry) : []);
        row.PointerLeft += HideTooltip;
        row.NoteRequested += entry => NoteRequested?.Invoke(entry);
        row.RemoveRequested += entry => RemoveRequested?.Invoke(entry);

        return row;
    }

    /// <summary>The lines of a note: the note, and its date in the disabled text role.</summary>
    internal static IReadOnlyList<TooltipLine> NoteLines(SocialEntry entry)
        => entry.NoteDate is { } date
            ? [TooltipLine.Themed(entry.Note, ThemeRoles.Text), TooltipLine.Themed(date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), ThemeRoles.TextDisabled)]
            : [TooltipLine.Themed(entry.Note, ThemeRoles.Text)];
}

/// <summary>A row of a <see cref="SocialListModal" />: the name, then N and - at the right.</summary>
internal sealed class SocialListRow : UIPanel
{
    private const int BUTTON = 16;
    public const int GAP = 4;

    private readonly UILabel NameText;

    public SocialListRow(int width, int height)
    {
        Width = width;
        Height = height;
        Visible = false;

        RowButton(this, "remove", "-", "Remove", 1, () =>
        {
            if (Entry is { } entry)
                RemoveRequested?.Invoke(entry);
        });

        var note = RowButton(this, "note", "N", "Note", 2, () =>
        {
            if (Entry is { } entry)
                NoteRequested?.Invoke(entry);
        });

        NameText = HudText.Label("name", ThemeRoles.Text);
        NameText.SetBounds(new Rectangle(GAP, 0, note.X - 2 * GAP, height));
        AddChild(NameText);
    }

    /// <summary>
    ///     A letter button of a list row, with its tooltip, at <paramref name="place" /> from the right (1 is the rightmost),
    ///     centred in the row's height. The Friends, Ignore and Family rows use it.
    /// </summary>
    internal static TextButton RowButton(UIPanel row, string name, string text, string tooltip, int place, Action onClick)
    {
        var button = new TextButton(text, BUTTON, BUTTON)
        {
            Name = name,
            X = row.Width - place * (BUTTON + GAP),
            Y = (row.Height - BUTTON) / 2,
            TooltipLines = ButtonTooltip.Text(tooltip)
        };

        button.Clicked += () => onClick();
        row.AddChild(button);

        return button;
    }

    public SocialEntry? Entry { get; private set; }

    internal string NameShown => NameText.Text;

    public event Action<SocialEntry>? NoteRequested;

    public event Action<SocialEntry>? RemoveRequested;

    /// <summary>Shows an entry, or hides the row for null.</summary>
    public void Bind(SocialEntry? entry)
    {
        Entry = entry;
        Visible = entry is not null;
        NameText.Text = entry?.Name ?? string.Empty;
    }
}
