#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main.Retail;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Systems;
using Brigid.Systems.Keybinds;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>What the parts of a retail layout show; null for the player's own state in <c>WorldState</c>.</summary>
internal sealed record RetailHudSources(Chat Chat, Inventory Inventory, SkillBook Skills, SpellBook Spells);

/// <summary>
///     The parts of the HUD that show on a retail layout only (BRIG-156 D-E10, D-E12): the frame around the world, the tab
///     area with its tabs, the chat input, the health and mana columns or meters, the texts, the effect strip and the
///     buttons. <see cref="SetLayout" /> puts them at the rectangles of Regular or Mini. The world screen gives each value to
///     <see cref="MainHudControl" />, which passes it on to the parts of each layout, and does the actions of the events.
/// </summary>
internal sealed class RetailHudControl : UIPanel
{
    //the tab row of the expanded area of Mini moves up over the world, so it has a surface of its own
    private const int TAB_ROW_HEIGHT = 28;

    //the box of a text line is larger than the line
    private const int BOX_PAD_X = 4;
    private const int BOX_PAD_Y = 2;

    private const int SERVER_ICON = 12;

    private const int INPUT_HEIGHT = 14;

    //a tab of 23 px has room for two letters; the tooltip has the name
    private static readonly string[] TabTexts = ["In", "Sk", "Sp", "Ch", "St", "To"];

    private static readonly (string Name, CommandId Command)[] TabNames =
    [
        ("Inventory", CommandId.World_TabInventory),
        ("Skills", CommandId.World_TabSkills),
        ("Spells", CommandId.World_TabSpells),
        ("Chat", CommandId.World_TabChat),
        ("Stats", CommandId.World_TabStats),
        ("Tools", CommandId.World_TabTools)
    ];

    private static readonly ChatTab ChatLines = new("Chat", Enum.GetValues<ChatChannel>().Where(Chat.ShowsInChatPanel).ToHashSet());
    private static readonly ChatTab HistoryLines = new("History", Enum.GetValues<ChatChannel>().Where(Chat.ShowsInOrangeBar).ToHashSet());

    private readonly HudTooltip Tooltip;
    private readonly Chat Log;

    private readonly HudBarPanel TopEdge;
    private readonly HudBarPanel LeftEdge;
    private readonly HudBarPanel RightEdge;
    private readonly HudBarPanel BottomBar;
    private readonly HudBarPanel TabRowSurface;
    private readonly HudBarPanel TabArea;

    private readonly HudBox OrangeBox;
    private readonly UILabel OrangeLine;
    private readonly HudBox InputBox;
    private readonly HudBox ServerBox;
    private readonly UILabel ServerName;
    private readonly RoleIcon SecureIcon;
    private readonly RoleIcon LatencyIcon;
    private readonly UILabel NameText;
    private readonly UILabel ZoneText;
    private readonly UILabel TileText;
    private readonly UILabel WeightText;
    private readonly UILabel HealthText;
    private readonly UILabel ManaText;

    private readonly SelectableTab[] TabRow = new SelectableTab[RetailTabState.Row.Count];
    private readonly Dictionary<RetailButton, IconButton> Buttons = [];
    private readonly RetailAbilityGrid[] Grids;
    private readonly (HudTab Tab, UIElement Part)[] TabParts;

    private RetailHudRects Rects = RetailHudRects.Regular;
    private long? LatencyMs;
    private (uint Current, uint Max) HealthNow;
    private (uint Current, uint Max) ManaNow;
    private bool GroupIsOpen;
    private bool HasMail;

    /// <param name="sources">What the parts show.</param>
    /// <param name="tooltip">The tooltip of the HUD.</param>
    /// <param name="wedges">The masks of the cooldown swipe, which the HUD owns.</param>
    /// <param name="abilityIcon">The icon of an ability sprite; null for the icons of the renderer.</param>
    public RetailHudControl(RetailHudSources sources, HudTooltip tooltip, ClockWedgeCache wedges, Func<ushort, IconTexture?>? abilityIcon = null)
    {
        Name = "retail_layout";
        Width = ChaosGame.VIRTUAL_WIDTH;
        Height = ChaosGame.VIRTUAL_HEIGHT;
        Tooltip = tooltip;
        Log = sources.Chat;

        //the world area passes the mouse to the world; each surface takes it
        IsPassThrough = true;
        Visible = false;

        TopEdge = AddSurface(ThemeRoles.HudTopBar, "retail_top_edge");
        LeftEdge = AddSurface(ThemeRoles.HudSideEdge, "retail_left_edge");
        RightEdge = AddSurface(ThemeRoles.HudSideEdge, "retail_right_edge");
        BottomBar = AddSurface(ThemeRoles.HudBottomBar, "retail_bottom_bar");

        //the newest message, cut at the end of the line and not squeezed
        OrangeBox = AddBox("orange_bar");
        OrangeLine = OrangeBox.AddLabel("orange_text", Rectangle.Empty, HorizontalAlignment.Left);
        OrangeLine.ShrinkToFit = false;
        InputBox = AddBox("chat_input_box");

        ServerBox = AddBox("server");
        ServerName = ServerBox.AddLabel("server_name", Rectangle.Empty, HorizontalAlignment.Left);
        SecureIcon = new RoleIcon { Name = "secure", Role = ThemeRoles.IconHudSecure, Visible = false };
        ServerBox.AddChild(SecureIcon);
        ServerBox.Entered += box => Tooltip.ShowAbove(box, ServerLines);
        ServerBox.Left += Tooltip.Hide;
        ServerBox.Clicked += () => ServerClicked?.Invoke();

        LatencyIcon = new RoleIcon { Name = "latency", Role = HudTopBar.LatencyRoleOf(null), IsHitTestVisible = true };
        LatencyIcon.PointerEntered += icon => Tooltip.ShowAbove(icon, ServerLines);
        LatencyIcon.PointerLeft += Tooltip.HideFor;
        AddChild(LatencyIcon);

        NameText = AddText("name", ThemeRoles.TextTitle, HorizontalAlignment.Center);
        ZoneText = AddText("zone", ThemeRoles.Text, HorizontalAlignment.Center);
        TileText = AddText("tile", ThemeRoles.Text, HorizontalAlignment.Center);
        WeightText = AddText("weight", ThemeRoles.Text, HorizontalAlignment.Center);
        HealthText = AddText("health_text", ThemeRoles.Text, HorizontalAlignment.Center);
        ManaText = AddText("mana_text", ThemeRoles.Text, HorizontalAlignment.Center);

        HealthColumn = AddColumn("health_column", ThemeRoles.HudOrbColumnHealth, DialogPalette.HealthFill, () => MeterLine("Health", HealthNow));
        ManaColumn = AddColumn("mana_column", ThemeRoles.HudOrbColumnMana, DialogPalette.ManaFill, () => MeterLine("Mana", ManaNow));
        HealthMeter = AddMeter("health_meter", ThemeRoles.HudHealthTrack, ThemeRoles.HudHealthFill, DialogPalette.HealthFill, () => MeterLine("Health", HealthNow));
        ManaMeter = AddMeter("mana_meter", ThemeRoles.HudManaTrack, ThemeRoles.HudManaFill, DialogPalette.ManaFill, () => MeterLine("Mana", ManaNow));

        EffectStrip = new HudEffectBar(
            "effect_strip",
            RetailHudRects.Effects,
            Enumerable.Range(0, RetailHudRects.EFFECT_SLOTS).Select(RetailHudRects.EffectSlotAt).ToArray());
        AddChild(EffectStrip);

        AddButton(RetailButton.Legend, ThemeRoles.IconPanelLegend, "Legend");
        AddButton(RetailButton.Map, ThemeRoles.IconWindowMap, "Map", CommandId.World_TownMap);
        AddButton(RetailButton.Group, ThemeRoles.IconWindowGroup, "Group", CommandId.World_GroupPanel);
        AddButton(RetailButton.Settings, ThemeRoles.IconMenuConfig, "Settings", CommandId.World_Settings);
        AddButton(RetailButton.Screenshot, ThemeRoles.IconWindowScreenshot, "Screenshot");
        AddButton(RetailButton.Help, ThemeRoles.IconWindowHelp, "Help", CommandId.World_ToggleHelp);
        AddButton(RetailButton.MailMark, ThemeRoles.IconHudMail, "Unread mail");
        AddButton(RetailButton.GroupOpen, ThemeRoles.StatusGrouped, () => GroupIsOpen ? "Group open" : "Group closed");
        AddButton(RetailButton.PauseMenu, ThemeRoles.IconWindowMenu, "Menu", CommandId.World_TogglePauseMenu);
        AddButton(RetailButton.Boards, ThemeRoles.IconWindowMail, "Boards and mail", CommandId.World_ToggleBoard);
        AddButton(RetailButton.Community, ThemeRoles.IconWindowCommunity, "Aisling list", CommandId.World_ToggleWorldList);
        AddButton(RetailButton.Emotes, ThemeRoles.IconChatEmotes, "Social status", CommandId.World_ToggleSocialStatus);
        AddButton(RetailButton.Expand, ThemeRoles.IconChatMaximize, () => Tabs.IsExpanded ? "Make the tabs smaller" : "Expand the tabs");
        AddButton(RetailButton.LayoutStep, ThemeRoles.IconPanelSwapSides, "Next layout", CommandId.World_ToggleMainHud);

        TabRowSurface = AddSurface(ThemeRoles.HudBottomBar, "tab_row_surface");

        for (var i = 0; i < TabRow.Length; i++)
        {
            var (name, command) = TabNames[i];
            var target = RetailTabState.Row[i];
            var tab = new SelectableTab(TabTexts[i], 0, 0) { Name = $"tab_{name.ToLowerInvariant()}" };
            var lines = HudTooltip.WithKey(() => name, command);
            tab.Clicked += () => Tabs.Activate(target, ShiftHeld());
            tab.Hovered += () => Tooltip.ShowAbove(tab, lines);
            tab.Unhovered += () => Tooltip.HideFor(tab);
            TabRow[i] = tab;
            AddChild(tab);
        }

        //the tab area is over the orange bar and the buttons, which an expanded area covers, as on retail
        TabArea = AddSurface(ThemeRoles.HudBox, "tab_area");
        InventoryTab = new RetailInventoryTab(sources.Inventory);
        InventoryTab.Gold.PointerEntered += bag => Tooltip.ShowAbove(bag, () => [TooltipLine.Themed($"Gold: {HudFormat.Number(Gold)}", ThemeRoles.Text)]);
        InventoryTab.Gold.PointerLeft += Tooltip.HideFor;

        Grids =
        [
            RetailAbilityGrid.ForSkills("skills_tab", sources.Skills, 0, tooltip, wedges, iconSource: abilityIcon),
            RetailAbilityGrid.ForSkills("skills_alt_tab", sources.Skills, 1, tooltip, wedges, iconSource: abilityIcon),
            RetailAbilityGrid.ForSpells("spells_tab", sources.Spells, 0, tooltip, wedges, iconSource: abilityIcon),
            RetailAbilityGrid.ForSpells("spells_alt_tab", sources.Spells, 1, tooltip, wedges, iconSource: abilityIcon),
            RetailAbilityGrid.ForSkills("tool_skills", sources.Skills, 2, tooltip, wedges, half: true, iconSource: abilityIcon),
            RetailAbilityGrid.ForSpells("tool_spells", sources.Spells, 2, tooltip, wedges, half: true, iconSource: abilityIcon)
        ];

        foreach (var grid in Grids)
        {
            grid.UseRequested += (isSpell, slot) => AbilityUseRequested?.Invoke(isSpell, slot);
            grid.DetailsRequested += (isSpell, slot) => AbilityDetailsRequested?.Invoke(isSpell, slot);
            grid.SwapRequested += (isSpell, from, to) => AbilitySwapRequested?.Invoke(isSpell, from, to);
        }

        ChatView = new ChatLogView(sources.Chat, RetailTabLayout.ChatLines(3), RetailTabLayout.ChatLines(3).Height);
        StatsTab = new RetailStatsTab(extended: false);
        ExtendedStatsTab = new RetailStatsTab(extended: true);

        TabParts =
        [
            (HudTab.Inventory, InventoryTab),
            (HudTab.Skills, Grids[0]),
            (HudTab.SkillsAlt, Grids[1]),
            (HudTab.Spells, Grids[2]),
            (HudTab.SpellsAlt, Grids[3]),
            (HudTab.Tools, Grids[4]),
            (HudTab.Tools, Grids[5]),
            (HudTab.Chat, ChatView),
            (HudTab.MessageHistory, ChatView),
            (HudTab.Stats, StatsTab),
            (HudTab.ExtendedStats, ExtendedStatsTab)
        ];

        foreach (var part in TabParts.Select(tab => tab.Part).Distinct())
            TabArea.AddChild(part);

        //the chat keys focus the input, as on New: a click on the line does not, and over the world of Mini it goes to the world
        ChatInput = new ChatInputControl(Rects.ChatInput) { TextStyle = ChatView, IsHitTestVisible = false };
        ChatInput.FocusChanged += focused => ChatInput.IsHitTestVisible = focused;
        AddChild(ChatInput);

        Tabs.Changed += LayOut;
        sources.Chat.EntryAdded += ShowNewest;
        sources.Chat.Cleared += ClearNewest;
        LayOut();
    }

    /// <summary>The tab that shows, and the expanded state.</summary>
    public RetailTabState Tabs { get; } = new();

    public ChatInputControl ChatInput { get; }

    internal RetailInventoryTab InventoryTab { get; }
    internal ChatLogView ChatView { get; }
    internal RetailStatsTab StatsTab { get; }
    internal RetailStatsTab ExtendedStatsTab { get; }
    internal HudOrbColumn HealthColumn { get; }
    internal HudOrbColumn ManaColumn { get; }
    internal HudMeter HealthMeter { get; }
    internal HudMeter ManaMeter { get; }
    internal HudEffectBar EffectStrip { get; }

    private uint Gold;

    /// <summary>The state of a button whose window can be open; the world screen gives it.</summary>
    public Func<RetailButton, bool> IsOpen { get; set; } = static _ => false;

    /// <summary>True while Shift is down; a test gives its own.</summary>
    internal Func<bool> ShiftHeld { get; set; } = static () => InputBuffer.IsKeyHeld(Keys.LeftShift) || InputBuffer.IsKeyHeld(Keys.RightShift);

    /// <summary>A click on a button; <see cref="RetailButton.Expand" /> does not raise it.</summary>
    public event Action<RetailButton>? ButtonClicked;

    /// <summary>A click on the server box: the connection details.</summary>
    public event Action? ServerClicked;

    /// <summary>A double click on an ability: whether it is a spell, and its slot.</summary>
    public event Action<bool, byte>? AbilityUseRequested;

    /// <summary>A right click on an ability: its castable popup.</summary>
    public event Action<bool, byte>? AbilityDetailsRequested;

    /// <summary>An ability dropped on another slot of its book.</summary>
    public event Action<bool, byte, byte>? AbilitySwapRequested;

    internal IconButton ButtonOf(RetailButton button) => Buttons[button];

    internal RetailAbilityGrid GridOf(string name) => Grids.First(grid => grid.Name == name);

    /// <summary>Puts each part at its place in <paramref name="layout" />, which is Regular or Mini.</summary>
    public void SetLayout(HudLayout layout)
    {
        Rects = RetailHudRects.Of(layout) ?? throw new ArgumentOutOfRangeException(nameof(layout), layout, "not a retail layout");
        Tabs.SetLayout(layout);
    }

    /// <summary>Scrolls the chat lines, or the message history, while one of them shows. Returns false when it did not move.</summary>
    public bool ScrollChat(int delta) => Visible && ChatView.Visible && ChatView.Scroll(delta);

    public void SetPlayerName(string name) => NameText.Text = name;

    public void SetZoneName(string zone) => ZoneText.Text = zone;

    public void SetCoords(int x, int y) => TileText.Text = $"{x}, {y}";

    public void SetWeight(int current, int max) => WeightText.Text = HudFormat.Weight(current, max);

    public void SetServerName(string name) => ServerName.Text = name;

    public void SetTransportSecure(bool secure) => SecureIcon.Visible = secure;

    public void SetGroupOpen(bool open)
    {
        GroupIsOpen = open;
        ButtonOf(RetailButton.GroupOpen).IsSelected = open;
    }

    public void SetEffect(ushort icon, EffectColor color) => EffectStrip.SetEffect(icon, color);

    public void ShowAttributes(PlayerAttributes attributes)
    {
        HealthNow = (attributes.CurrentHp, attributes.MaxHp);
        ManaNow = (attributes.CurrentMp, attributes.MaxMp);
        Gold = attributes.Gold;
        HealthColumn.SetFill(attributes.CurrentHp, attributes.MaxHp);
        ManaColumn.SetFill(attributes.CurrentMp, attributes.MaxMp);
        HealthMeter.SetFill(attributes.CurrentHp, attributes.MaxHp);
        ManaMeter.SetFill(attributes.CurrentMp, attributes.MaxMp);
        HealthText.Text = HealthMeter.Value = HudFormat.Number(attributes.CurrentHp);
        ManaText.Text = ManaMeter.Value = HudFormat.Number(attributes.CurrentMp);
        SetWeight(attributes.CurrentWeight, attributes.MaxWeight);
        HasMail = attributes.HasUnreadMail;
        ShowMailMark();
        ButtonOf(RetailButton.Boards).IsMarked = HasMail;
        StatsTab.ShowAttributes(attributes);
        ExtendedStatsTab.ShowAttributes(attributes);
    }

    public override void Update(GameTime gameTime)
    {
        //the monitor can change on another thread, so the icon reads it here, on the game thread, and once
        var latency = LatencyMonitor.LatencyMs;

        if (latency != LatencyMs)
        {
            LatencyMs = latency;
            LatencyIcon.Role = HudTopBar.LatencyRoleOf(latency);
        }

        foreach (var (id, button) in Buttons)
            if (id is not (RetailButton.GroupOpen or RetailButton.Expand))
                button.IsSelected = IsOpen(id);

        base.Update(gameTime);
    }

    public override void Dispose()
    {
        Log.EntryAdded -= ShowNewest;
        Log.Cleared -= ClearNewest;
        base.Dispose();
    }

    //the place of each part, for the layout, the tab and the expanded state
    private void LayOut()
    {
        var mini = Tabs.Layout == HudLayout.Mini;
        var area = RetailTabLayout.AreaOf(Rects.TabArea, Tabs.Rows);

        //the tab row and the chat input of Mini are above the area, so they go up with it
        var raised = mini ? Rects.TabArea.Y - area.Y : 0;

        TopEdge.SetBounds(Rects.TopEdge);
        LeftEdge.SetBounds(Rects.LeftEdge);
        RightEdge.SetBounds(Rects.RightEdge);
        BottomBar.SetBounds(Rects.BottomArea);
        TabArea.SetBounds(area);
        TabRowSurface.Visible = raised > 0;
        TabRowSurface.SetBounds(new Rectangle(area.X, Rects.BottomArea.Y - raised, area.Width, TAB_ROW_HEIGHT));

        PlaceText(OrangeBox, OrangeLine, Rects.OrangeBar);
        OrangeBox.Visible &= !IsCovered(OrangeBox);
        PlaceText(ServerBox, ServerName, Rects.Server);
        SecureIcon.SetBounds(new Rectangle(ServerBox.Width - SERVER_ICON - 2, BOX_PAD_Y, SERVER_ICON, SERVER_ICON));
        ServerName.Width = Math.Max(0, ServerBox.Width - SERVER_ICON - 2 * BOX_PAD_X);
        InputBox.Visible = !mini;
        InputBox.SetBounds(Padded(Rects.ChatInput));

        //the retail line is 12 px, which cuts the descenders of a text field; the field of Mini ends at the end of the world
        var input = Raise(Rects.ChatInput, raised);
        ChatInput.Place(new Rectangle(input.X, input.Bottom - INPUT_HEIGHT + (mini ? 0 : 1), input.Width, INPUT_HEIGHT));

        LatencyIcon.SetBounds(Rects.Latency);
        LatencyIcon.Visible = !IsCovered(LatencyIcon);
        NameText.SetBounds(Rects.Name);
        ZoneText.SetBounds(Rects.Zone);
        TileText.SetBounds(Rects.Tile);
        WeightText.SetBounds(Rects.Weight);

        HealthText.SetBounds(Rects.HealthText);
        ManaText.SetBounds(Rects.ManaText);
        HealthColumn.SetBounds(Rects.Health);
        ManaColumn.SetBounds(Rects.Mana);
        HealthMeter.SetBounds(Rects.Health);
        ManaMeter.SetBounds(Rects.Mana);
        HealthText.Visible = ManaText.Visible = HealthColumn.Visible = ManaColumn.Visible = !mini;
        HealthMeter.Visible = ManaMeter.Visible = mini;

        foreach (var (id, button) in Buttons)
        {
            button.SetBounds(RectOf(id));
            button.Visible = !IsCovered(button);
        }

        ShowMailMark();
        var expand = ButtonOf(RetailButton.Expand);
        expand.Role = Tabs.IsExpanded ? ThemeRoles.IconChatWindowed : ThemeRoles.IconChatMaximize;
        expand.IsSelected = Tabs.IsExpanded;

        for (var i = 0; i < TabRow.Length; i++)
        {
            TabRow[i].SetBounds(Raise(Rects.Tabs[i], raised));
            TabRow[i].IsSelected = RetailTabState.BaseOf(Tabs.ActiveTab) == RetailTabState.Row[i];
        }

        ShowTab(area);
    }

    //the area is not opaque, so what an expanded area covers hides
    private bool IsCovered(UIElement part) => Tabs.IsExpanded && TabArea.Bounds.Intersects(part.Bounds);

    private void ShowMailMark()
    {
        var mark = ButtonOf(RetailButton.MailMark);
        mark.Visible = HasMail && !IsCovered(mark);
    }

    private void ShowTab(Rectangle area)
    {
        foreach (var part in TabParts.Select(tab => tab.Part).Distinct())
            part.Visible = TabParts.Any(tab => (tab.Part == part) && (tab.Tab == Tabs.ActiveTab));

        foreach (var panel in (UIPanel[])[InventoryTab, StatsTab, ExtendedStatsTab, ..Grids])
            panel.SetBounds(new Rectangle(0, 0, area.Width, area.Height));

        InventoryTab.LayOut(Tabs.Rows);
        StatsTab.LayOut(Tabs.Rows);
        ExtendedStatsTab.LayOut(Tabs.Rows);

        foreach (var grid in Grids)
            grid.LayOut(Tabs.Rows);

        if (!ChatView.Visible)
            return;

        var lines = RetailTabLayout.ChatLines(Tabs.Rows);
        ChatView.Place(lines, lines.Height);

        //the lines of the other tab open at the newest; the same lines keep their scroll position
        ChatView.ShowTab(Tabs.ActiveTab == HudTab.Chat ? ChatLines : HistoryLines);
    }

    private Rectangle RectOf(RetailButton button)
        => button switch
        {
            RetailButton.Legend     => Rects.Legend,
            RetailButton.Map        => Rects.Map,
            RetailButton.Group      => Rects.Group,
            RetailButton.Settings   => Rects.Settings,
            RetailButton.Screenshot => Rects.Screenshot,
            RetailButton.Help       => Rects.Help,
            RetailButton.MailMark   => Rects.MailMark,
            RetailButton.GroupOpen  => Rects.GroupOpen,
            RetailButton.PauseMenu  => Rects.PauseMenu,
            RetailButton.Boards     => Rects.Boards,
            RetailButton.Community  => Rects.Community,
            RetailButton.Emotes     => Rects.Emotes,
            RetailButton.Expand     => Rects.Expand,
            RetailButton.LayoutStep => Rects.LayoutStep,
            _                       => throw new ArgumentOutOfRangeException(nameof(button), button, null)
        };

    private void ShowNewest(ChatEntry entry)
    {
        if (!Chat.ShowsInOrangeBar(entry.Channel))
            return;

        OrangeLine.Text = entry.Text;
        OrangeLine.ForegroundColor = entry.Color;
    }

    private void ClearNewest() => OrangeLine.Text = string.Empty;

    private IReadOnlyList<TooltipLine> ServerLines()
    {
        var lines = HudTopBar.ServerLinesOf(ServerName.Text, LatencyMs, SecureIcon.Visible);

        //Mini has no box to click
        return Rects.Server is null ? lines.Take(lines.Count - 1).ToArray() : lines;
    }

    private static IReadOnlyList<TooltipLine> MeterLine(string name, (uint Current, uint Max) value)
        => [TooltipLine.Themed($"{name} {HudFormat.Meter(value.Current, value.Max)}", ThemeRoles.Text)];

    private static Rectangle Raise(Rectangle rect, int by) => new(rect.X, rect.Y - by, rect.Width, rect.Height);

    private static Rectangle Padded(Rectangle text) => new(text.X - BOX_PAD_X, text.Y - BOX_PAD_Y, text.Width + 2 * BOX_PAD_X, text.Height + 2 * BOX_PAD_Y);

    //a text in its box; a layout with no rectangle for it hides the box
    private static void PlaceText(HudBox box, UILabel text, Rectangle? rect)
    {
        box.Visible = rect is not null;

        if (rect is not { } bounds)
            return;

        //the box stays clear of the border of the frame at the right of the screen
        var place = Padded(bounds);
        box.SetBounds(place with { Width = Math.Min(place.Width, ChaosGame.VIRTUAL_WIDTH - BOX_PAD_X - place.X) });
        text.SetBounds(new Rectangle(BOX_PAD_X, BOX_PAD_Y, bounds.Width, bounds.Height));
    }

    private HudBarPanel AddSurface(string role, string name)
    {
        var surface = new HudBarPanel(role, Rectangle.Empty) { Name = name };
        AddChild(surface);

        return surface;
    }

    private HudBox AddBox(string name)
    {
        var box = new HudBox(name, Rectangle.Empty);
        AddChild(box);

        return box;
    }

    private UILabel AddText(string name, string role, HorizontalAlignment alignment)
    {
        var label = HudText.Label(name, role, alignment);
        AddChild(label);

        return label;
    }

    private HudOrbColumn AddColumn(string name, string role, Color fill, Func<IReadOnlyList<TooltipLine>> lines)
    {
        var column = new HudOrbColumn(name, role, fill);
        column.PointerEntered += part => Tooltip.ShowAbove(part, lines);
        column.PointerLeft += Tooltip.HideFor;
        AddChild(column);

        return column;
    }

    private HudMeter AddMeter(string name, string trackRole, string fillRole, Color fill, Func<IReadOnlyList<TooltipLine>> lines)
    {
        var meter = new HudMeter(name, Rectangle.Empty, trackRole, fillRole, fill) { IsHitTestVisible = true };
        meter.Entered += part => Tooltip.ShowAbove(part, lines);
        meter.Left += Tooltip.Hide;
        AddChild(meter);

        return meter;
    }

    private void AddButton(RetailButton id, string icon, string text, CommandId? command = null)
        => AddButton(id, icon, command is { } key ? HudTooltip.WithKey(() => text, key) : ButtonTooltip.Text(text));

    private void AddButton(RetailButton id, string icon, Func<string> text)
        => AddButton(id, icon, () => [TooltipLine.Themed(text(), ThemeRoles.Text)]);

    private void AddButton(RetailButton id, string icon, Func<IReadOnlyList<TooltipLine>> lines)
    {
        var button = new IconButton(icon, Rectangle.Empty) { Name = $"button_{id.ToString().ToLowerInvariant()}", TooltipLines = lines };

        button.Clicked += () =>
        {
            if (id == RetailButton.Expand)
                Tabs.ToggleExpand();
            else
                ButtonClicked?.Invoke(id);
        };

        Buttons[id] = button;
        AddChild(button);
    }
}
