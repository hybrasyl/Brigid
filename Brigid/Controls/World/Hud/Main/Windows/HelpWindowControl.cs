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
///     with no case, and no fold. The Report button is under the list. The window shows its topic again each time
///     it opens, so the keys topic shows the keys now. The panel can fill the screen, so the content lays out at each size that it gets.
/// </summary>
internal sealed class HelpWindowControl : HudWindowContent
{
    private const int SEARCH_LENGTH = 32;
    private const int HEADER_INDENT = 2;
    private const int TOPIC_INDENT = 10;
    private const string NO_MATCH = "No topic matches.";

    /// <summary>The body size of a topic; the headings scale with it, so they are smaller too.</summary>
    internal const int TOPIC_TEXT_SIZE = 12;

    private readonly IReadOnlyList<HelpTopic> Topics;
    private readonly HashSet<string> Folded = new(StringComparer.OrdinalIgnoreCase);
    private readonly InputSlotPane SearchPane;
    private readonly UITextBox SearchBox;
    private readonly TextButton ClearButton;
    private readonly UILabel NoMatch;
    private readonly MarkdownScrollView Viewer;
    private readonly TextButton ReportButton;
    private VirtualizedListView<HelpRow, HudTextRow<HelpRow>>? List;
    private string SearchShown = string.Empty;
    private IReadOnlyList<HelpRow> Shown = [];
    private readonly KeyLabelStamp KeysNamed = new();

    public HelpWindowControl(IReadOnlyList<HelpTopic> topics)
    {
        Name = "help_window";
        Topics = topics;

        //the search box ends the typing on Enter or Escape and on a press outside it, so it does not hold the world keys
        SearchBox = HudText.Field("search", SEARCH_LENGTH);
        SearchPane = new InputSlotPane { Name = "search_pane", EndsTypingOnEnterOrEscape = true, EndsTypingOnPressOutside = true };
        SearchPane.AddChild(SearchBox);
        AddChild(SearchPane);

        ClearButton = new TextButton("X", MainHudLayout.HELP_SEARCH_HEIGHT, ButtonTier.Normal)
        {
            Name = "clear_search",
            TooltipLines = ButtonTooltip.Text("Clear the search")
        };
        ClearButton.Clicked += ClearSearch;
        AddChild(ClearButton);

        NoMatch = HudText.Label("no_match", ThemeRoles.TextDisabled, HorizontalAlignment.Center);
        NoMatch.Text = NO_MATCH;
        AddChild(NoMatch);

        Viewer = new MarkdownScrollView(textSize: TOPIC_TEXT_SIZE) { Name = "topic" };
        AddChild(Viewer);

        ReportButton = new TextButton("Report", 0, ButtonTier.Normal)
        {
            Name = "report_button",
            TooltipLines = ButtonTooltip.Text("Report a bug or send feedback")
        };
        ReportButton.Clicked += () => ReportRequested?.Invoke();
        AddChild(ReportButton);

        Selected = topics.FirstOrDefault();
        RefreshRows();
    }

    /// <summary>The player wants the Report window (BRIG-229).</summary>
    public event Action? ReportRequested;

    /// <summary>The topic that shows, or null when there are no topics.</summary>
    public HelpTopic? Selected { get; private set; }

    /// <summary>The rows of the topic list now.</summary>
    internal IReadOnlyList<HelpRow> RowsShown => Shown;

    internal bool NoMatchShown => NoMatch.Visible;

    internal UITextBox Search => SearchBox;

    internal TextButton Clear => ClearButton;

    internal MarkdownScrollView TopicView => Viewer;

    internal IEnumerable<HudTextRow<HelpRow>> Rows => List?.Children.OfType<HudTextRow<HelpRow>>() ?? [];

    internal void BindRowsNow() => List?.BindRowsNow();

    /// <summary>
    ///     The panel opened, or a key changed: the selected topic shows again from its top, made now, and the search finds
    ///     the topics again, because a topic's text names the keys now.
    /// </summary>
    public void ShowAgain() => NameKeysAgain(toTop: true);

    private void NameKeysAgain(bool toTop)
    {
        KeysNamed.Mark();

        if (Selected is { } topic)
            Viewer.SetMarkdown(topic.Text(), toTop);

        RefreshRows();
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

        //a change of the keyboard layout names the keys again, and the reader keeps the place in the topic
        if (KeysNamed.Changed)
            NameKeysAgain(toTop: false);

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
        ReportButton.SetBounds(layout.Report);

        if (List is null)
        {
            List = new VirtualizedListView<HelpRow, HudTextRow<HelpRow>>(
                layout.Topics,
                MainHudLayout.HELP_ROW,
                NewRow,
                BindRow)
            {
                Name = "topics"
            };

            AddChild(List);
            List.SetItems(Shown);
        } else
            List.SetBounds(layout.Topics);

        //the list shows the selected topic's row, so a change of size (the panel fills the screen, or not) does not hide it
        for (var index = 0; index < Shown.Count; index++)
            if (ReferenceEquals(Shown[index].Topic, Selected))
                List.EnsureVisible(index);
    }

    //a category header, with + while it is folded and - while it is not, in the title colour; or a topic, under its header
    private void BindRow(HudTextRow<HelpRow> row, VirtualRow<HelpRow> slot)
    {
        if (slot.Kind != VirtualRowKind.Item)
        {
            row.Bind(null, string.Empty, selected: false);

            return;
        }

        var item = slot.Item;

        if (item.IsHeader)
            row.Bind(item, HudText.FoldHeader(item.Category, item.Folded), selected: false, indent: HEADER_INDENT, role: ThemeRoles.TextTitle);
        else
            row.Bind(item, item.Topic!.Title, ReferenceEquals(item.Topic, Selected), indent: TOPIC_INDENT);
    }

    private HudTextRow<HelpRow> NewRow(int width, int index)
    {
        var row = new HudTextRow<HelpRow>(width, MainHudLayout.HELP_ROW) { Name = $"row_{index}" };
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
