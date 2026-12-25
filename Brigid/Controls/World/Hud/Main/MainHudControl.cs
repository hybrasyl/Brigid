#region
using Brigid.Collections;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Panel;
using Brigid.Controls.World.ViewPort;
using Brigid.Systems;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>
///     The new HUD (BRIG-127): a top bar, the game world and a bottom area, built on the themed primitives with no dat
///     art. On a retail server it has two more layouts, Regular and Mini (BRIG-156 D-E9, <see cref="SetLayout" />). The
///     positions are in <see cref="MainHudLayout" /> and <see cref="RetailHudRects" />.
/// </summary>
/// <remarks>
///     The legacy members of <see cref="IWorldHud" /> (the inventory, the ability panels, the chat display, the message
///     history and the stats) are the panels of a classic HUD that never shows (D41). So the
///     code that reaches <c>WorldHud.Inventory</c> and the others keeps working on this HUD, nothing of them shows, and
///     nothing is wired twice. Each card replaces its member, and BRIG-156 E3 removes the rest. The chat input is that
///     of the layout that shows. The legacy buttons are absent.
/// </remarks>
public sealed class MainHudControl : UIPanel, IWorldHud, ITooltipHost
{
    private readonly PlayerAttributes Attributes;
    private readonly IWorldHud Classic;
    private readonly PersistentMessageControl PersistentMessage;
    private readonly HudTopBar TopBar;
    private readonly HudBarPanel BottomBar;
    private readonly HudBarPanel LeftEdge;
    private readonly HudBarPanel RightEdge;
    private readonly DividerLine Divider;
    private readonly DividerLine EffectDivider;

    //the parts that show on New only, the windows too: a retail layout hides them, and an open window stays open for New
    private readonly UIPanel NewParts;

    /// <summary>The parts of the retail layouts; the world screen wires their actions.</summary>
    internal RetailHudControl Retail { get; }

    /// <summary>The one tooltip of the HUD.</summary>
    internal HudTooltip Tooltip { get; }

    /// <summary>
    ///     The layer of the HUD among the children of the world root: under the popups, also the pause menu and the Aisling
    ///     list (-2), which open in the world area, where the panels of this HUD are. A popup floats above the panels.
    /// </summary>
    public const int LAYER = -3;

    /// <param name="classic">The classic HUD, whose panels this HUD returns for the legacy members.</param>
    /// <param name="clock">The source of the local time of the clock; null for the system clock.</param>
    /// <param name="attributes">The player's attributes; null for <see cref="WorldState.Attributes" />.</param>
    /// <param name="chat">The chat log of the chat box; null for <see cref="WorldState.Chat" />.</param>
    /// <param name="hotbar">The hotbar (BRIG-146); null for <see cref="WorldState.Hotbar" />.</param>
    /// <param name="retail">What the parts of the retail layouts show; null for the state of the player.</param>
    internal MainHudControl(
        IWorldHud classic,
        TimeProvider? clock = null,
        PlayerAttributes? attributes = null,
        Chat? chat = null,
        Hotbar? hotbar = null,
        RetailHudSources? retail = null)
    {
        Classic = classic;
        Attributes = attributes ?? WorldState.Attributes;
        Name = "main_hud";
        Width = ChaosGame.VIRTUAL_WIDTH;
        Height = ChaosGame.VIRTUAL_HEIGHT;
        UseTheme = true;

        //the world area passes the mouse to the world; each bar takes it
        IsPassThrough = true;

        //each layout has its own parts. The message of the server is under them, and the tooltip over them
        PersistentMessage = new PersistentMessageControl(MainHudLayout.World) { Name = "persistent_message" };
        AddChild(PersistentMessage);
        NewParts = new UIPanel
        {
            Name = "new_layout",
            Width = Width,
            Height = Height,
            IsPassThrough = true
        };
        AddChild(NewParts);
        Tooltip = new HudTooltip();
        Retail = new RetailHudControl(
            retail ?? new RetailHudSources(chat ?? WorldState.Chat, WorldState.Inventory, WorldState.SkillBook, WorldState.SpellBook),
            Tooltip,
            AbilityWedges);
        Retail.ServerClicked += () => ServerBoxClicked?.Invoke();
        AddChild(Retail);
        TopBar = new HudTopBar(clock ?? TimeProvider.System, Tooltip);
        TopBar.ServerClicked += () => ServerBoxClicked?.Invoke();
        TopBar.MailClicked += () => MailClicked?.Invoke();
        NewParts.AddChild(TopBar);
        BottomBar = new HudBarPanel(ThemeRoles.HudBottomBar, MainHudLayout.BottomArea) { Name = "bottom_bar" };
        NewParts.AddChild(BottomBar);
        LeftEdge = new HudBarPanel(ThemeRoles.HudSideEdge, MainHudLayout.LeftEdge) { Name = "left_edge" };
        NewParts.AddChild(LeftEdge);
        RightEdge = new HudBarPanel(ThemeRoles.HudSideEdge, MainHudLayout.RightEdge) { Name = "right_edge" };
        NewParts.AddChild(RightEdge);
        Divider = new DividerLine(MainHudLayout.Divider) { Name = "divider" };
        NewParts.AddChild(Divider);
        EffectDivider = new DividerLine(MainHudLayout.EffectDivider) { Name = "effect_divider" };
        NewParts.AddChild(EffectDivider);

        EffectBar = new HudEffectBar();
        NewParts.AddChild(EffectBar);

        //the hotbar (BRIG-146)
        HotbarStrip = new HotbarControl(hotbar ?? WorldState.Hotbar, Tooltip, wedges: AbilityWedges);
        NewParts.AddChild(HotbarStrip);

        //the meters (BRIG-148)
        HealthBar = new HudMeter("health_bar", MainHudLayout.HealthBar, ThemeRoles.HudHealthTrack, ThemeRoles.HudHealthFill, DialogPalette.HealthFill)
        {
            Label = "HP"
        };
        ManaBar = new HudMeter("mana_bar", MainHudLayout.ManaBar, ThemeRoles.HudManaTrack, ThemeRoles.HudManaFill, DialogPalette.ManaFill)
        {
            Label = "MP"
        };
        ExperienceBar = new HudMeter(
            "experience_bar",
            MainHudLayout.ExperienceBar,
            ThemeRoles.HudExperienceTrack,
            ThemeRoles.HudExperienceFill,
            DialogPalette.ExperienceFill)
        {
            Segments = EXPERIENCE_SEGMENTS,
            IsHitTestVisible = true
        };
        ExperienceBar.Entered += meter =>
        {
            if (Attributes.HasData)
                Tooltip.ShowAbove(meter, ExperienceLines);
        };
        ExperienceBar.Left += Tooltip.Hide;
        NewParts.AddChild(HealthBar);
        NewParts.AddChild(ManaBar);
        NewParts.AddChild(ExperienceBar);
        Plate = new HudPlayerPlate();
        Plate.Clicked += () => PlateClicked?.Invoke();
        NewParts.AddChild(Plate);
        Windows = new HudWindowHost(() => SetWorldOnly(false));
        NewParts.AddChild(Windows.Row);

        //the chat box (BRIG-145); its max button shows focused chat, and its Windowed button the windowed box (BRIG-216).
        //The player can move it over the bottom area, so it is over the parts of the bottom area and under the panels
        ChatBox = new ChatBoxControl(chat ?? WorldState.Chat);
        ChatBox.FocusRequested += () => SetChatFocused(true);
        ChatBox.WindowedRequested += () => SetChatFocused(false);
        NewParts.AddChild(ChatBox);

        //the unit frames (BRIG-200) are over the world and under the panels
        GroupFrames = new GroupFramesControl(WorldState.Group, Tooltip, ClientSettings.GroupFramesFolded);
        NewParts.AddChild(GroupFrames);
        foreach (var panel in Windows.Panels)
        {
            NewParts.AddChild(panel);
            panel.VisibilityChanged += ShowWhenOpened;
        }

        //a window that opens and the focus of the chat input show a hidden HUD (Q1)
        ChatBox.Input.FocusChanged += ShowWhenOpened;
        Retail.ChatInput.FocusChanged += ShowWhenOpened;

        //the toasts (BRIG-162) are over the panels and the floating windows of the HUD, and the tooltip of the HUD is over
        //the toasts
        Toasts = new ToastStack { ZIndex = 1 };
        NewParts.AddChild(Toasts);
        Tooltip.ZIndex = 2;
        AddChild(Tooltip);

        //a hidden HUD shows no tooltip, also when it shows again with the mouse still on the box
        VisibilityChanged += _ => Tooltip.Hide();

        //the attributes can arrive before the world screen makes its HUDs
        Attributes.Changed += OnAttributesChanged;
        OnAttributesChanged();
    }

    /// <summary>The game time that a click on the clock shows, or null while no source gives one (D39).</summary>
    public Func<string?> GameTimeSource
    {
        get => TopBar.GameTimeSource;
        set => TopBar.GameTimeSource = value;
    }

    /// <summary>A click on the server box of the top bar: the connection details.</summary>
    public event Action? ServerBoxClicked;

    /// <summary>A click on the mail box of the top bar: the mail.</summary>
    public event Action? MailClicked;

    /// <summary>A click on the player plate: the world screen opens and closes the Details window (D34, BRIG-151).</summary>
    public event Action? PlateClicked;

    /// <summary>
    ///     True while the HUD shows focused chat (BRIG-216): the chat box takes the bottom area, the world ends above its
    ///     input, and the bars, the hotbar, the effect bar, the player plate and the experience bar hide. Their keys still
    ///     work. The panels keep their places and draw over the chat.
    /// </summary>
    public bool IsChatFocused => ChatBox.IsFocused;

    /// <summary>Focused chat started or ended: the world screen saves it and places the camera and its popups again.</summary>
    public event Action<bool>? ChatFocusChanged;

    /// <summary>Shows focused chat, or the windowed chat box over the world (BRIG-216).</summary>
    public void SetChatFocused(bool focused)
    {
        var changed = IsChatFocused != focused;
        ChatBox.SetFocused(focused);

        foreach (var part in (UIElement[])[EffectBar, HotbarStrip, HealthBar, ManaBar, ExperienceBar, Plate, Divider, EffectDivider])
            part.Visible = !focused;

        BottomBar.SetBounds(focused ? MainHudLayout.FocusedChat : MainHudLayout.BottomArea);
        LeftEdge.SetBounds(focused ? MainHudLayout.FocusedLeftEdge : MainHudLayout.LeftEdge);
        RightEdge.SetBounds(focused ? MainHudLayout.FocusedRightEdge : MainHudLayout.RightEdge);
        Windows.SetFocusedRow(focused);
        Toasts.SetBounds(focused ? MainHudLayout.FocusedToastStack : MainHudLayout.ToastStack);
        Tooltip.Hide();

        if (changed)
            ChatFocusChanged?.Invoke(focused);
    }

    /// <summary>The layout that shows (BRIG-156 D-E9).</summary>
    public HudLayout Layout { get; private set; }

    /// <summary>
    ///     Shows the parts of <paramref name="layout" />. The windows and the chat box of New hide on a retail layout and
    ///     keep their state. The world screen places the camera and its popups again.
    /// </summary>
    public void SetLayout(HudLayout layout)
    {
        Layout = layout;
        var retail = RetailHudRects.Of(layout);

        if (retail is not null)
            Retail.SetLayout(layout);

        PersistentMessage.SetViewportBounds(retail?.World ?? MainHudLayout.World);
        NewParts.Visible = retail is null;
        Retail.Visible = retail is not null;
        Tooltip.Hide();
    }

    /// <summary>
    ///     True while / shows the world only (BRIG-156 Q1): every part of the HUD hides, the open windows too, and the world
    ///     takes the screen. A window that opens or the focus of the chat input shows the HUD again, and the world screen
    ///     shows it for a key of the HUD (<c>WorldScreen.ShowsHiddenHud</c>). The state is not saved.
    /// </summary>
    public bool IsWorldOnly { get; private set; }

    /// <summary>The HUD hid or showed again: the world screen places the camera and its popups again.</summary>
    public event Action? WorldOnlyChanged;

    /// <summary>Hides the HUD, or shows it again.</summary>
    public void SetWorldOnly(bool worldOnly)
    {
        if (IsWorldOnly == worldOnly)
            return;

        IsWorldOnly = worldOnly;
        Visible = !worldOnly;
        Tooltip.Hide();
        WorldOnlyChanged?.Invoke();
    }

    /// <summary>
    ///     Scrolls the chat box, or the chat lines of a retail layout, by a wheel turn over the world. Returns false when it
    ///     did not move, or while the player cannot see it.
    /// </summary>
    internal bool ScrollChat(int delta) => !IsWorldOnly && (NewParts.Visible ? ChatBox.Scroll(delta) : Retail.ScrollChat(delta));

    private void ShowWhenOpened(bool shown)
    {
        if (shown)
            SetWorldOnly(false);
    }

    /// <summary>The player plate of the bottom area (BRIG-148).</summary>
    internal HudPlayerPlate Plate { get; }

    /// <summary>The class name of the player, from the self profile, on the player plate.</summary>
    public void SetPlayerClass(string className) => Plate.SetClass(className);

    /// <summary>Shows the head of the aisling of <paramref name="appearance" /> on the player plate.</summary>
    public void SetPlayerAppearance(AislingRenderer renderer, in AislingAppearance appearance)
        => Plate.SetIcon(renderer.RenderHead(in appearance, MainHudLayout.PlateIcon.Width));

    /// <summary>Shows no head on the player plate, for a form that is not an aisling.</summary>
    public void ClearPlayerAppearance() => Plate.SetIcon(null);

    /// <summary>The windows of the HUD: its button row, its panels and the windows that the world screen binds.</summary>
    internal HudWindowHost Windows { get; }

    /// <summary>The chat box over the bottom left of the world (BRIG-145).</summary>
    public ChatBoxControl ChatBox { get; }

    /// <summary>The group unit frames at the top left of the world (BRIG-200).</summary>
    internal GroupFramesControl GroupFrames { get; }

    /// <summary>The toasts (BRIG-162).</summary>
    internal ToastStack Toasts { get; }

    /// <summary>The effect bar at the top of the bottom area (BRIG-147).</summary>
    internal HudEffectBar EffectBar { get; }

    /// <summary>The hotbar (BRIG-146).</summary>
    internal HotbarControl HotbarStrip { get; }

    /// <summary>The health bar of the bottom area (BRIG-148).</summary>
    internal HudMeter HealthBar { get; }

    /// <summary>The mana bar of the bottom area (BRIG-148).</summary>
    internal HudMeter ManaBar { get; }

    /// <summary>The experience bar at the bottom of the screen (BRIG-148, D27).</summary>
    internal HudMeter ExperienceBar { get; }

    //D27: 10 or 20 segments; the mockup has 20
    private const int EXPERIENCE_SEGMENTS = 20;

    /// <summary>
    ///     True when the server converts the experience past the level cap into Crystallized Reflections (Hybrasyl), so the
    ///     experience bar at the cap is full and blue, with no ability experience (<see cref="HudExperience" />).
    /// </summary>
    public bool ConvertsExperiencePastCap
    {
        get;
        set
        {
            field = value;
            OnAttributesChanged();
        }
    }


    private readonly List<HudFloatingWindow> FloatingWindows = [];

    /// <summary>
    ///     Puts a floating window in the HUD (BRIG-186): above the panels, under the HUD tooltip and under every popup of the
    ///     world screen, which are above the HUD's layer. It hides with the HUD, and the mouse over it does not reach the world.
    /// </summary>
    internal void AddFloatingWindow(HudFloatingWindow window)
    {
        FloatingWindows.Add(window);
        NewParts.AddChild(window);
        window.VisibilityChanged += ShowWhenOpened;
    }

    /// <summary>Closes the open panels. Returns true when a panel was open, so that Escape closes the panels first.</summary>
    public bool ClosePanels() => Windows.CloseAll();

    //a button's tooltip, in the HUD's one tooltip: under a button in the upper half of the screen (a title row), over a
    //button in the lower half (the window buttons, the bottom area, the chat box)
    public void ShowTooltip(UIElement anchor, Func<IReadOnlyList<TooltipLine>> lines)
    {
        if (anchor.ScreenY < MainHudLayout.SCREEN_MIDDLE)
            Tooltip.ShowBelow(anchor, lines);
        else
            Tooltip.ShowAbove(anchor, lines);
    }

    public void HideTooltip(UIElement anchor) => Tooltip.HideFor(anchor);

    public override void Update(GameTime gameTime)
    {
        Windows.RefreshSelection();

        base.Update(gameTime);
    }

    /// <summary>
    ///     True while the chat input has the focus. The panels draw over the chat box (D30), but the player must see what
    ///     they type, so the focused input draws again over the panels (Sabrael, 2026-11-19).
    /// </summary>
    internal bool DrawsChatInputOnTop => Visible && NewParts.Visible && ChatBox.Visible && ChatBox.Input.Visible && ChatBox.Input.IsFocused;

    /// <summary>
    ///     The children that the HUD draws after the others, in order: while the chat input draws on top, the input and then
    ///     the tooltip, so that the input draws once and the tooltip stays over it.
    /// </summary>
    protected internal override IReadOnlyList<UIElement> HitTestFirst => DrawsChatInputOnTop ? LateDrawOrder : [];

    //the order of the late draws, made once, so a draw makes no array
    private UIElement[] LateDrawOrder => field ??= [ChatBox.Input, Tooltip];

    public override void Draw(Microsoft.Xna.Framework.Graphics.SpriteBatch spriteBatch)
    {
        if (!DrawsChatInputOnTop)
        {
            base.Draw(spriteBatch);

            return;
        }

        ChatBox.Input.HoldDraw = true;
        Tooltip.HoldDraw = true;
        base.Draw(spriteBatch);
        ChatBox.Input.HoldDraw = false;
        Tooltip.HoldDraw = false;

        foreach (var late in LateDrawOrder)
            late.Draw(spriteBatch);
    }

    public override void Dispose()
    {
        Attributes.Changed -= OnAttributesChanged;

        base.Dispose();
        AbilityWedges.Dispose();
    }

    //weight, gold, mail, health and mana come with the attributes, as on the classic HUD
    private void OnAttributesChanged()
    {
        if (Attributes.Current is { } attrs)
            ShowAttributes(attrs);
    }

    /// <summary>
    ///     Shows the weight, the gold and the mail state of <paramref name="attrs" /> on the top bar, and its health and mana
    ///     in their meters. The Mail button shows the unread mail.
    /// </summary>
    internal void ShowAttributes(PlayerAttributes attrs)
    {
        TopBar.SetWeight(attrs.CurrentWeight, attrs.MaxWeight);
        TopBar.SetGold(attrs.Gold);
        TopBar.SetMail(attrs.HasMail, attrs.HasParcel);
        Windows.ButtonOf(HudWindows.Mail).IsMarked = attrs.HasUnreadMail;
        ShowMeter(HealthBar, attrs.CurrentHp, attrs.MaxHp);
        ShowMeter(ManaBar, attrs.CurrentMp, attrs.MaxMp);

        if (attrs.HasPrimary)
            Plate.SetLevel(attrs.Level);

        var experience = HudExperience.Fill(attrs, ConvertsExperiencePastCap);
        ExperienceBar.SetFill(experience.Fraction);
        ExperienceBar.FillRole = experience.UsesCapFill ? ThemeRoles.HudExperienceCapFill : ThemeRoles.HudExperienceFill;
        ExperienceBar.FlatFill = experience.UsesCapFill ? DialogPalette.CapFill : DialogPalette.ExperienceFill;

        Retail.ShowAttributes(attrs);
    }

    internal IReadOnlyList<TooltipLine> ExperienceLines()
    {
        var experience = HudExperience.Describe(Attributes, ConvertsExperiencePastCap);

        return [TooltipLine.Themed(experience.Title, ThemeRoles.TextTitle), ..experience.Lines.Select(line => TooltipLine.Themed(line, ThemeRoles.Text))];
    }

    private static void ShowMeter(HudMeter meter, uint current, uint max)
    {
        meter.SetFill(current, max);
        meter.Value = HudFormat.Meter(current, max);
    }

    public Rectangle ViewportBounds
        => IsWorldOnly ? MainHudLayout.Screen
            : RetailHudRects.Of(Layout) is { } retail ? retail.World
            : IsChatFocused ? MainHudLayout.FocusedWorld
            : MainHudLayout.World;

    /// <summary>The masks of the cooldown swipe at the size of an ability icon: the hotbar and the Abilities window share them.</summary>
    internal ClockWedgeCache AbilityWedges { get; } = new(MainHudLayout.ABILITY_ICON);

    public string PlayerName => Plate.PlayerName;

    #region The shell
    /// <summary>The chat input of the layout that shows: New and the retail layouts have one each.</summary>
    public ChatInputControl ChatInput => Layout == HudLayout.New ? ChatBox.Input : Retail.ChatInput;

    public void SetPlayerName(string name)
    {
        Plate.SetName(name);
        Retail.SetPlayerName(name);
    }

    public void ShowPersistentMessage(string text) => PersistentMessage.SetMessage(text);

    public void SetCoords(int x, int y)
    {
        TopBar.SetCoords(x, y);
        Retail.SetCoords(x, y);
    }

    public void SetZoneName(string zone)
    {
        TopBar.SetZoneName(zone);
        Retail.SetZoneName(zone);
    }

    public void SetServerName(string name)
    {
        TopBar.SetServerName(name);
        Retail.SetServerName(name);
    }

    public void SetTransportSecure(bool secure)
    {
        TopBar.SetTransportSecure(secure);
        Retail.SetTransportSecure(secure);
    }

    public void SetWeight(int current, int max)
    {
        TopBar.SetWeight(current, max);
        Retail.SetWeight(current, max);
    }

    //the group button of New reads the group open state through its binding at each update (D18)
    /// <summary>The player's social status, which only the retail layouts show; the Community window of New has its own.</summary>
    internal void SetSocialStatus(SocialStatus status) => Retail.SetSocialStatus(status);

    public void SetGroupOpen(bool groupOpen) => Retail.SetGroupOpen(groupOpen);

    public void SetEffect(ushort icon, EffectColor color)
    {
        EffectBar.SetEffect(icon, color);
        Retail.SetEffect(icon, color);
    }

    //this HUD has no description line; the slot names that the classic HUD shows there go with the hidden panels
    public void SetDescription(string? text) { }

    //the server box raises ServerBoxClicked; it is not a prefab button
    public UIButton? ServerBoxButton => null;
    #endregion

    #region The classic HUD's panels (D41)
    public ChatPanel ChatDisplay => Classic.ChatDisplay;
    public SystemMessagePanel MessageHistory => Classic.MessageHistory;
    public ExtendedStatsPanel ExtendedStatsPanel => Classic.ExtendedStatsPanel;
    public InventoryPanel Inventory => Classic.Inventory;
    public Rectangle InventoryBounds => Classic.InventoryBounds;

    //the orange bar of a retail layout has one line and no drag
    public bool IsOrangeBarDragging => false;
    public SkillBookPanel SkillBook => Classic.SkillBook;
    public SkillBookPanel SkillBookAlt => Classic.SkillBookAlt;
    public SpellBookPanel SpellBook => Classic.SpellBook;
    public SpellBookPanel SpellBookAlt => Classic.SpellBookAlt;
    public StatsPanel StatsPanel => Classic.StatsPanel;
    public ToolsPanel Tools => Classic.Tools;

    #endregion

    #region The tabs
    /// <summary>The tab of the retail layouts that shows; New has no tabs, and keeps it.</summary>
    public HudTab ActiveTab => Retail.Tabs.ActiveTab;

    public void ShowTab(HudTab tab) => Retail.Tabs.Show(tab);

    //one key for each window (BRIG-156 D-E5): A the Inventory window, S the Abilities window, F hides and shows the chat
    //box and Shift+F shows its System tab, G the Details window and Shift+G the Equipment window. Shift+A, Shift+S, D,
    //Shift+D and H are the tab keys of the retail layouts, and do nothing on New. No key of New selects a hidden classic
    //panel: the hotbar takes the number keys (BRIG-146). On a retail layout each tab key selects its tab, as on retail
    public void HandleTabActivation(HudTab tab, bool shift)
    {
        if (Layout != HudLayout.New)
        {
            Retail.Tabs.Activate(tab, shift);

            return;
        }

        switch (tab, shift)
        {
            case (HudTab.Inventory, false):
                Windows.Toggle(HudWindows.Inventory);

                break;

            case (HudTab.Skills, false):
                Windows.Toggle(HudWindows.Abilities);

                break;

            case (HudTab.Chat, false):
                ChatBox.ToggleHidden();

                break;

            case (HudTab.Chat, true):
                ChatBox.ShowSystem();

                break;

            case (HudTab.Stats, false):
                Windows.Toggle(HudWindows.Details);

                break;

            case (HudTab.Stats, true):
                Windows.Toggle(HudWindows.Equipment);

                break;
        }
    }

    /// <summary>True for a tab key that does something on New (<see cref="HandleTabActivation" />).</summary>
    internal static bool ActsOnTab(HudTab tab, bool shift)
        => (tab is HudTab.Chat or HudTab.Stats) || (!shift && (tab is HudTab.Inventory or HudTab.Skills));

    public void ToggleExpand()
    {
        if (Layout != HudLayout.New)
            Retail.Tabs.ToggleExpand();
    }

    public bool CollapseExpanded() => (Layout != HudLayout.New) && Retail.Tabs.Collapse();

    //a second A on a retail layout opens the status book; on New A closes the Inventory window
    public event ClickedHandler? InventoryReactivated
    {
        add => Retail.Tabs.InventoryReactivated += value;
        remove => Retail.Tabs.InventoryReactivated -= value;
    }
    #endregion

    #region The legacy buttons, absent on this HUD
    public UIButton? BulletinButton => null;
    public UIButton? ChangeLayoutButton => null;
    public UIButton? CharScreenshotButton => null;
    public UIButton? EmoteButton => null;
    public StatusIcon? EmoteStatusIcon => null;
    public UIButton? ExpandButton => null;
    public UIButton? GroupButton => null;
    public UIButton? GroupIndicator => null;
    public UIButton? HelpButton => null;
    public UIButton?[] InventoryTabButtons => [];
    public UIButton? LegendButton => null;
    public MailButton? MailButton => null;
    public UIButton? OptionButton => null;
    public UIButton? ScreenshotButton => null;
    public UIButton? SettingsButton => null;
    public UIButton? TownMapButton => null;
    public UIButton? UsersButton => null;
    #endregion
}
