#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Data.Repositories;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
using Brigid.ViewModel;
using WorldListModel = Brigid.ViewModel.WorldList;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     The Community window of the new HUD (BRIG-154, D46): a compact panel with the Social, Guild and Conquest tabs, in
///     place of the Aisling list (<c>WorldListControl</c>), which the classic HUDs keep.
///     <para>
///         The Social tab has the Friends, Family and Ignore buttons, the social status (a drop-down with the status icons),
///         the filter row (the class, a level range, CL and Apply) and the world list. A row shows the status icon, the
///         name in its colour, and "level species class, location" with the parts that the server sends; retail sends the
///         class, so a row reads "Name  Priest", and the title shows in the row's tooltip. The level fields are disabled
///         while no entry has a level. A double click on a row whispers; a right click opens the player menu, except on
///         the player's own row.
///     </para>
///     <para>
///         The Guild tab shows "Not yet implemented." until BRIG-197; the Conquest tab is disabled. The window asks for the
///         list (<see cref="ListRequested" />) when it opens and when the Social tab shows.
///     </para>
/// </summary>
internal sealed class CommunityWindowControl : HudWindowContent
{
    public const int SOCIAL = 0;
    public const int GUILD = 1;
    public const int CONQUEST = 2;

    private const string NOT_YET = "Not yet implemented.";

    private readonly WorldListModel Source;
    private readonly HudTooltip Tooltip;
    private readonly Func<string> PlayerName;
    private readonly bool Hybrasyl;
    private readonly TabStrip Tabs;
    private readonly UIPanel SocialPage;
    private readonly UILabel PageText;
    private readonly TextButton[] PageButtons;
    private readonly DropDown StatusBox;
    private readonly DropDown ClassBox;
    private readonly InputSlotPane LevelPane;
    private readonly UITextBox LowestBox;
    private readonly UILabel Dash;
    private readonly UITextBox HighestBox;
    private readonly TextButton ClearButton;
    private readonly TextButton ApplyButton;
    private readonly HashSet<string> Family = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> Friends = new(StringComparer.OrdinalIgnoreCase);
    private VirtualizedListView<WorldListEntry, CommunityRow>? List;
    private IReadOnlyList<WorldListEntry> Shown = [];

    /// <param name="source">The world list that the server sends.</param>
    /// <param name="tooltip">The tooltip of the HUD, which shows the title of a row.</param>
    /// <param name="hybrasyl">True on a Hybrasyl server, which names the Priest and Monk paths Archon and Animist.</param>
    /// <param name="playerName">The player's name: the player's own row opens no player menu.</param>
    public CommunityWindowControl(WorldListModel source, HudTooltip tooltip, bool hybrasyl, Func<string> playerName)
    {
        Name = "community_window";
        Source = source;
        Tooltip = tooltip;
        PlayerName = playerName;
        Hybrasyl = hybrasyl;

        Tabs = new TabStrip(["Social", "Guild", "Conquest"], MainHudLayout.COMMUNITY_TAB_WIDTH, MainHudLayout.COMMUNITY_TAB_HEIGHT, MainHudLayout.COMMUNITY_GAP) { Name = "tabs" };
        Tabs.SetTabEnabled(CONQUEST, false);
        Tabs.TabClicked += ShowTab;
        AddChild(Tabs);

        PageText = HudText.Label("page_text", ThemeRoles.TextDisabled, HorizontalAlignment.Center);
        PageText.Text = NOT_YET;
        AddChild(PageText);

        SocialPage = new UIPanel { Name = "social", IsPassThrough = true };
        AddChild(SocialPage);

        PageButtons =
        [
            PageButton("friends", "Friends", () => FriendsRequested?.Invoke()),
            PageButton("family", "Family", () => FamilyRequested?.Invoke()),
            PageButton("ignore", "Ignore", () => IgnoreRequested?.Invoke())
        ];

        //the drop-downs open over the rows under them, so they draw and take the mouse above the list
        StatusBox = new DropDown(UiComponentRepository.SocialStatusNames, MainHudLayout.COMMUNITY_STATUS_WIDTH, MainHudLayout.COMMUNITY_ROW)
        {
            Name = "status",
            ZIndex = 3,
            IconRoles = ThemeRoles.StatusIcons
        };
        StatusBox.SelectionChanged += index => StatusChanged?.Invoke((SocialStatus)index);
        SocialPage.AddChild(StatusBox);

        ClassBox = new DropDown(CommunityFilter.ClassNames(hybrasyl), MainHudLayout.COMMUNITY_CLASS_WIDTH, MainHudLayout.COMMUNITY_FILTER_ROW)
        {
            Name = "class_filter",
            ZIndex = 2
        };
        SocialPage.AddChild(ClassBox);

        //the level fields end the typing on Enter or Escape, on a press outside them, and when the window closes, so a
        //focused field does not hold the keys or the mouse (the filter of the Vault window does the same)
        LevelPane = new InputSlotPane { Name = "level_pane", EndsTypingOnEnterOrEscape = true };
        SocialPage.AddChild(LevelPane);
        LowestBox = LevelBox("lowest_level");
        Dash = HudText.Label("dash", ThemeRoles.Text, HorizontalAlignment.Center);
        Dash.Text = "—";
        LevelPane.AddChild(Dash);
        HighestBox = LevelBox("highest_level");

        ClearButton = PageButton("clear", "CL", ClearFilter);
        ClearButton.TooltipLines = ButtonTooltip.Text("Clear the filter");
        ApplyButton = PageButton("apply", "Apply", ApplyFilter);

        Source.Changed += Refresh;
        ShowTab(SOCIAL);
    }

    /// <summary>Friends: the window asks for the Friends modal.</summary>
    public event Action? FriendsRequested;

    /// <summary>Family: the window asks for the Family modal.</summary>
    public event Action? FamilyRequested;

    /// <summary>Ignore: the window asks for the Ignore modal.</summary>
    public event Action? IgnoreRequested;

    /// <summary>The player picked a social status.</summary>
    public event Action<SocialStatus>? StatusChanged;

    /// <summary>A double click on a row: whisper to the Aisling.</summary>
    public event Action<string>? WhisperRequested;

    /// <summary>A right click on a row: the player menu for the Aisling, at the screen point.</summary>
    public event Action<string, int, int>? PlayerMenuRequested;

    /// <summary>The window needs the list from the server: it opened, or the Social tab showed.</summary>
    public event Action? ListRequested;

    /// <summary>The filter that the list shows.</summary>
    public CommunityFilter Filter { get; private set; } = CommunityFilter.None;

    /// <summary>The tab that shows.</summary>
    public int ShownTab => Tabs.SelectedIndex;

    /// <summary>The entries that the list shows, after the filter.</summary>
    public IReadOnlyList<WorldListEntry> ShownEntries => Shown;

    internal IEnumerable<CommunityRow> RowControls => List?.Children.OfType<CommunityRow>() ?? [];

    internal bool LevelFieldsEnabled => LowestBox.Enabled;

    internal DropDown StatusPicker => StatusBox;

    internal DropDown ClassPicker => ClassBox;

    internal UITextBox LowestLevel => LowestBox;

    internal UITextBox HighestLevel => HighestBox;

    /// <summary>The panel opened: the Social tab shows and the list comes again.</summary>
    public void Opened() => ShowTab(SOCIAL);

    /// <summary>Shows the player's status, with no <see cref="StatusChanged" />.</summary>
    public void ShowStatus(SocialStatus status) => StatusBox.SetSelected((int)status);

    /// <summary>The family names, which show in hot pink.</summary>
    public void SetFamilyNames(IEnumerable<string> names)
    {
        Family.Clear();
        Family.UnionWith(names);
        BindRows();
    }

    /// <summary>The friend names, which show in lime.</summary>
    public void SetFriendNames(IEnumerable<string> names)
    {
        Friends.Clear();
        Friends.UnionWith(names.Where(name => !string.IsNullOrWhiteSpace(name)));
        BindRows();
    }

    /// <summary>A press outside the focused level field ends the typing, so the press reaches what is under it.</summary>
    public void EndTypingOnPressOutside(int screenX, int screenY)
    {
        foreach (var box in (UITextBox[])[LowestBox, HighestBox])
            if (box.IsFocused && !box.ContainsPoint(screenX, screenY))
                box.IsFocused = false;
    }

    /// <summary>The level fields give up the keys: the window closed.</summary>
    public void EndTyping()
    {
        LowestBox.IsFocused = false;
        HighestBox.IsFocused = false;
    }

    /// <summary>Applies the class and the levels of the filter row.</summary>
    public void ApplyFilter()
    {
        Filter = new CommunityFilter((CommunityClass)Math.Max(0, ClassBox.SelectedIndex), LevelOf(LowestBox), LevelOf(HighestBox));
        Refresh(true);
    }

    /// <summary>CL: the filter shows every Aisling again, and the filter row empties.</summary>
    public void ClearFilter()
    {
        ClassBox.SetSelected(0);
        LowestBox.Text = string.Empty;
        HighestBox.Text = string.Empty;
        Filter = CommunityFilter.None;
        Refresh(true);
    }

    public override void Dispose()
    {
        Source.Changed -= Refresh;
        base.Dispose();
    }

    protected override void LayOut(int width, int height)
    {
        var layout = MainHudLayout.CommunityIn(width, height);

        Place(Tabs, layout.Tabs);
        PageText.SetBounds(layout.Page);
        SocialPage.SetBounds(new Rectangle(0, 0, width, height));

        for (var i = 0; i < PageButtons.Length; i++)
            PageButtons[i].SetBounds(layout.Buttons[i]);

        Place(StatusBox, layout.Status);
        Place(ClassBox, layout.ClassFilter);
        var levels = Rectangle.Union(layout.LowestLevel, layout.HighestLevel);
        LevelPane.SetBounds(levels);
        LowestBox.SetBounds(layout.LowestLevel with { X = layout.LowestLevel.X - levels.X, Y = 0 });
        Dash.SetBounds(layout.Dash with { X = layout.Dash.X - levels.X, Y = 0 });
        HighestBox.SetBounds(layout.HighestLevel with { X = layout.HighestLevel.X - levels.X, Y = 0 });
        ClearButton.SetBounds(layout.Clear);
        ApplyButton.SetBounds(layout.Apply);

        //the window has one size, so the list and its rows are made once, at the first layout
        if (List is not null)
            return;

        List = new VirtualizedListView<WorldListEntry, CommunityRow>(
            layout.List,
            MainHudLayout.COMMUNITY_LIST_ROW,
            (rowWidth, index) => WatchRow(new CommunityRow(rowWidth, MainHudLayout.COMMUNITY_LIST_ROW) { Name = $"row_{index}" }),
            BindRow)
        {
            Name = "list"
        };

        SocialPage.AddChild(List);
        Refresh();
    }

    private void ShowTab(int index)
    {
        Tabs.SetSelected(index);
        SocialPage.Visible = index == SOCIAL;
        PageText.Visible = index != SOCIAL;

        if (index == SOCIAL)
            ListRequested?.Invoke();
    }

    private TextButton PageButton(string name, string text, Action onClick)
    {
        var button = new TextButton(text, MainHudLayout.COMMUNITY_BUTTON_WIDTH, MainHudLayout.COMMUNITY_ROW) { Name = name };
        button.Clicked += () => onClick();
        SocialPage.AddChild(button);

        return button;
    }

    private UITextBox LevelBox(string name)
    {
        var box = new UITextBox
        {
            Name = name,
            MaxLength = 3,
            DigitsOnly = true,
            FocusedBackgroundColor = DialogPalette.InputFocus
        };

        box.SetForegroundRole(ThemeRoles.InputText);
        LevelPane.AddChild(box);

        return box;
    }

    private static int? LevelOf(UITextBox box) => int.TryParse(box.Text, out var level) ? level : null;

    //the list follows the filter and the server's list: a new filter shows the top of the list, and a list from the
    //server keeps the scroll. The level fields take a value only while an entry has a level, and a field that is disabled
    //gives up the keys
    private void Refresh() => Refresh(false);

    private void Refresh(bool toTop)
    {
        Shown = Source.Entries.Where(Filter.Matches).ToList();
        List?.SetItems(Shown, toTop);

        var levels = Source.Entries.Any(entry => entry.Level is not null);
        LowestBox.Enabled = levels;
        HighestBox.Enabled = levels;

        if (!levels)
            EndTyping();
    }

    private void BindRows() => List?.Refresh();

    private void BindRow(CommunityRow row, VirtualRow<WorldListEntry> slot)
    {
        if (slot.Kind != VirtualRowKind.Item)
        {
            row.Bind(null, string.Empty, NameKind.Other, Color.Transparent);

            return;
        }

        var entry = slot.Item;
        row.Bind(entry, WorldListRules.DetailText(entry, Hybrasyl), WorldListRules.KindOf(entry, Family, Friends), WorldListRules.NameColor(entry, Family, Friends));
    }

    //the row's title shows in the HUD's tooltip; a click on the row whispers or opens the player menu
    private CommunityRow WatchRow(CommunityRow row)
    {
        row.PointerEntered += _ =>
        {
            if (row.Entry is { Title: { Length: > 0 } title })
                Tooltip.ShowAtPointer(row, () => [TooltipLine.Themed(title, ThemeRoles.Text)]);
        };
        row.PointerLeft += Tooltip.HideFor;
        row.WhisperRequested += name => WhisperRequested?.Invoke(name);
        row.MenuRequested += (name, x, y) =>
        {
            if (!string.Equals(name, PlayerName(), StringComparison.OrdinalIgnoreCase))
                PlayerMenuRequested?.Invoke(name, x, y);
        };

        return row;
    }
}

/// <summary>
///     A row of the Community window's world list: the status icon, the name in its colour (family, a friend, or the
///     server's colour), and the detail text in the text role. It takes its own clicks: a double click whispers, a right
///     click opens the player menu. The pointer on it fills it with the row hover colour.
/// </summary>
internal sealed class CommunityRow : UIPanel
{
    private const int ICON_GAP = 3;

    /// <summary>The width of the name column: a name has at most 12 letters.</summary>
    public const int NAME_WIDTH = 84;

    private readonly StatusIcon Icon;
    private readonly UILabel NameText;
    private readonly UILabel DetailText;
    private bool Hovered;

    public CommunityRow(int width, int height)
    {
        Width = width;
        Height = height;
        Visible = false;

        var iconSize = height - 2;
        Icon = new StatusIcon { Name = "status", X = 1, Y = 1, Width = iconSize, Height = iconSize, IsHitTestVisible = false };
        AddChild(Icon);

        var nameX = iconSize + 2 * ICON_GAP;
        NameText = HudText.Label("name", ThemeRoles.Text);
        NameText.SetBounds(new Rectangle(nameX, 0, NAME_WIDTH, height));
        AddChild(NameText);

        DetailText = HudText.Label("detail", ThemeRoles.Text);
        DetailText.SetBounds(new Rectangle(nameX + NAME_WIDTH + ICON_GAP, 0, width - nameX - NAME_WIDTH - ICON_GAP, height));
        AddChild(DetailText);
    }

    /// <summary>The entry that the row shows, or null.</summary>
    public WorldListEntry? Entry { get; private set; }

    internal string NameShown => NameText.Text;

    internal string DetailShown => DetailText.Text;

    internal bool IconShown => Icon.Visible;

    /// <summary>What the name is to the player, which sets its colour. Internal for the tests.</summary>
    internal NameKind Kind { get; private set; }

    public event Action<string>? WhisperRequested;

    public event Action<string, int, int>? MenuRequested;

    protected internal override Color? DrawnBackgroundColor => Hovered ? ThemeColor(ThemeRoles.RowHover) : null;

    /// <summary>Shows an entry, or hides the row for null. A status with no art and no legacy frame shows no icon.</summary>
    public void Bind(WorldListEntry? entry, string detail, NameKind kind, Color nameColor)
    {
        Entry = entry;
        Kind = kind;
        Visible = entry is not null;

        if (entry is null)
            return;

        Icon.Visible = Icon.Show(entry.SocialStatus, StatusIcon.NemotsFrame);
        NameText.Text = entry.Name;
        NameText.ForegroundColor = nameColor;
        DetailText.Text = detail;
    }

    public override void OnMouseEnter() => Hovered = true;

    public override void OnMouseLeave() => Hovered = false;

    public override void ResetInteractionState()
    {
        Hovered = false;
        base.ResetInteractionState();
    }

    public override void OnDoubleClick(DoubleClickEvent e)
    {
        if ((e.Button == MouseButton.Left) && Entry is { } entry)
            WhisperRequested?.Invoke(entry.Name);

        e.Handled = true;
    }

    public override void OnClick(ClickEvent e)
    {
        if ((e.Button == MouseButton.Right) && Entry is { } entry)
            MenuRequested?.Invoke(entry.Name, e.ScreenX, e.ScreenY);

        e.Handled = true;
    }
}
