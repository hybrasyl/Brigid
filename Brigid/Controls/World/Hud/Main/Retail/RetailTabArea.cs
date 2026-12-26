#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main.Retail;

/// <summary>
///     The tab area of a retail layout (BRIG-156 D-E12): the part of each tab, of which only those of the tab that is active
///     show. The Chat tab and the message history are one view with other channels, and the two Stats pages are one part.
/// </summary>
internal sealed class RetailTabArea : HudBarPanel
{
    private static readonly ChatTab ChatLines = new("Chat", Enum.GetValues<ChatChannel>().Where(Chat.ShowsInChatPanel).ToHashSet());
    private static readonly ChatTab HistoryLines = new("History", Enum.GetValues<ChatChannel>().Where(Chat.ShowsInOrangeBar).ToHashSet());

    private readonly RetailTabState Tabs;
    private readonly RetailAbilityGrid[] Grids;
    private readonly DividerLine ToolDivider;

    public RetailTabArea(RetailTabState tabs, RetailHudSources sources, HudTooltip tooltip, ClockWedgeCache wedges, Func<ushort, IconTexture?>? abilityIcon)
        : base(ThemeRoles.HudBox, Rectangle.Empty)
    {
        Name = "tab_area";
        Tabs = tabs;
        Inventory = new RetailInventoryTab(sources.Inventory);
        AddChild(Inventory);

        Grids = RetailAbilityPage.All
                                 .Select(page => new RetailAbilityGrid(page, sources.Skills, sources.Spells, tooltip, wedges, abilityIcon))
                                 .ToArray();

        foreach (var grid in Grids)
        {
            grid.UseRequested += (isSpell, slot) => AbilityUseRequested?.Invoke(isSpell, slot);
            grid.DetailsRequested += (isSpell, slot) => AbilityDetailsRequested?.Invoke(isSpell, slot);
            grid.SwapRequested += (isSpell, from, to) => AbilitySwapRequested?.Invoke(isSpell, from, to);
            AddChild(grid);
        }

        ToolDivider = new DividerLine(RetailTabLayout.ToolDivider(3), ThemeRoles.Border) { Name = "tool_divider" };
        AddChild(ToolDivider);

        var lines = RetailTabLayout.ChatLines(3);
        ChatView = new ChatLogView(sources.Chat, lines, lines.Height);
        AddChild(ChatView);
        Stats = new RetailStatsTab();
        AddChild(Stats);

        Tabs.Activated += OnActivated;
    }

    internal RetailInventoryTab Inventory { get; }
    internal ChatLogView ChatView { get; }
    internal RetailStatsTab Stats { get; }

    /// <summary>A double click on an ability: whether it is a spell, and its slot.</summary>
    public event Action<bool, byte>? AbilityUseRequested;

    /// <summary>A right click on an ability: its castable popup.</summary>
    public event Action<bool, byte>? AbilityDetailsRequested;

    /// <summary>An ability dropped on another slot of its book.</summary>
    public event Action<bool, byte, byte>? AbilitySwapRequested;

    internal RetailAbilityGrid GridOf(string name) => Grids.First(grid => grid.Name == name);

    /// <summary>Puts the area at <paramref name="bounds" /> and shows the parts of the active tab in it.</summary>
    public void LayOut(Rectangle bounds)
    {
        SetBounds(bounds);
        var inside = new Rectangle(0, 0, bounds.Width, bounds.Height);
        var (tab, rows) = (Tabs.ActiveTab, Tabs.Rows);

        Inventory.Visible = tab == HudTab.Inventory;
        Inventory.SetBounds(inside);
        Inventory.LayOut(rows);

        foreach (var grid in Grids)
        {
            grid.Visible = grid.Page.Tab == tab;
            grid.SetBounds(inside);
            grid.LayOut(rows);
        }

        ToolDivider.Visible = tab == HudTab.Tools;
        ToolDivider.SetBounds(RetailTabLayout.ToolDivider(rows));

        Stats.Visible = tab is HudTab.Stats or HudTab.ExtendedStats;
        Stats.SetBounds(inside);
        Stats.LayOut(rows, tab == HudTab.ExtendedStats);

        ChatView.Visible = tab is HudTab.Chat or HudTab.MessageHistory;

        if (!ChatView.Visible)
            return;

        var lines = RetailTabLayout.ChatLines(rows);
        ChatView.Place(lines, lines.Height);

        //the lines of the other tab open at the newest; the same lines keep their scroll position
        ChatView.ShowTab(tab == HudTab.Chat ? ChatLines : HistoryLines);
    }

    //a drop between the cells: the inventory tab lets the mouse through there
    public override void OnDragDrop(DragDropEvent e)
    {
        if (Inventory.Visible)
            Inventory.OnDragDrop(e);
    }

    public override void Dispose()
    {
        Tabs.Activated -= OnActivated;
        base.Dispose();
    }

    //the key of the chat goes to the newest line, also while the chat shows, as on retail; an expand keeps the place
    private void OnActivated()
    {
        if (ChatView.Visible)
            ChatView.ScrollToNewest();
    }
}
