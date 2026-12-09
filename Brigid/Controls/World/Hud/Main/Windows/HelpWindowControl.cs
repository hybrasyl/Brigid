#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Systems;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     The Help window of the new HUD (BRIG-153, D45): a (H) panel. At the left, the search box with a clear button, and
///     the topic list under it, with a header for each category that folds and unfolds it. At the right, the selected
///     topic in a <see cref="MarkdownScrollView" />. The search shows the topics whose title or text has the search text,
///     with no case, and no fold. The window shows its topic again each time it opens, so the keys topic shows the keys
///     now. The panel can fill the screen, so the content lays out at each size that it gets.
/// </summary>
internal sealed class HelpWindowControl : HudWindowContent
{
    private const int SEARCH_LENGTH = 32;
    private const string NO_MATCH = "No topic matches.";

    private readonly IReadOnlyList<HelpTopic> Topics;
    private readonly HashSet<string> Folded = new(StringComparer.OrdinalIgnoreCase);
    private readonly InputSlotPane SearchPane;
    private readonly UITextBox SearchBox;
    private readonly TextButton ClearButton;
    private readonly UILabel NoMatch;
    private readonly MarkdownScrollView Viewer;
    private VirtualizedListView<HelpRow, HelpRowControl>? List;
    private string SearchShown = string.Empty;
    private IReadOnlyList<HelpRow> Shown = [];

    public HelpWindowControl(IReadOnlyList<HelpTopic> topics)
    {
        Name = "help_window";
        Topics = topics;

        //the search box ends the typing on Enter or Escape and on a press outside it, so it does not hold the world keys
        SearchBox = HudText.Field("search", SEARCH_LENGTH);
        SearchPane = new InputSlotPane { Name = "search_pane", EndsTypingOnEnterOrEscape = true, EndsTypingOnPressOutside = true };
        SearchPane.AddChild(SearchBox);
        AddChild(SearchPane);

        ClearButton = new TextButton("X", MainHudLayout.HELP_SEARCH_HEIGHT, MainHudLayout.HELP_SEARCH_HEIGHT)
        {
            Name = "clear_search",
            TooltipLines = ButtonTooltip.Text("Clear the search")
        };
        ClearButton.Clicked += ClearSearch;
        AddChild(ClearButton);

        NoMatch = HudText.Label("no_match", ThemeRoles.TextDisabled, HorizontalAlignment.Center);
        NoMatch.Text = NO_MATCH;
        AddChild(NoMatch);

        Viewer = new MarkdownScrollView { Name = "topic" };
        AddChild(Viewer);

        Selected = topics.FirstOrDefault();
        RefreshRows();
    }

    /// <summary>The topic that shows, or null when there are no topics.</summary>
    public HelpTopic? Selected { get; private set; }

    /// <summary>The rows of the topic list now.</summary>
    internal IReadOnlyList<HelpRow> RowsShown => Shown;

    internal bool NoMatchShown => NoMatch.Visible;

    internal UITextBox Search => SearchBox;

    internal TextButton Clear => ClearButton;

    internal MarkdownScrollView TopicView => Viewer;

    internal IEnumerable<HelpRowControl> Rows => List?.Children.OfType<HelpRowControl>() ?? [];

    internal void BindRowsNow() => List?.BindRowsNow();

    /// <summary>The panel opened: the selected topic shows again from its top, made now.</summary>
    public void ShowAgain()
    {
        if (Selected is { } topic)
            Viewer.SetMarkdown(topic.Text());
    }

    /// <summary>Shows <paramref name="topic" /> at the right, and marks its row.</summary>
    public void Select(HelpTopic topic)
    {
        Selected = topic;
        Viewer.SetMarkdown(topic.Text());
        List?.Refresh();
    }

    /// <summary>
    ///     A click on a category header: the category folds, or unfolds. A search shows each category unfolded, so a click
    ///     during a search changes no fold.
    /// </summary>
    public void ToggleFold(string category)
    {
        if (!string.IsNullOrWhiteSpace(SearchShown))
            return;

        if (!Folded.Remove(category))
            Folded.Add(category);

        RefreshRows();
    }

    /// <summary>The X of the search box: the search empties, and the list shows each category again.</summary>
    public void ClearSearch()
    {
        SearchBox.Text = string.Empty;
        ApplySearch();
    }

    /// <summary>The search box gives up the keys: the window closed.</summary>
    public void EndTyping() => SearchPane.EndTyping();

    public override void Update(GameTime gameTime)
    {
        if (!string.Equals(SearchShown, SearchBox.Text, StringComparison.Ordinal))
            ApplySearch();

        base.Update(gameTime);
    }

    protected override void LayOut(int width, int height)
    {
        var layout = MainHudLayout.HelpIn(width, height);

        SearchPane.SetBounds(layout.Search);
        SearchBox.SetBounds(new Rectangle(0, 0, layout.Search.Width, layout.Search.Height));
        ClearButton.SetBounds(layout.Clear);
        NoMatch.SetBounds(layout.Topics);
        Viewer.SetBounds(layout.Topic);

        //the list holds the rows that fit its height, so a new height makes it again (the panel fills the screen, or not)
        if (List is not null && (List.Height == layout.Topics.Height))
            return;

        if (List is not null)
            RemoveChild(List.Name);

        List = new VirtualizedListView<HelpRow, HelpRowControl>(
            layout.Topics,
            MainHudLayout.HELP_ROW,
            NewRow,
            (row, slot) => row.Bind(slot.Kind == VirtualRowKind.Item ? slot.Item : null, slot.Kind == VirtualRowKind.Item && ReferenceEquals(slot.Item.Topic, Selected)))
        {
            Name = "topics"
        };

        AddChild(List);
        List.SetItems(Shown);

        //the new list shows the selected topic's row, so a change of size does not scroll it away
        for (var index = 0; index < Shown.Count; index++)
            if (ReferenceEquals(Shown[index].Topic, Selected))
                List.EnsureVisible(index);
    }

    private HelpRowControl NewRow(int width, int index)
    {
        var row = new HelpRowControl(width, MainHudLayout.HELP_ROW) { Name = $"row_{index}" };
        row.Clicked += OnRowClicked;

        return row;
    }

    private void OnRowClicked(HelpRow row)
    {
        if (row.Topic is { } topic)
            Select(topic);
        else
            ToggleFold(row.Category);
    }

    private void ApplySearch()
    {
        SearchShown = SearchBox.Text;
        RefreshRows(toTop: true);
    }

    private void RefreshRows(bool toTop = false)
    {
        Shown = HelpTopics.Rows(Topics, SearchShown, Folded);
        List?.SetItems(Shown, toTop);
        NoMatch.Visible = Shown.Count == 0;
    }
}

/// <summary>
///     A row of the topic list of the Help window: a category header, with + while it is folded and - while it is not, or a
///     topic, under its header. The selected topic has the selected fill; the pointer on a row fills it with the row hover
///     colour. A click raises <see cref="Clicked" />.
/// </summary>
internal sealed class HelpRowControl : UIPanel
{
    private const int INDENT = 10;
    private const int PAD = 2;

    private readonly UILabel Text;
    private bool Hovered;

    public HelpRowControl(int width, int height)
    {
        Width = width;
        Height = height;
        Visible = false;

        Text = HudText.Label("text", ThemeRoles.Text);
        AddChild(Text);
    }

    /// <summary>The row that the control shows, or null.</summary>
    public HelpRow? Row { get; private set; }

    /// <summary>True while the row is the selected topic.</summary>
    public bool IsSelected { get; private set; }

    internal string TextShown => Text.Text;

    public event Action<HelpRow>? Clicked;

    protected internal override Color? DrawnBackgroundColor
        => IsSelected ? ThemeColor(ThemeRoles.RowSelected)
            : Hovered ? ThemeColor(ThemeRoles.RowHover) : null;

    /// <summary>Shows a row, or hides the control for null.</summary>
    public void Bind(HelpRow? row, bool selected)
    {
        Row = row;
        Visible = row is not null;
        IsSelected = selected;

        if (row is null)
            return;

        var x = row.IsHeader ? PAD : INDENT;
        Text.SetBounds(new Rectangle(x, 0, Math.Max(0, Width - x - PAD), Height));
        Text.Text = row.IsHeader ? $"{(row.Folded ? "+" : "-")} {row.Category}" : row.Topic!.Title;
        Text.SetForegroundRole(row.IsHeader ? ThemeRoles.TextTitle : selected ? ThemeRoles.TextSelected : ThemeRoles.Text);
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
        if ((e.Button == MouseButton.Left) && Row is { } row)
            Clicked?.Invoke(row);

        e.Handled = true;
    }
}
