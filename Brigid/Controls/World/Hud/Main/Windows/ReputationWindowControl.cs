#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     A row of the Reputation window: a faction, or a culture's representative NPC, and the player's standing with it.
/// </summary>
/// <param name="Name">The faction, or the culture's representative NPC.</param>
/// <param name="Standing">The standing, as the server names it.</param>
/// <param name="Champion">True for the one faction that the player champions, to learn an ability.</param>
/// <param name="Locked">True for a faction or culture that the player knows of and has not met: its standing is unknown.</param>
/// <param name="Hidden">True for a row whose standing the server does not show.</param>
internal sealed record ReputationEntry(string Name, string Standing, bool Champion = false, bool Locked = false, bool Hidden = false)
{
    /// <summary>The standing that the row shows: <c>???</c> for a locked or hidden row.</summary>
    public string StandingShown => Locked || Hidden ? "???" : Standing;

    /// <summary>The mark at the left of the row: the lock first, then the champion, else none.</summary>
    public string? MarkRole => Locked ? ThemeRoles.IconReputationLocked : Champion ? ThemeRoles.IconReputationChampion : null;
}

/// <summary>
///     The Reputation window of the new HUD (BRIG-196, D47, D62): a compact panel with the Factions, Cultures and Religion
///     tabs, each a list of rows with a scroll bar. A row shows its mark (the champion, the lock), the name and the standing
///     (<see cref="ReputationEntry" />). No packet sends the standings yet, so Factions and Cultures say "No standings
///     yet.", and Religion says "Not yet implemented." (Sabrael, 2026-12-08). It takes the place of the Factions window of
///     D30.
/// </summary>
internal sealed class ReputationWindowControl : HudWindowContent
{
    public const int FACTIONS = 0;
    public const int CULTURES = 1;
    public const int RELIGION = 2;

    public const int ROW_HEIGHT = 18;
    private const string NO_STANDINGS = "No standings yet.";
    private const string NOT_YET = "Not yet implemented.";

    private readonly TabStrip Tabs;
    private readonly UILabel EmptyText;
    private readonly IReadOnlyList<ReputationEntry>[] Lists = [[], [], []];
    private VirtualizedListView<ReputationEntry, ReputationRow>? List;

    public ReputationWindowControl()
    {
        Name = "reputation_window";

        Tabs = new TabStrip(["Factions", "Cultures", "Religion"], MainHudLayout.COMMUNITY_TAB_WIDTH, MainHudLayout.COMMUNITY_TAB_HEIGHT, MainHudLayout.COMMUNITY_GAP)
        {
            Name = "tabs"
        };
        Tabs.TabClicked += ShowTab;
        AddChild(Tabs);

        EmptyText = HudText.Label("empty", ThemeRoles.TextDisabled, HorizontalAlignment.Center);
        AddChild(EmptyText);

        Tabs.SetSelected(FACTIONS);
    }

    /// <summary>The tab that shows.</summary>
    public int ShownTab => Tabs.SelectedIndex;

    internal string EmptyShown => EmptyText.Visible ? EmptyText.Text : string.Empty;

    internal IEnumerable<ReputationRow> Rows => List?.Children.OfType<ReputationRow>() ?? [];

    internal void BindRowsNow() => List?.BindRowsNow();

    /// <summary>The factions and the cultures that the server sends; Religion has none until it is built.</summary>
    public void SetStandings(IReadOnlyList<ReputationEntry> factions, IReadOnlyList<ReputationEntry> cultures)
    {
        Lists[FACTIONS] = factions;
        Lists[CULTURES] = cultures;
        ShowTab(ShownTab);
    }

    protected override void LayOut(int width, int height)
    {
        Place(Tabs, new Rectangle(0, 0, Tabs.Width, Tabs.Height));

        var listTop = Tabs.Height + MainHudLayout.COMMUNITY_GAP;
        var list = new Rectangle(0, listTop, width, height - listTop);
        EmptyText.SetBounds(list);

        //the window has one size, so the list and its rows are made once, at the first layout
        if (List is not null)
            return;

        List = new VirtualizedListView<ReputationEntry, ReputationRow>(
            list,
            ROW_HEIGHT,
            (rowWidth, index) => new ReputationRow(rowWidth, ROW_HEIGHT) { Name = $"row_{index}" },
            (row, slot) => row.Bind(slot.Kind == VirtualRowKind.Item ? slot.Item : null))
        {
            Name = "list"
        };

        AddChild(List);
        ShowTab(ShownTab);
    }

    private void ShowTab(int index)
    {
        Tabs.SetSelected(index);
        var entries = Lists[index];
        List?.SetItems(entries);
        EmptyText.Text = index == RELIGION ? NOT_YET : NO_STANDINGS;
        EmptyText.Visible = entries.Count == 0;
    }
}

/// <summary>A row of the Reputation window: the mark, the name, and the standing at the right.</summary>
internal sealed class ReputationRow : UIPanel
{
    private const int GAP = 4;
    private const int STANDING_WIDTH = 90;

    private readonly RoleIcon Mark;
    private readonly UILabel NameText;
    private readonly UILabel StandingText;

    public ReputationRow(int width, int height)
    {
        Width = width;
        Height = height;
        Visible = false;

        var markSize = height - 4;
        Mark = new RoleIcon { Name = "mark" };
        Mark.SetBounds(new Rectangle(2, 2, markSize, markSize));
        AddChild(Mark);

        var nameX = markSize + 2 * GAP;
        StandingText = HudText.Label("standing", ThemeRoles.Text, HorizontalAlignment.Right);
        StandingText.SetBounds(new Rectangle(width - STANDING_WIDTH - GAP, 0, STANDING_WIDTH, height));
        AddChild(StandingText);

        NameText = HudText.Label("name", ThemeRoles.Text);
        NameText.SetBounds(new Rectangle(nameX, 0, StandingText.X - nameX - GAP, height));
        AddChild(NameText);
    }

    internal string NameShown => NameText.Text;

    internal string StandingShown => StandingText.Text;

    internal string? MarkShown => Mark.Role;

    /// <summary>Shows an entry, or hides the row for null.</summary>
    public void Bind(ReputationEntry? entry)
    {
        Visible = entry is not null;

        if (entry is null)
            return;

        Mark.Role = entry.MarkRole;
        NameText.Text = entry.Name;
        StandingText.Text = entry.StandingShown;
    }
}
