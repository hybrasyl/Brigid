#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Definitions;
using Brigid.Systems.Keybinds;
using Brigid.ViewModel;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>
///     The chat box of the new HUD (BRIG-145), over the bottom left of the world (BRIG-127 D7): a row of tabs, the
///     scrollback of the selected tab and the chat input. Each tab is a filtered view of the one chat log (D13, D24), so
///     the separate message history and the orange bar go into its tabs (D10). Each tab counts the entries
///     that the player did not see (another tab was selected, or the box was hidden), and shows a mark for them.
///     <para>
///         The lines go down to the bottom of the box, the newest at the bottom; while the chat input has the focus, it
///         shows under them. Clicks do not focus the input; only the chat keys do. The hide button
///         puts a bar in place of the box, over the bottom of the world (<see cref="MainHudLayout.ChatBar" />, BRIG-230): the
///         newest message of the selected tab and the show button, which has the mark and the counts of the tabs. The chat
///         input then opens over the message. The player does not move the bar, which stays clear of one open compact panel
///         (<see cref="PlaceBar" />), and the box shows again at its own place.
///     </para>
///     <para>
///         The player adds up to <see cref="MAX_CUSTOM_TABS" /> custom tabs with the <c>+</c> button after the tabs, and
///         edits or removes one with a right click on it (D24, D26). The box raises the requests; the world screen opens
///         the editor and the menu, and calls back to change the tabs. Each name is unique in the row.
///     </para>
///     <para>
///         The box is translucent: the <see cref="ThemeRoles.HudChatBox" /> part, else the flat frame fill with alpha.
///         While it shows, it takes the mouse, so a click on the chat does not walk; its bar does the same.
///     </para>
///     <para>
///         The player moves the box by a drag on its tab row; the box stays in the world and the bottom area
///         (<see cref="Moved" />, kept in <c>brigid.cfg</c>, BRIG-216). A right click on the hide button or the max button puts
///         the box back at its default place. The max button beside the hide button asks for focused
///         chat (<see cref="FocusRequested" />): <see cref="SetFocused" /> then puts the box in the bottom area of the HUD, with
///         the input a full-width line above it and the tabs in the bottom row (<see cref="MainHudLayout.FocusedChat" />). In
///         focused chat the box does not hide or move, and the tabs, the lines, the scroll position and the input stay.
///     </para>
/// </summary>
public sealed class ChatBoxControl : UIPanel
{
    /// <summary>The most custom tabs that the box holds.</summary>
    public const int MAX_CUSTOM_TABS = 3;

    //the alpha of the flat fill: the world shows through the box
    private const byte FLAT_ALPHA = 150;

    private readonly IconButton AddButton;
    private readonly DragRow Backdrop;
    private readonly IconButton HideButton;
    private readonly IconButton MaxButton;
    private readonly IconButton[] FocusedButtons;
    private readonly PlaceDrag Drag = new();

    //the parts of the state that shows; LayOut sets it at each change of the state
    private ChatBoxLayout Shown = null!;
    private readonly Chat Log;
    private readonly FontGenerationStamp TabLayout = new();
    private readonly List<TabEntry> Tabs = [];
    private readonly ChatNewestLine Newest;
    private int NextCustomId;

    //the place of the bar of the hidden box
    private Rectangle Bar = MainHudLayout.ChatBar;

    /// <param name="log">The chat log.</param>
    /// <param name="place">The place of the windowed box that the player left it at, or null for its default place.</param>
    public ChatBoxControl(Chat log, Point? place = null)
    {
        Name = "chat_box";
        Log = log;
        Place = PlaceInArea(place ?? MainHudLayout.ChatBox.Location);
        SetBounds(new Rectangle(Place, MainHudLayout.ChatBox.Size));
        BackgroundColor = DialogPalette.FrameFill * (FLAT_ALPHA / 255f);
        BorderColor = DialogPalette.FrameBorder;

        //the tab row takes the mouse between its tabs, also in focused chat, where the box passes the mouse through,
        //and a drag on it moves the box
        Backdrop = new DragRow(this) { Name = "tab_row" };
        AddChild(Backdrop);

        foreach (var tab in ChatTab.Fixed)
            AddTab(tab);

        AddButton = new IconButton(ThemeRoles.IconChatAdd, new Rectangle(0, 0, MainHudLayout.CHAT_TAB_HEIGHT, MainHudLayout.CHAT_TAB_HEIGHT))
        {
            Name = "add_tab_button",
            TooltipLines = ButtonTooltip.Text("New tab")
        };

        AddButton.Clicked += () => AddTabRequested?.Invoke();
        AddChild(AddButton);

        HideButton = new IconButton(ThemeRoles.IconChatHide, MainHudLayout.ChatHideButton)
        {
            Name = "hide_button",
            TooltipLines = HideButtonLines
        };
        HideButton.Clicked += () => SetCollapsed(!IsCollapsed);
        HideButton.RightClicked += ResetPlace;
        AddChild(HideButton);

        MaxButton = new IconButton(ThemeRoles.IconChatMaximize, MainHudLayout.ChatMaxButton)
        {
            Name = "max_button",
            TooltipLines = WithResetLine(HudTooltip.WithKey(() => "Focused chat", CommandId.World_FocusedChat))
        };
        MaxButton.Clicked += () => FocusRequested?.Invoke();
        MaxButton.RightClicked += ResetPlace;
        AddChild(MaxButton);

        //the buttons at the right of the bottom row of focused chat: Emotes, Start Journal (the chat recording of Alt+J,
        //BRIG-155; it shows pressed while it records) and Windowed
        FocusedButtons =
        [
            FocusedButton("emotes", ThemeRoles.IconChatEmotes, ButtonTooltip.Text("Emotes")),
            FocusedButton("start_journal", ThemeRoles.IconChatJournal, HudTooltip.WithKey(() => ShowsRecording ? "Stop Journal" : "Start Journal", CommandId.World_ToggleRecording)),
            FocusedButton("windowed", ThemeRoles.IconChatWindowed, HudTooltip.WithKey(() => "Windowed chat", CommandId.World_FocusedChat))
        ];
        FocusedButtons[0].Clicked += () => EmotesRequested?.Invoke(FocusedButtons[0]);
        FocusedButtons[1].Clicked += () => JournalToggled?.Invoke();
        FocusedButtons[2].Clicked += () => WindowedRequested?.Invoke();

        View = new ChatLogView(log, MainHudLayout.ChatLog, MainHudLayout.FocusedChatLog.Height);
        AddChild(View);

        Newest = new ChatNewestLine(log);
        AddChild(Newest);

        //a click does not focus the input; the chat keys do, and then it takes the mouse
        Input = new ChatInputControl(MainHudLayout.ChatInput)
        {
            IsHitTestVisible = false
        };

        Input.FocusChanged += focused =>
        {
            Input.IsHitTestVisible = focused;
            LayOut();
        };

        AddChild(Input);

        Log.EntryAdded += OnEntryAdded;
        Log.Cleared += OnCleared;
        Select(ChatTab.Chat.Name);
        LayOut();
    }

    /// <summary>The scrollback of the selected tab.</summary>
    internal ChatLogView View { get; }

    /// <summary>The chat input of the box.</summary>
    public ChatInputControl Input { get; }

    /// <summary>The tab that shows.</summary>
    internal ChatTab SelectedTab { get; private set; } = ChatTab.Chat;

    /// <summary>True while the windowed box is hidden to its bar; focused chat always shows the lines.</summary>
    public bool IsCollapsed { get; private set; }

    /// <summary>True while the box is the chat of focused chat (BRIG-216).</summary>
    public bool IsFocused { get; private set; }

    /// <summary>The place of the windowed box on the screen.</summary>
    public Point Place { get; private set; }

    /// <summary>True while the player drags the box.</summary>
    internal bool IsDragging => Drag.IsDragging;

    /// <summary>The max button.</summary>
    internal IconButton MaximizeButton => MaxButton;

    /// <summary>The Emotes, Start Journal and Windowed buttons of focused chat.</summary>
    internal IReadOnlyList<IconButton> FocusedChatButtons => FocusedButtons;

    /// <summary>The tab row, which a drag moves the box by.</summary>
    internal UIPanel TabRow => Backdrop;

    //the lines show while the box is focused, or windowed and not hidden
    private bool ShowsLines => IsFocused || !IsCollapsed;

    /// <summary>The newest message in the bar of the hidden box.</summary>
    internal ChatNewestLine NewestLine => Newest;

    /// <summary>The number of entries of the tab named <paramref name="name" /> that the player did not see.</summary>
    internal int UnseenOf(string name) => Tabs.FirstOrDefault(tab => tab.Tab.Name == name)?.Unseen ?? 0;

    /// <summary>The name of the selected tab, which the world screen saves.</summary>
    public string SelectedTabName => SelectedTab.Name;

    /// <summary>The tabs, in the order of the row.</summary>
    internal IEnumerable<ChatTab> TabList => Tabs.Select(tab => tab.Tab);

    /// <summary>The custom tabs, in the order of the row, which the world screen saves.</summary>
    public IReadOnlyList<ChatTab> CustomTabs => Tabs.Skip(ChatTab.Fixed.Count).Select(tab => tab.Tab).ToList();

    /// <summary>True while the row has space for another custom tab: the <c>+</c> button shows.</summary>
    public bool CanAddTab => Tabs.Count - ChatTab.Fixed.Count < MAX_CUSTOM_TABS;

    /// <summary>The <c>+</c> button after the tabs.</summary>
    internal IconButton AddTabButton => AddButton;

    /// <summary>The controls of the tabs, in the order of the row.</summary>
    internal IEnumerable<SelectableTab> TabControls => Tabs.Select(tab => tab.Control);

    /// <summary>True when the tab named <paramref name="name" /> shows its mark.</summary>
    internal bool IsMarked(string name) => Tabs.Any(tab => (tab.Tab.Name == name) && tab.Control.IsMarked);

    /// <summary>
    ///     Raised when the player selects a tab, hides the box or shows it, or adds, changes or removes a custom tab, so
    ///     that the world screen saves the state.
    /// </summary>
    public event Action? StateChanged;

    /// <summary>The max button: the HUD shows focused chat.</summary>
    public event Action? FocusRequested;

    /// <summary>The Windowed button of focused chat: the HUD shows the windowed box.</summary>
    public event Action? WindowedRequested;

    /// <summary>The Emotes button of focused chat: the world screen opens the emote menu over the button.</summary>
    public event Action<UIElement>? EmotesRequested;

    /// <summary>The Start Journal button of focused chat: the world screen starts or stops the chat recording.</summary>
    public event Action? JournalToggled;

    /// <summary>True while the chat recording runs: the Start Journal button shows pressed, and its tooltip says Stop Journal.</summary>
    public bool ShowsRecording
    {
        get => FocusedButtons[1].IsSelected;
        set => FocusedButtons[1].IsSelected = value;
    }

    /// <summary>
    ///     A drag moved the windowed box to a new place on the screen, or <see cref="ResetPlace" /> put it back (null: the
    ///     default place); the world screen saves it.
    /// </summary>
    public event Action<Point?>? Moved;

    /// <summary>Raised on a click on the <c>+</c> button: the world screen opens the editor for a new tab.</summary>
    public event Action? AddTabRequested;

    /// <summary>Raised on a right click on a custom tab, with the screen point: the world screen opens its menu (Edit, Remove).</summary>
    public event Action<ChatTab, int, int>? TabMenuRequested;

    /// <summary>
    ///     True when no tab but <paramref name="except" /> has the name <paramref name="name" />, in any case, so that each
    ///     name identifies one tab.
    /// </summary>
    public bool IsNameFree(string name, ChatTab? except = null)
        => !Tabs.Any(tab => (tab.Tab != except) && string.Equals(tab.Tab.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The editor's OK: a new tab when <paramref name="edited" /> is null, else a change of <paramref name="edited" />.</summary>
    public void Apply(ChatTab? edited, ChatTab tab)
    {
        if (edited is null)
            AddCustomTab(tab);
        else
            ReplaceCustomTab(edited, tab);
    }

    /// <summary>Puts the saved custom tabs in the row: the valid ones with a free name, up to the limit. Raises no event.</summary>
    public void SetCustomTabs(IEnumerable<ChatTab> tabs)
    {
        foreach (var tab in CustomTabs)
            RemoveTab(tab);

        foreach (var tab in tabs)
            if (CanAddTab && tab.IsValidCustom && IsNameFree(tab.Name))
                AddTab(tab);

        Select(SelectedTab.Name);
        LayOut();
    }

    /// <summary>Adds a custom tab at the end of the row and selects it.</summary>
    public void AddCustomTab(ChatTab tab)
    {
        if (!CanAddTab || !tab.IsValidCustom || !IsNameFree(tab.Name))
            return;

        AddTab(tab);
        Select(tab.Name);
        LayOut();
        StateChanged?.Invoke();
    }

    /// <summary>Changes the name or the channels of a custom tab, in its place; a selected tab stays selected.</summary>
    public void ReplaceCustomTab(ChatTab tab, ChatTab updated)
    {
        var index = CustomIndex(tab);

        if ((index < 0) || !updated.IsValidCustom || !IsNameFree(updated.Name, tab))
            return;

        //the count was for the old channels
        Tabs[index].Tab = updated;
        Tabs[index].Control.SetText(updated.Name);
        Tabs[index].Unseen = 0;

        if (SelectedTab == tab)
        {
            SelectedTab = updated;
            ShowSelectedTab();
        }

        LayOut();
        StateChanged?.Invoke();
    }

    /// <summary>Removes a custom tab; when it was selected, the Chat tab is selected.</summary>
    public void RemoveCustomTab(ChatTab tab)
    {
        if (CustomIndex(tab) < 0)
            return;

        RemoveTab(tab);

        if (SelectedTab == tab)
            Select(ChatTab.Chat.Name);

        LayOut();
        StateChanged?.Invoke();
    }

    /// <summary>Selects the tab named <paramref name="name" />, or the Chat tab when no tab has the name.</summary>
    public void Select(string name)
    {
        var index = Tabs.FindIndex(tab => tab.Tab.Name == name);

        if (index < 0)
            index = Tabs.FindIndex(tab => tab.Tab == ChatTab.Chat);

        SelectedTab = Tabs[index].Tab;

        for (var i = 0; i < Tabs.Count; i++)
            Tabs[i].Control.IsSelected = i == index;

        SeeSelectedTab();
        ShowSelectedTab();
    }

    private void ShowSelectedTab()
    {
        View.ShowTab(SelectedTab);
        Newest.ShowTab(SelectedTab);
    }

    //the player sees the selected tab while the lines show
    private void SeeSelectedTab()
    {
        if (ShowsLines)
            Tabs.Single(tab => tab.Tab == SelectedTab).Unseen = 0;

        MarkShowButton();
    }

    //the bar of the hidden box shows no tab, so its show button has the mark for all of them
    private void MarkShowButton() => HideButton.IsMarked = !ShowsLines && Tabs.Any(tab => tab.Unseen > 0);

    /// <summary>
    ///     Puts the box in focused chat, in the bottom area of the HUD, or back at its place over the world. The tab, the
    ///     lines, the scroll position and the input stay; the hide state of the windowed box comes back with it.
    /// </summary>
    public void SetFocused(bool focused)
    {
        if (IsFocused == focused)
            return;

        IsFocused = focused;
        EndDrag();
        LayOut();
    }

    /// <summary>Moves the windowed box to <paramref name="place" /> on the screen, kept in the world and the bottom area.</summary>
    public void MoveTo(Point place)
    {
        Place = PlaceInArea(place);

        if (!IsFocused && !IsCollapsed)
            SetBounds(new Rectangle(Place, MainHudLayout.ChatBox.Size));
    }

    /// <summary>
    ///     The place of the windowed box at <paramref name="place" />, moved in so that the box is in
    ///     <see cref="MainHudLayout.ChatBoxArea" />: the world and the bottom area under it.
    /// </summary>
    internal static Point PlaceInArea(Point place) => PlaceDrag.Clamp(place, MainHudLayout.ChatBox.Size, MainHudLayout.ChatBoxArea);

    //the hide button of the shown box, or the show button of the bar, which also names each tab with news
    private IReadOnlyList<TooltipLine> HideButtonLines()
    {
        var lines = WithResetLine(HudTooltip.WithKey(() => IsCollapsed ? "Show chat" : "Hide chat", CommandId.World_TabChat))();

        return IsCollapsed
            ? [.. lines, .. Tabs.Where(tab => tab.Unseen > 0).Select(tab => TooltipLine.Themed($"{tab.Tab.Name}: {tab.Unseen} new", ThemeRoles.TextTitle))]
            : lines;
    }

    //the tooltip of the hide and max buttons: their text and key, then the line of the right click
    private static Func<IReadOnlyList<TooltipLine>> WithResetLine(Func<IReadOnlyList<TooltipLine>> lines)
        => () => [.. lines(), TooltipLine.Themed("Right click: reset place", ThemeRoles.TextDisabled)];

    /// <summary>
    ///     A right click on the hide button or the max button: the windowed box goes back to its default place, and
    ///     <see cref="Moved" /> saves no place, so the box follows a default that a later version changes. A drag that runs
    ///     ends first.
    /// </summary>
    public void ResetPlace()
    {
        Drag.Cancel();

        if (Place == MainHudLayout.ChatBox.Location)
            return;

        MoveTo(MainHudLayout.ChatBox.Location);
        Moved?.Invoke(null);
    }

    /// <summary>Hides the box to its bar at the bottom of the world, or shows it at its place.</summary>
    public void SetCollapsed(bool collapsed)
    {
        //the bar does not move, so a drag ends at the place that it reached
        if (IsCollapsed != collapsed)
            EndDrag();

        IsCollapsed = collapsed;
        HideButton.Role = collapsed ? ThemeRoles.IconChatShow : ThemeRoles.IconChatHide;
        LayOut();
        StateChanged?.Invoke();
    }

    /// <summary>F on the new HUD: hides the windowed box or shows it. Focused chat does not hide, so the key does nothing there.</summary>
    public void ToggleHidden()
    {
        if (!IsFocused)
            SetCollapsed(!IsCollapsed);
    }

    /// <summary>
    ///     Shift+F on the new HUD: selects the System tab, and shows the windowed box. In focused chat the hide state of the
    ///     windowed box stays as the player left it.
    /// </summary>
    public void ShowSystem()
    {
        Select(ChatTab.System.Name);

        if (IsFocused)
            StateChanged?.Invoke();
        else
            SetCollapsed(false);
    }

    /// <summary>Shows the System tab (<see cref="ShowSystem" />) with the entry of <paramref name="sequence" /> at the bottom: the line of a save notice.</summary>
    public void ShowSystemAt(long sequence)
    {
        ShowSystem();
        View.ScrollToSequence(sequence);
    }

    /// <summary>Scrolls the selected tab by a wheel delta. Returns false when the box is hidden or did not move.</summary>
    public bool Scroll(int delta) => ShowsLines && View.Scroll(delta);

    public override void Update(GameTime gameTime)
    {
        if (TabLayout.Changed)
            LayOutTabs(Shown);

        base.Update(gameTime);
    }

    public override void Dispose()
    {
        Log.EntryAdded -= OnEntryAdded;
        Log.Cleared -= OnCleared;

        base.Dispose();
    }

    //the flat border is part of the look
    protected internal override Color? DrawnBorderColor => BorderColor is null ? null : ThemeColor(ThemeRoles.Border);

    //the frame of the state: the full box, the bar of a hidden box, or the frame of focused chat
    protected override void DrawChrome(SpriteBatch spriteBatch, Rectangle bounds)
    {
        var area = Shown.Frame;
        var shown = new Rectangle(bounds.X + area.X, bounds.Y + area.Y, area.Width, area.Height);

        if (TryDrawThemePart(spriteBatch, ThemeRoles.HudChatBox, shown))
            return;

        base.DrawChrome(spriteBatch, shown);
    }

    /// <summary>Puts the bar of the hidden box at <paramref name="bar" />, clear of the open panels.</summary>
    internal void PlaceBar(Rectangle bar)
    {
        if (bar == Bar)
            return;

        Bar = bar;

        if (!ShowsLines)
            LayOut();
    }

    //the places of the state. The focused box covers the bottom area and passes the mouse through, so the window buttons in
    //its bottom row and the bar under it take their clicks; its lines, its tab row and its buttons take the mouse
    private void LayOut()
    {
        var layout = MainHudLayout.ChatBoxIn(IsFocused, IsCollapsed, Input.IsFocused, Place, Bar);
        Shown = layout;
        SetBounds(layout.Bounds);
        IsPassThrough = IsFocused;
        View.Visible = Backdrop.Visible = ShowsLines;
        Backdrop.SetBounds(layout.Row);
        Newest.SetBounds(layout.Input);
        Newest.Visible = !ShowsLines && !Input.IsFocused;

        //the windowed box has the hide and max buttons, its bar the hide button, focused chat the buttons of its bottom row
        HideButton.SetBounds(layout.Hide);
        MaxButton.SetBounds(layout.Max);
        HideButton.Visible = !IsFocused;
        MaxButton.Visible = !IsFocused && !IsCollapsed;

        for (var i = 0; i < FocusedButtons.Length; i++)
        {
            FocusedButtons[i].SetBounds(layout.Buttons[i]);
            FocusedButtons[i].Visible = IsFocused;
        }

        Input.Place(layout.Input);
        View.Place(layout.Log, layout.LineArea);

        SeeSelectedTab();
        LayOutTabs(layout);
    }

    private IconButton FocusedButton(string name, string role, Func<IReadOnlyList<TooltipLine>> tooltip)
    {
        var button = new IconButton(role, Rectangle.Empty) { Name = name, TooltipLines = tooltip, Visible = false };
        AddChild(button);

        return button;
    }

    //the fixed tabs are tab_system, tab_combat and tab_chat. A custom tab is custom_tab_N. The box does not use N again,
    //so a name stays unique after a remove. An edit keeps the control of the tab
    private void AddTab(ChatTab tab)
    {
        var isCustom = Tabs.Count >= ChatTab.Fixed.Count;

        var control = new SelectableTab(tab.Name, 1, ButtonTier.Small)
        {
            Name = isCustom ? $"custom_tab_{NextCustomId++}" : $"tab_{tab.Name.ToLowerInvariant()}"
        };

        control.Clicked += () =>
        {
            Select(TabOf(control).Name);
            StateChanged?.Invoke();
        };

        if (isCustom)
            control.RightClicked += (x, y) => TabMenuRequested?.Invoke(TabOf(control), x, y);

        Tabs.Add(new TabEntry(tab, control));
        AddChild(control);
    }

    private void RemoveTab(ChatTab tab)
    {
        var index = Tabs.FindIndex(entry => entry.Tab == tab);
        var control = Tabs[index].Control;

        //the element names are unique among the children, and the remove disposes the control
        Tabs.RemoveAt(index);
        RemoveChild(control.Name);
    }

    private ChatTab TabOf(SelectableTab control) => Tabs.Single(entry => entry.Control == control).Tab;

    private int CustomIndex(ChatTab tab)
    {
        var index = Tabs.FindIndex(entry => entry.Tab == tab);

        return index >= ChatTab.Fixed.Count ? index : -1;
    }

    //each tab fits its name at the size the face draws it, and the row shrinks the widest tabs when the names do not fit
    private void LayOutTabs(ChatBoxLayout layout)
    {
        TabLayout.Mark();

        //the + button takes its place after the tabs while the row has space for a custom tab
        AddButton.Visible = CanAddTab && ShowsLines;
        var available = layout.TabRowWidth - (CanAddTab ? AddButton.Width + MainHudLayout.CHAT_TAB_GAP : 0);

        var preferred = Tabs.Select(tab => tab.Control.MeasureLabel(tab.Tab.Name) + MainHudLayout.CHAT_TAB_PAD).ToList();
        var widths = MainHudLayout.FitTabs(preferred, available, MainHudLayout.CHAT_TAB_GAP);
        var x = layout.TabsLeft;
        var y = layout.Row.Y + MainHudLayout.CHAT_ROW_PAD;

        for (var i = 0; i < Tabs.Count; i++)
        {
            Tabs[i].Control.SetBounds(new Rectangle(x, y, widths[i], MainHudLayout.CHAT_TAB_HEIGHT));
            Tabs[i].Control.Visible = ShowsLines;
            x += widths[i] + MainHudLayout.CHAT_TAB_GAP;
        }

        AddButton.SetBounds(new Rectangle(x, y, AddButton.Width, AddButton.Height));
    }

    private void OnEntryAdded(ChatEntry entry)
    {
        foreach (var tab in Tabs)
            if (((tab.Tab != SelectedTab) || !ShowsLines) && tab.Tab.Shows(entry))
                tab.Unseen++;

        MarkShowButton();
    }

    private void OnCleared()
    {
        foreach (var tab in Tabs)
            tab.Unseen = 0;

        MarkShowButton();
    }

    //a press on the windowed box's tab row, not on a tab or a button, starts a drag of the box; the box stays in the world
    //and the bottom area
    private void BeginDrag(int screenX, int screenY)
    {
        if (!IsFocused)
            Drag.Begin(this, screenX, screenY);
    }

    private void DragTo(int screenX, int screenY)
    {
        if (Drag.PlaceAt(this, screenX, screenY) is { } place)
            MoveTo(place);
    }

    private void EndDrag()
    {
        if (Drag.End(this) is not null)
            Moved?.Invoke(Place);
    }

    //a tab of the row, its control, and the number of its entries that the player did not see, which marks the control
    private sealed class TabEntry(ChatTab tab, SelectableTab control)
    {
        public ChatTab Tab { get; set; } = tab;

        public SelectableTab Control { get; } = control;

        public int Unseen
        {
            get;
            set
            {
                field = value;
                Control.IsMarked = value > 0;
            }
        }
    }

    //the tab row: it takes the mouse between the tabs, and a left press on it drags the box
    private sealed class DragRow(ChatBoxControl box) : UIPanel
    {
        public override void OnMouseDown(MouseDownEvent e)
        {
            if (e.Button != MouseButton.Left)
                return;

            box.BeginDrag(e.ScreenX, e.ScreenY);
            e.Handled = true;
        }

        public override void OnMouseMove(MouseMoveEvent e) => box.DragTo(e.ScreenX, e.ScreenY);

        public override void OnMouseUp(MouseUpEvent e) => box.EndDrag();

        //a drag that the dispatcher stops (the box hides) keeps the place that it reached, so the place is saved
        public override void ResetInteractionState()
        {
            box.EndDrag();
            base.ResetInteractionState();
        }
    }
}
