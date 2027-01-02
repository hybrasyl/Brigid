#region
using Brigid.Collections;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main;
using Brigid.Data;
using Brigid.Data.Repositories;
using Brigid.Rendering;
using Brigid.Systems;
using Brigid.Systems.Keybinds;
using Brigid.ViewModel;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World.Popups.Options;

/// <summary>
///     The Options modal (BRIG-231), a title-row <see cref="CenteredModalPanel" /> centred in the world: a column of category
///     buttons at the left (Gameplay | Display | Macros | Friends | Keybinds), and the selected category at the right.
///     <list type="bullet">
///         <item>Gameplay: the 13 server and client settings. A toggle applies at once through <see cref="UserOptions" />
///         (a server setting changes when the server answers).</item>
///         <item>Display: the toasts, the theme and the font, with a preview of the font.</item>
///         <item>Macros and Friends: the legacy lists of the retail client. They commit when the player leaves their
///         category or closes the modal; there is no discard.</item>
///         <item>Keybinds: <see cref="KeybindsTabControl" />.</item>
///     </list>
///     The modal reads and writes no character file, and sends nothing: the host does it on <see cref="SettingsRequested" />,
///     <see cref="FriendsCommitted" /> and <see cref="MacrosCommitted" />.
/// </summary>
public sealed class OptionsModalControl : TooltipModal
{
    public enum OptionsTab
    {
        Gameplay,
        Display,
        Macros,
        Friends,
        Keybinds
    }

    private const int PANEL_W = 500;
    private const int PANEL_H = 320;

    private const int TAB_W = 84;
    private const int TAB_GAP = 6;
    private const int PANE_GAP = 10;

    private const int ROW_H = ButtonTiers.NORMAL;

    //the space between a setting box and its label
    private const int SETTING_LABEL_GAP = 6;
    private const int DISPLAY_STRIDE = ROW_H + 4;

    private const int MACRO_COUNT = LocalPlayerSettingsRepository.MACRO_COUNT;
    private const int MACRO_MAX_LENGTH = 63;
    private const int MACRO_LABEL_W = 28;
    private const int MACRO_STRIDE = 24;
    private const int FRIEND_ROWS = 10;
    private const int FRIEND_MAX_LENGTH = 12;
    private const int FRIEND_STRIDE = 23;
    private const int BOX_HEIGHT = 20;

    private static readonly OptionsTab[] RetailTabs = Enum.GetValues<OptionsTab>();

    //the legacy macros and friend list are the retail client's (BRIG-156 D-E4)
    private static readonly OptionsTab[] OtherTabs = [OptionsTab.Gameplay, OptionsTab.Display, OptionsTab.Keybinds];

    private readonly OptionsTab[] ShownTabs;
    private readonly TabStrip Tabs;
    private readonly UIPanel[] TabPanes = new UIPanel[Enum.GetValues<OptionsTab>().Length];

    private readonly LabeledCheckBox[] SettingChecks = new LabeledCheckBox[UserOptions.SETTING_COUNT];
    private readonly string[] SettingBaseNames = new string[UserOptions.SETTING_COUNT];
    private TextButton FontButton = null!;

    /// <summary>The theme row, for the host's <see cref="ThemeInstallFlow" />.</summary>
    internal ThemePicker Theme { get; private set; } = null!;

    private readonly KeyLabelStamp KeysNamed = new();
    private readonly UILabel[] MacroKeys = new UILabel[MACRO_COUNT];
    private readonly UITextBox[] MacroBoxes = new UITextBox[MACRO_COUNT];

    private readonly UITextBox[] FriendCol1 = new UITextBox[FRIEND_ROWS];
    private readonly UITextBox[] FriendCol2 = new UITextBox[FRIEND_ROWS];
    private List<string> Friends = [];
    private int FriendsDataVersion;
    private int FriendsRenderedVersion = -1;

    private KeybindsTabControl KeybindsTab = null!;

    private int PaneX => ContentBounds.X + TAB_W + PANE_GAP;

    private OptionsTab Active = OptionsTab.Gameplay;

    /// <summary>Raised when Gameplay is shown, so the host can request fresh option data from the server.</summary>
    public event Action? SettingsRequested;

    /// <summary>Raised when the Friends tab is committed (tab-left/close), so the host can save + mirror the list.</summary>
    public event Action? FriendsCommitted;

    /// <summary>Raised when the Macros tab commits; the host saves the macros.</summary>
    public event Action? MacrosCommitted;

    /// <summary>Raised when a Keybinds row's chord field is clicked, so the host can open the capture modal for
    ///     that command/slot.</summary>
    public event Action<CommandId, ChordSlot>? KeybindRebindRequested;

    /// <summary>Raised when a Keybinds row's reset button is clicked, so the host can restore the default + persist.</summary>
    public event Action<CommandId>? KeybindResetRequested;

    /// <summary>Raised when the Keybinds "Reset All" button is clicked, so the host can restore every default + persist.</summary>
    public event Action? KeybindResetAllRequested;

    private static UserOptions Options => WorldState.UserOptions;

    /// <param name="retailTabs">Shows the Macros and Friends tabs, the legacy lists of the retail client (BRIG-156 D-E4).</param>
    public OptionsModalControl(bool retailTabs)
        : base("Options", PANEL_W, PANEL_H)
    {
        ShownTabs = retailTabs ? RetailTabs : OtherTabs;
        var content = ContentBounds;
        var paneRect = new Rectangle(PaneX, content.Y, content.Right - PaneX, content.Height);

        Tabs = BuildTabColumn(content);
        BuildGameplayPane(paneRect);
        BuildDisplayPane(paneRect);
        BuildMacrosPane(paneRect);
        BuildFriendsPane(paneRect);
        BuildKeybindsPane(paneRect);

        Options.SettingChanged += OnSettingChanged;

        SelectTabInternal(OptionsTab.Gameplay);
    }

    private TabStrip BuildTabColumn(Rectangle content)
    {
        var strip = new TabStrip(
            ShownTabs.Select(tab => tab.ToString()).ToArray(),
            TAB_W,
            ButtonTier.Large,
            TAB_GAP,
            TabOrientation.Vertical)
        {
            Name = "categories",
            X = content.X,
            Y = content.Y
        };

        strip.TabClicked += index => SelectTab(ShownTabs[index]);
        AddChild(strip);

        return strip;
    }

    //puts the pane of a category in its place
    private T AddPane<T>(OptionsTab tab, T pane, Rectangle bounds) where T : UIPanel
    {
        pane.SetBounds(bounds);
        TabPanes[(int)tab] = pane;
        AddChild(pane);

        return pane;
    }

    private void BuildGameplayPane(Rectangle bounds)
    {
        var pane = AddPane(OptionsTab.Gameplay, new UIPanel { Name = "gameplay" }, bounds);

        for (var i = 0; i < UserOptions.SETTING_COUNT; i++)
        {
            var index = i;
            var check = new LabeledCheckBox(string.Empty, bounds.Width, ROW_H, SETTING_LABEL_GAP) { Name = $"setting_{i}", Y = i * ROW_H };
            check.CheckedChanged += _ => ToggleSetting(index);
            SettingChecks[i] = check;
            pane.AddChild(check);

            //client-local settings draw their text from msg.tbl (see RefreshLabel); only server settings need a
            //name pushed in later via SetSettingName.
            check.Checked = Options[i];
            RefreshLabel(i);
        }
    }

    private void BuildDisplayPane(Rectangle bounds)
    {
        var pane = AddPane(OptionsTab.Display, new UIPanel { Name = "display" }, bounds);

        //the toasts of the new HUD (BRIG-162)
        var toasts = new LabeledCheckBox("Show toasts", bounds.Width, ROW_H, SETTING_LABEL_GAP)
        {
            Name = "show_toasts",
            Checked = ClientSettings.ShowToasts
        };

        toasts.CheckedChanged += ClientChoices.SetShowToasts;
        pane.AddChild(toasts);

        //the open list covers the rows below it and stays inside the pane
        Theme = new ThemePicker(
            bounds.Width,
            ROW_H,
            UiThemeChoices.Installed(),
            ClientSettings.UiTheme)
        {
            Name = "theme",
            Y = DISPLAY_STRIDE,
            ZIndex = 2,
            MaxListRows = (bounds.Height - DISPLAY_STRIDE) / ROW_H - 1
        };

        Theme.ThemeChosen += UiThemeChoices.Choose;
        pane.AddChild(Theme);

        var buttonFont = new ButtonFontPicker(bounds.Width, ClientSettings.ButtonFont)
        {
            Name = "button_font",
            Y = 2 * DISPLAY_STRIDE,
            ZIndex = 1
        };

        buttonFont.FontChosen += ClientChoices.SetButtonFont;
        pane.AddChild(buttonFont);

        //the font row has the columns of the theme row
        var fontLabel = ThemedText.Label("font_label", ThemeRoles.Text);
        fontLabel.Text = "Font";
        fontLabel.CentersCapitals = true;
        fontLabel.SetBounds(new Rectangle(0, 3 * DISPLAY_STRIDE, ThemePicker.LABEL_W, ROW_H));
        pane.AddChild(fontLabel);

        FontButton = new TextButton(FontEngine.Instance.ActiveFontName, ThemePicker.CHOICE_W, ButtonTier.Normal)
        {
            Name = "font",
            X = ThemePicker.LABEL_W,
            Y = 3 * DISPLAY_STRIDE
        };

        FontButton.Clicked += CycleFont;
        pane.AddChild(FontButton);

        var preview = FontPreview.Label(bounds.Width);
        preview.Y = 4 * DISPLAY_STRIDE;
        pane.AddChild(preview);
    }

    private void BuildMacrosPane(Rectangle bounds)
    {
        var pane = AddPane(OptionsTab.Macros, new InputSlotPane { Name = "macros" }, bounds);

        for (var i = 0; i < MACRO_COUNT; i++)
        {
            var rowY = i * MACRO_STRIDE;

            //the key of the slot on the chat tabs of a retail layout
            var number = new UILabel
            {
                Name = $"key_{i}",
                X = 0,
                Y = rowY,
                Width = MACRO_LABEL_W,
                Height = BOX_HEIGHT,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            number.SetForegroundRole(ThemeRoles.TextSelected);
            pane.AddChild(number);
            MacroKeys[i] = number;

            MacroBoxes[i] = new UITextBox
            {
                Name = $"macro_{i}",
                X = MACRO_LABEL_W + 4,
                Y = rowY,
                Width = bounds.Width - MACRO_LABEL_W - 4,
                Height = BOX_HEIGHT,
                MaxLength = MACRO_MAX_LENGTH,
                FocusedBackgroundColor = DialogPalette.InputFocus,
                VerticalAlignment = VerticalAlignment.Center,
                IsTabStop = true
            };

            MacroBoxes[i].SetForegroundRole(ThemeRoles.InputText);
            pane.AddChild(MacroBoxes[i]);
        }

        NameMacroKeys();
    }

    private void NameMacroKeys()
    {
        KeysNamed.Mark();

        for (var i = 0; i < MACRO_COUNT; i++)
            HudText.ShowSlotKey(MacroKeys[i], i);
    }

    public override void Update(GameTime gameTime)
    {
        //a change of the keyboard layout names the keys again
        if (KeysNamed.Changed)
            NameMacroKeys();

        base.Update(gameTime);
    }

    private void BuildFriendsPane(Rectangle bounds)
    {
        var pane = AddPane(OptionsTab.Friends, new InputSlotPane { Name = "friends" }, bounds);
        var colWidth = (bounds.Width - PANE_GAP) / 2;

        for (var i = 0; i < FRIEND_ROWS; i++)
        {
            FriendCol1[i] = new UITextBox
            {
                Name = $"friend_left_{i}",
                X = 0,
                Y = i * FRIEND_STRIDE,
                Width = colWidth,
                Height = BOX_HEIGHT,
                MaxLength = FRIEND_MAX_LENGTH,
                FocusedBackgroundColor = DialogPalette.InputFocus,
                VerticalAlignment = VerticalAlignment.Center,
                IsTabStop = true
            };

            FriendCol2[i] = new UITextBox
            {
                Name = $"friend_right_{i}",
                X = colWidth + PANE_GAP,
                Y = i * FRIEND_STRIDE,
                Width = colWidth,
                Height = BOX_HEIGHT,
                MaxLength = FRIEND_MAX_LENGTH,
                FocusedBackgroundColor = DialogPalette.InputFocus,
                VerticalAlignment = VerticalAlignment.Center,
                IsTabStop = true
            };

            FriendCol1[i].SetForegroundRole(ThemeRoles.InputText);
            FriendCol2[i].SetForegroundRole(ThemeRoles.InputText);
            pane.AddChild(FriendCol1[i]);
            pane.AddChild(FriendCol2[i]);
        }
    }

    private void BuildKeybindsPane(Rectangle bounds)
    {
        KeybindsTab = AddPane(OptionsTab.Keybinds, new KeybindsTabControl(bounds) { Name = "keybinds" }, bounds);
        KeybindsTab.ChordActivated += (id, slot) => KeybindRebindRequested?.Invoke(id, slot);
        KeybindsTab.ResetActivated += id => KeybindResetRequested?.Invoke(id);
        KeybindsTab.ResetAllActivated += () => KeybindResetAllRequested?.Invoke();
    }

    /// <summary>Repaints the Keybinds tab (call after the host commits a rebind or reset).</summary>
    public void RefreshKeybinds() => KeybindsTab.Refresh();

    // ── tab selection ──

    /// <summary>Whether the modal has the tab: Macros and Friends show only on retail.</summary>
    public bool HasTab(OptionsTab tab) => ShownTabs.Contains(tab);

    public void SelectTab(OptionsTab tab)
    {
        if ((tab == Active) || !HasTab(tab))
            return;

        CommitTab(Active);
        SelectTabInternal(tab);
    }

    private void SelectTabInternal(OptionsTab tab)
    {
        Active = tab;
        Tabs.SetSelected(Array.IndexOf(ShownTabs, tab));

        for (var i = 0; i < TabPanes.Length; i++)
            TabPanes[i].Visible = i == (int)tab;

        if (tab == OptionsTab.Gameplay)
            SettingsRequested?.Invoke();
        else if (tab == OptionsTab.Friends)
            //populate eagerly (not just in Draw) so a commit that happens before the first Draw — e.g.
            //F10 then Escape in the same input frame — reads real rows, not empty boxes. Version-gated, so
            //re-selecting Friends never clobbers in-progress edits.
            RefreshFriendsCache();
        else if (tab == OptionsTab.Keybinds)
            //re-read current chords each time the tab is shown (picks up any rebinds made in a prior visit).
            KeybindsTab.Refresh();
    }

    private void CommitTab(OptionsTab tab)
    {
        switch (tab)
        {
            //the file refuses a save of macros that did not load (LocalPlayerSettingsRepository.SaveMacros)
            case OptionsTab.Macros:
                MacrosCommitted?.Invoke();

                break;

            case OptionsTab.Friends:
                FriendsCommitted?.Invoke();

                break;
        }
    }

    // ── show / hide ──

    /// <summary>Opens the modal to a specific tab (or switches to it if already open, committing the previous tab).</summary>
    public void Show(OptionsTab tab)
    {
        if (!HasTab(tab))
            return;

        if (Visible)
        {
            SelectTab(tab);

            return;
        }

        SelectTabInternal(tab);
        base.Show();
    }

    public override void Show() => Show(OptionsTab.Gameplay);

    public override void Hide()
    {
        if (!Visible)
            return;

        CommitTab(Active);
        base.Hide();
    }

    // ── settings binding ──

    private void ToggleSetting(int index)
    {
        Options.Toggle(index);

        //re-sync from the authoritative value: client toggles stick, server toggles revert until the server
        //confirms (Toggle leaves server settings unchanged, so this undoes the checkbox's optimistic flip).
        SettingChecks[index].Checked = Options[index];
    }

    private void OnSettingChanged(int index, bool value)
    {
        if (index is < 0 or >= UserOptions.SETTING_COUNT)
            return;

        SettingChecks[index].Checked = Options[index];
        RefreshLabel(index);
    }

    private void RefreshLabel(int index)
    {
        var value = Options[index];
        string text;

        if (UserOptions.IsServerSetting(index))
        {
            //server settings: the server response supplies the full formatted line (already includes :on/:off).
            text = SettingBaseNames[index];

            if (string.IsNullOrEmpty(text))
                return;
        } else
        {
            //client-local settings: full text from national.dat/msg.tbl by the opaque line indices the legacy
            //client hardcodes. The on/off (and smooth/rough) variants live on adjacent lines in inconsistent
            //order, so each is picked explicitly.
            var msg = DataContext.Messages;

            text = index switch
            {
                6 => msg.Get(65),                                                 // Use Group Window
                8 => $"{msg.Get(66)} : {(value ? msg.Get(68) : msg.Get(67))}",    // Scroll Screen : Smooth/Rough
                9 => value ? msg.Get(52) : msg.Get(53),                           // Use the Shift key. / Do not use the Shift key.
                10 => $"{msg.Get(92)} : {(value ? msg.Get(93) : msg.Get(94))}",   // click character profile : ON/OFF
                11 => $"{msg.Get(106)} : {(value ? msg.Get(108) : msg.Get(107))}", // NPC Record Mundane Chat : ON/OFF
                12 => $"{msg.Get(109)} : {(value ? msg.Get(111) : msg.Get(110))}", // group recruiting : ON/OFF
                _ => SettingBaseNames[index]
            };
        }

        SettingChecks[index].Text = text;
    }

    /// <summary>Sets the display name for a setting (server response for server settings). Refreshes its label.</summary>
    public void SetSettingName(int index, string name)
    {
        if (index is < 0 or >= UserOptions.SETTING_COUNT)
            return;

        SettingBaseNames[index] = name;
        RefreshLabel(index);
    }

    private void CycleFont() => FontButton.SetText(ClientChoices.CycleFont());

    // ── macros ──

    public string GetMacroValue(int index) => index is >= 0 and < MACRO_COUNT ? MacroBoxes[index].Text : string.Empty;

    public string[] GetMacroValues()
    {
        var values = new string[MACRO_COUNT];

        for (var i = 0; i < MACRO_COUNT; i++)
            values[i] = MacroBoxes[i].Text;

        return values;
    }

    /// <summary>
    ///     Fills the macro boxes from Macro.cfg. Null is a read that failed: the boxes are empty, and the file refuses their
    ///     save, so the player's file stays.
    /// </summary>
    public void SetMacros(string[]? macros)
    {
        macros ??= [];

        for (var i = 0; i < MACRO_COUNT; i++)
            MacroBoxes[i].Text = i < macros.Length ? macros[i] : string.Empty;
    }

    // ── friends ──

    /// <summary>Populates the friends list. Slots fill column 1 first (rows 0-9), then column 2 (rows 10-19).</summary>
    public void SetFriends(List<string> friends)
    {
        Friends = friends;
        FriendsDataVersion++;
    }

    /// <summary>Non-empty friend names in slot order — column 1 top-to-bottom, then column 2.</summary>
    public List<string> GetFriendNames()
    {
        var names = new List<string>(FRIEND_ROWS * 2);

        foreach (var box in FriendCol1)
            if (!string.IsNullOrWhiteSpace(box.Text))
                names.Add(box.Text.Trim());

        foreach (var box in FriendCol2)
            if (!string.IsNullOrWhiteSpace(box.Text))
                names.Add(box.Text.Trim());

        return names;
    }

    private void RefreshFriendsCache()
    {
        if (FriendsRenderedVersion == FriendsDataVersion)
            return;

        FriendsRenderedVersion = FriendsDataVersion;

        for (var i = 0; i < FRIEND_ROWS; i++)
        {
            FriendCol1[i].Text = i < Friends.Count ? Friends[i] : string.Empty;

            var rightIndex = i + FRIEND_ROWS;
            FriendCol2[i].Text = rightIndex < Friends.Count ? Friends[rightIndex] : string.Empty;
        }
    }

    public override void Dispose()
    {
        //Options is the static WorldState.UserOptions singleton, which outlives this modal — detach so a
        //re-created WorldScreen's modal doesn't accumulate handlers on it.
        Options.SettingChanged -= OnSettingChanged;

        base.Dispose();
    }

    public override void Draw(SpriteBatch spriteBatch)
    {
        if (Visible)
            RefreshFriendsCache();

        base.Draw(spriteBatch);

        if (!Visible)
            return;

        //vertical divider between the tab column and the content pane.
        DrawRectClipped(spriteBatch, new Rectangle(ScreenX + PaneX - PANE_GAP / 2, ScreenY + ContentTop, 1, ContentBounds.Height), ThemeColor(ThemeRoles.Divider));
    }
}
