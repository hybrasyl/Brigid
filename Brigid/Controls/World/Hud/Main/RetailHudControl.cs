#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main.Retail;
using Brigid.Data.Repositories;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Systems;
using Brigid.Systems.Keybinds;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>What the parts of a retail layout show; null for the player's own state in <c>WorldState</c>.</summary>
internal sealed record RetailHudSources(Chat Chat, Inventory Inventory, SkillBook Skills, SpellBook Spells);

/// <summary>
///     The parts of the HUD that show on a retail layout only (BRIG-156 D-E10, D-E12): the frame around the world, the tab
///     area with its tabs, the chat input, the health and mana columns or meters, the texts, the effect strip and the
///     buttons, whose actions the world screen gives through <see cref="Bind" />. <see cref="SetLayout" /> puts them at the rectangles of Regular or Mini. The world screen gives each value to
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

    private readonly HudTooltip Tooltip;
    private readonly Chat Log;

    private readonly HudBarPanel TopEdge;
    private readonly HudBarPanel LeftEdge;
    private readonly HudBarPanel RightEdge;
    private readonly HudBarPanel BottomBar;
    private readonly HudBarPanel TabRowSurface;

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
    private readonly Dictionary<RetailButton, Func<bool>> OpenStates = [];

    private PlayerAttributes? Attributes;
    private string StatusText = "Social status";
    private long? LatencyMs;
    private bool GroupIsOpen;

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
        ServerBox.Entered += box => Tooltip.ShowAbove(box, () => ServerLines(clickable: true));
        ServerBox.Left += Tooltip.Hide;
        ServerBox.Clicked += () => ServerClicked?.Invoke();

        LatencyIcon = new RoleIcon { Name = "latency", Role = HudTopBar.LatencyRoleOf(null), IsHitTestVisible = true };
        LatencyIcon.PointerEntered += icon => Tooltip.ShowAbove(icon, () => ServerLines(clickable: false));
        LatencyIcon.PointerLeft += Tooltip.HideFor;
        AddChild(LatencyIcon);

        NameText = AddText("name", ThemeRoles.TextTitle, HorizontalAlignment.Center);
        ZoneText = AddText("zone", ThemeRoles.Text, HorizontalAlignment.Center);
        TileText = AddText("tile", ThemeRoles.Text, HorizontalAlignment.Center);
        WeightText = AddText("weight", ThemeRoles.Text, HorizontalAlignment.Center);
        HealthText = AddText("health_text", ThemeRoles.Text, HorizontalAlignment.Center);
        ManaText = AddText("mana_text", ThemeRoles.Text, HorizontalAlignment.Center);

        HealthColumn = AddColumn("health_column", ThemeRoles.HudOrbColumnHealthFill, DialogPalette.HealthFill, HealthLine);
        ManaColumn = AddColumn("mana_column", ThemeRoles.HudOrbColumnManaFill, DialogPalette.ManaFill, ManaLine);
        HealthMeter = AddMeter("health_meter", ThemeRoles.HudHealthTrack, ThemeRoles.HudHealthFill, DialogPalette.HealthFill, HealthLine);
        ManaMeter = AddMeter("mana_meter", ThemeRoles.HudManaTrack, ThemeRoles.HudManaFill, DialogPalette.ManaFill, ManaLine);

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
        AddButton(RetailButton.Emotes, ThemeRoles.IconChatEmotes, HudTooltip.WithKey(() => StatusText, CommandId.World_ToggleSocialStatus));
        AddButton(RetailButton.Expand, ThemeRoles.IconChatMaximize, () => Tabs.IsExpanded ? "Make the tabs smaller" : "Expand the tabs");
        AddButton(RetailButton.LayoutStep, ThemeRoles.IconPanelSwapSides, "Next layout", CommandId.World_ToggleMainHud);

        Bind(RetailButton.Expand, () => Tabs.ToggleExpand(), () => Tabs.IsExpanded);

        TabRowSurface = AddSurface(ThemeRoles.HudBottomBar, "tab_row_surface");

        for (var i = 0; i < TabRow.Length; i++)
        {
            var (target, text, name, command) = RetailTabState.Row[i];
            var tab = new SelectableTab(text, 0, 0) { Name = $"tab_{name.ToLowerInvariant()}" };
            var lines = HudTooltip.WithKey(() => name, command);
            tab.ClickedWith += click => Tabs.Activate(target, click.Shift);
            tab.Hovered += () => Tooltip.ShowAbove(tab, lines);
            tab.Unhovered += () => Tooltip.HideFor(tab);
            TabRow[i] = tab;
            AddChild(tab);
        }

        //the tab area is over the orange bar and the buttons, which an expanded area covers, as on retail
        Area = new RetailTabArea(Tabs, sources, tooltip, wedges, abilityIcon);
        AddChild(Area);
        Area.Inventory.Gold.PointerEntered += bag => Tooltip.ShowAbove(bag, () => [TooltipLine.Themed($"Gold: {HudFormat.Number(Attributes?.Gold ?? 0)}", ThemeRoles.Text)]);
        Area.Inventory.Gold.PointerLeft += Tooltip.HideFor;

        //the chat keys focus the input, as on New: a click on the line does not, and over the world of Mini it goes to the world
        ChatInput = new ChatInputControl(Rects.ChatInput) { TextStyle = Area.ChatView, IsHitTestVisible = false };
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

    /// <summary>The tab area, with the part of each tab.</summary>
    public RetailTabArea Area { get; }

    internal HudOrbColumn HealthColumn { get; }
    internal HudOrbColumn ManaColumn { get; }
    internal HudMeter HealthMeter { get; }
    internal HudMeter ManaMeter { get; }
    internal HudEffectBar EffectStrip { get; }

    private RetailHudRects Rects => RetailHudRects.Of(Tabs.Layout) ?? RetailHudRects.Regular;

    /// <summary>A click on the server box: the connection details.</summary>
    public event Action? ServerClicked;

    /// <summary>
    ///     Gives <paramref name="button" /> its action, and the state of the window that it opens, which gives its pressed look.
    /// </summary>
    public void Bind(RetailButton button, Action click, Func<bool>? isOpen = null)
    {
        ButtonOf(button).Clicked += () => click();
        OpenStates[button] = isOpen ?? (static () => false);
    }

    /// <summary>The buttons that have no action yet; <see cref="RetailButton.Expand" /> has its own.</summary>
    internal IEnumerable<RetailButton> Unbound => Buttons.Keys.Where(button => !OpenStates.ContainsKey(button));

    internal IconButton ButtonOf(RetailButton button) => Buttons[button];

    /// <summary>Puts each part at its place in <paramref name="layout" />, which is Regular or Mini.</summary>
    public void SetLayout(HudLayout layout)
    {
        if (RetailHudRects.Of(layout) is null)
            throw new ArgumentOutOfRangeException(nameof(layout), layout, "not a retail layout");

        Tabs.SetLayout(layout);
    }

    /// <summary>Scrolls the chat lines, or the message history, while one of them shows. Returns false when it did not move.</summary>
    public bool ScrollChat(int delta) => Visible && Area.ChatView.Visible && Area.ChatView.Scroll(delta);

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

    /// <summary>Shows the player's social status on the Emotes button, as on retail.</summary>
    public void SetSocialStatus(SocialStatus status)
    {
        ButtonOf(RetailButton.Emotes).Role = StatusIcon.RoleFor(status) ?? ThemeRoles.IconChatEmotes;
        StatusText = $"Social status: {UiComponentRepository.GetSocialStatusName(status)}";
    }

    public void SetEffect(ushort icon, EffectColor color) => EffectStrip.SetEffect(icon, color);

    public void ShowAttributes(PlayerAttributes attributes)
    {
        Attributes = attributes;
        HealthColumn.SetFill(attributes.CurrentHp, attributes.MaxHp);
        ManaColumn.SetFill(attributes.CurrentMp, attributes.MaxMp);
        HealthMeter.SetFill(attributes.CurrentHp, attributes.MaxHp);
        ManaMeter.SetFill(attributes.CurrentMp, attributes.MaxMp);
        HealthText.Text = HealthMeter.Value = HudFormat.Number(attributes.CurrentHp);
        ManaText.Text = ManaMeter.Value = HudFormat.Number(attributes.CurrentMp);
        SetWeight(attributes.CurrentWeight, attributes.MaxWeight);
        ShowMailMark();
        ButtonOf(RetailButton.Boards).IsMarked = attributes.HasUnreadMail;
        Area.Stats.ShowAttributes(attributes);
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

        foreach (var (id, isOpen) in OpenStates)
            if (id != RetailButton.GroupOpen)
                ButtonOf(id).IsSelected = isOpen();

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
        Area.LayOut(area);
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
            button.SetBounds(Rects.Buttons[id]);
            button.Visible = !IsCovered(button);
        }

        ShowMailMark();
        var expand = ButtonOf(RetailButton.Expand);
        expand.Role = Tabs.IsExpanded ? ThemeRoles.IconChatWindowed : ThemeRoles.IconChatMaximize;
        expand.IsSelected = Tabs.IsExpanded;

        for (var i = 0; i < TabRow.Length; i++)
        {
            TabRow[i].SetBounds(Raise(Rects.Tabs[i], raised));
            TabRow[i].IsSelected = RetailTabState.BaseOf(Tabs.ActiveTab) == RetailTabState.Row[i].Tab;
        }
    }

    //the area is not opaque, so what an expanded area covers hides
    private bool IsCovered(UIElement part) => Tabs.IsExpanded && Area.Bounds.Intersects(part.Bounds);

    private void ShowMailMark()
    {
        var mark = ButtonOf(RetailButton.MailMark);
        mark.Visible = Attributes is { HasUnreadMail: true } && !IsCovered(mark);
    }

    private void ShowNewest(ChatEntry entry)
    {
        if (!Chat.ShowsInOrangeBar(entry.Channel))
            return;

        OrangeLine.Text = entry.Text;
        OrangeLine.ForegroundColor = entry.Color;
    }

    private void ClearNewest() => OrangeLine.Text = string.Empty;

    private IReadOnlyList<TooltipLine> ServerLines(bool clickable) => HudTopBar.ServerLinesOf(ServerName.Text, LatencyMs, SecureIcon.Visible, clickable);

    private IReadOnlyList<TooltipLine> HealthLine() => MeterLine("Health", Attributes?.CurrentHp ?? 0, Attributes?.MaxHp ?? 0);

    private IReadOnlyList<TooltipLine> ManaLine() => MeterLine("Mana", Attributes?.CurrentMp ?? 0, Attributes?.MaxMp ?? 0);

    private static IReadOnlyList<TooltipLine> MeterLine(string name, uint current, uint max)
        => [TooltipLine.Themed($"{name} {HudFormat.Meter(current, max)}", ThemeRoles.Text)];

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

        Buttons[id] = button;
        AddChild(button);
    }
}
