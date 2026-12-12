#region
using Brigid.Collections;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Data;
using Brigid.Data.AssetPacks;
using Brigid.Rendering;
using Brigid.Systems;
using Brigid.Systems.Keybinds;
using Brigid.ViewModel;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World.Popups.Options;

/// <summary>
///     The tabbed Options modal (Settings | Macros | Friends | Keybinds), built on
///     <see cref="CenteredModalPanel" /> with a <see cref="TabStrip" /> column. The first three tabs
///     re-home the legacy prefab panels (SettingsControl/MacrosListControl/FriendsListControl) onto one
///     primitive modal; the Keybinds tab (<see cref="KeybindsTabControl" />) is the new rebinder.
///     <list type="bullet">
///         <item>Settings toggles auto-apply through <see cref="UserOptions" /> (server toggles route to the
///         server, client toggles persist) exactly as before; the font row cycles the UI face.</item>
///         <item>Macros and Friends edits <b>auto-commit</b> when their tab is left or the modal closes — the
///         legacy OK/Cancel (save/discard) split is replaced by lossless auto-save (both persist locally).</item>
///     </list>
///     Settings/Friends server/host coordination is exposed via <see cref="SettingsRequested" /> (request option
///     data on show) and <see cref="FriendsCommitted" /> (the host saves + mirrors the friend list).
/// </summary>
public sealed class OptionsModalControl : CenteredModalPanel
{
    public enum OptionsTab
    {
        Settings,
        Macros,
        Friends,
        Keybinds
    }

    private const int PANEL_W = 500;
    private const int PANEL_H = 320;

    private const int TAB_W = 84;
    private const int TAB_H = 26;
    private const int TAB_GAP = 4;
    private const int PANE_GAP = 10;

    private const int SETTING_ROW_H = 18;
    private const int SETTING_LABEL_X = 20;
    private const int TOAST_GAP = 12;

    private const int MACRO_COUNT = 10;
    private const int MACRO_MAX_LENGTH = 63;
    private const int MACRO_LABEL_W = 16;
    private const int FRIEND_ROWS = 10;
    private const int FRIEND_MAX_LENGTH = 12;
    private const int ROW_STRIDE = 22;
    private const int BOX_HEIGHT = 20;

    private static readonly string[] TabTitles = ["Settings", "Macros", "Friends", "Keybinds"];

    private readonly TabStrip Tabs;
    private readonly UIPanel[] TabPanes = new UIPanel[4];

    private readonly CheckBox[] SettingChecks = new CheckBox[UserOptions.SETTING_COUNT];
    private readonly UILabel[] SettingLabels = new UILabel[UserOptions.SETTING_COUNT];
    private readonly string[] SettingBaseNames = new string[UserOptions.SETTING_COUNT];
    private TextButton FontButton = null!;
    private ThemePicker ThemeChoice = null!;

    private readonly UITextBox[] MacroBoxes = new UITextBox[MACRO_COUNT];

    private readonly UITextBox[] FriendCol1 = new UITextBox[FRIEND_ROWS];
    private readonly UITextBox[] FriendCol2 = new UITextBox[FRIEND_ROWS];
    private List<string> Friends = [];
    private int FriendsDataVersion;
    private int FriendsRenderedVersion = -1;

    private KeybindsTabControl KeybindsTab = null!;

    private int PaneX;

    private OptionsTab Active = OptionsTab.Settings;

    /// <summary>Raised when the Settings tab is shown, so the host can request fresh option data from the server.</summary>
    public event Action? SettingsRequested;

    /// <summary>Raised when the Friends tab is committed (tab-left/close), so the host can save + mirror the list.</summary>
    public event Action? FriendsCommitted;

    /// <summary>Raised when a Keybinds row's chord field is clicked, so the host can open the capture modal for
    ///     that command/slot.</summary>
    public event Action<CommandId, ChordSlot>? KeybindRebindRequested;

    /// <summary>Raised when a Keybinds row's reset button is clicked, so the host can restore the default + persist.</summary>
    public event Action<CommandId>? KeybindResetRequested;

    /// <summary>Raised when the Keybinds "Reset All" button is clicked, so the host can restore every default + persist.</summary>
    public event Action? KeybindResetAllRequested;

    private static UserOptions Options => WorldState.UserOptions;

    public OptionsModalControl()
        : base("Options", PANEL_W, PANEL_H, useTheme: true)
    {
        var content = ContentBounds;
        PaneX = content.X + TAB_W + PANE_GAP;
        var paneRect = new Rectangle(PaneX, content.Y, content.Right - PaneX, content.Height);

        Tabs = BuildTabColumn(content);
        BuildSettingsPane(paneRect);
        BuildMacrosPane(paneRect);
        BuildFriendsPane(paneRect);
        BuildKeybindsPane(paneRect);

        Options.SettingChanged += OnSettingChanged;

        SelectTabInternal(OptionsTab.Settings);
    }

    private TabStrip BuildTabColumn(Rectangle content)
    {
        var strip = new TabStrip(
            TabTitles,
            TAB_W,
            TAB_H,
            TAB_GAP,
            TabOrientation.Vertical)
        {
            X = content.X,
            Y = content.Y
        };

        strip.TabClicked += index => SelectTab((OptionsTab)index);
        AddChild(strip);

        return strip;
    }

    private void BuildSettingsPane(Rectangle pane)
    {
        var content = new UIPanel { X = pane.X, Y = pane.Y, Width = pane.Width, Height = pane.Height };

        //the theme row is first, so that its open list covers the setting rows below it and stays inside the pane
        ThemeChoice = new ThemePicker(
            pane.Width,
            CheckBox.DEFAULT_SIZE,
            ThemeEntries(),
            ClientSettings.UiTheme,
            static value => ReferenceEquals(AssetPackRegistry.ResolveUiTheme(value), AssetPackRegistry.GetUiThemePack()))
        {
            Name = "theme",
            X = 0,
            Y = 0,
            ZIndex = 1
        };

        ThemeChoice.ThemeChosen += ChooseTheme;
        content.AddChild(ThemeChoice);

        for (var i = 0; i < UserOptions.SETTING_COUNT; i++)
        {
            var index = i;
            var rowY = (i + 1) * SETTING_ROW_H;

            var check = new CheckBox { X = 0, Y = rowY };
            check.CheckedChanged += _ => ToggleSetting(index);
            SettingChecks[i] = check;
            content.AddChild(check);

            SettingLabels[i] = AddCheckLabel(content, check, pane.Width);
        }

        FontButton = new TextButton($"Font : {FontEngine.Instance.ActiveFontName}", 220, 16)
        {
            X = 0,
            Y = (UserOptions.SETTING_COUNT + 1) * SETTING_ROW_H + 2
        };
        FontButton.Clicked += CycleFont;
        content.AddChild(FontButton);

        //the toasts of the new HUD (BRIG-162), beside the font button: the setting rows fill the pane above it
        var toastCheck = new CheckBox
        {
            Name = "show_toasts",
            X = FontButton.Width + TOAST_GAP,
            Y = FontButton.Y + (FontButton.Height - CheckBox.DEFAULT_SIZE) / 2,
            Checked = ClientSettings.ShowToasts
        };
        toastCheck.CheckedChanged += ChooseShowToasts;
        content.AddChild(toastCheck);

        var toastLabel = AddCheckLabel(content, toastCheck, pane.Width, "show_toasts_label");
        toastLabel.SetForegroundRole(ThemeRoles.Text);
        toastLabel.Text = "Show toasts";

        //client-local settings draw their text from msg.tbl (see RefreshLabel); only server settings need a
        //name pushed in later via SetSettingName.
        for (var i = 0; i < UserOptions.SETTING_COUNT; i++)
        {
            SettingChecks[i].Checked = Options[i];
            RefreshLabel(i);
        }

        TabPanes[0] = content;
        AddChild(content);
    }

    private void BuildMacrosPane(Rectangle pane)
    {
        var content = new InputSlotPane { X = pane.X, Y = pane.Y, Width = pane.Width, Height = pane.Height };

        for (var i = 0; i < MACRO_COUNT; i++)
        {
            var rowY = i * ROW_STRIDE;

            //the leading number is the slot's chat-window shortcut key: 1-9 for the first nine, 0 for the tenth.
            var number = new UILabel
            {
                X = 0,
                Y = rowY,
                Width = MACRO_LABEL_W,
                Height = BOX_HEIGHT,
                Text = i < 9 ? (i + 1).ToString() : "0",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            number.SetForegroundRole(ThemeRoles.TextSelected);
            content.AddChild(number);

            MacroBoxes[i] = new UITextBox
            {
                Name = $"Macro{i}",
                X = MACRO_LABEL_W + 4,
                Y = rowY,
                Width = pane.Width - MACRO_LABEL_W - 4,
                Height = BOX_HEIGHT,
                MaxLength = MACRO_MAX_LENGTH,
                FocusedBackgroundColor = DialogPalette.InputFocus,
                VerticalAlignment = VerticalAlignment.Center,
                IsTabStop = true
            };

            MacroBoxes[i].SetForegroundRole(ThemeRoles.InputText);
            content.AddChild(MacroBoxes[i]);
        }

        TabPanes[1] = content;
        AddChild(content);
    }

    private void BuildFriendsPane(Rectangle pane)
    {
        var content = new InputSlotPane { X = pane.X, Y = pane.Y, Width = pane.Width, Height = pane.Height };
        var colWidth = (pane.Width - PANE_GAP) / 2;

        for (var i = 0; i < FRIEND_ROWS; i++)
        {
            FriendCol1[i] = new UITextBox
            {
                Name = $"Left{i}",
                X = 0,
                Y = i * ROW_STRIDE,
                Width = colWidth,
                Height = BOX_HEIGHT,
                MaxLength = FRIEND_MAX_LENGTH,
                FocusedBackgroundColor = DialogPalette.InputFocus,
                VerticalAlignment = VerticalAlignment.Center,
                IsTabStop = true
            };

            FriendCol2[i] = new UITextBox
            {
                Name = $"Right{i}",
                X = colWidth + PANE_GAP,
                Y = i * ROW_STRIDE,
                Width = colWidth,
                Height = BOX_HEIGHT,
                MaxLength = FRIEND_MAX_LENGTH,
                FocusedBackgroundColor = DialogPalette.InputFocus,
                VerticalAlignment = VerticalAlignment.Center,
                IsTabStop = true
            };

            FriendCol1[i].SetForegroundRole(ThemeRoles.InputText);
            FriendCol2[i].SetForegroundRole(ThemeRoles.InputText);
            content.AddChild(FriendCol1[i]);
            content.AddChild(FriendCol2[i]);
        }

        TabPanes[2] = content;
        AddChild(content);
    }

    private void BuildKeybindsPane(Rectangle pane)
    {
        KeybindsTab = new KeybindsTabControl(pane);
        KeybindsTab.ChordActivated += (id, slot) => KeybindRebindRequested?.Invoke(id, slot);
        KeybindsTab.ResetActivated += id => KeybindResetRequested?.Invoke(id);
        KeybindsTab.ResetAllActivated += () => KeybindResetAllRequested?.Invoke();
        TabPanes[3] = KeybindsTab;
        AddChild(KeybindsTab);
    }

    /// <summary>Repaints the Keybinds tab (call after the host commits a rebind or reset).</summary>
    public void RefreshKeybinds() => KeybindsTab.Refresh();

    // ── tab selection ──

    public void SelectTab(OptionsTab tab)
    {
        if (tab == Active)
            return;

        CommitTab(Active);
        SelectTabInternal(tab);
    }

    private void SelectTabInternal(OptionsTab tab)
    {
        Active = tab;
        Tabs.SetSelected((int)tab);

        for (var i = 0; i < TabPanes.Length; i++)
            TabPanes[i].Visible = i == (int)tab;

        if (tab == OptionsTab.Settings)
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
            //the macros save only after they loaded from Macro.cfg: before the load, or after a read that failed, the boxes
            //are empty, and a save would write empty macros over the player's file
            case OptionsTab.Macros:
                if (MacrosLoaded)
                    DataContext.LocalPlayerSettings.SaveMacros(GetMacroValues());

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
        if (Visible)
        {
            SelectTab(tab);

            return;
        }

        SelectTabInternal(tab);
        base.Show();
    }

    public override void Show() => Show(OptionsTab.Settings);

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

        SettingLabels[index].SetForegroundRole(ThemeRoles.Text);
        SettingLabels[index].Text = text;
    }

    //the label of a check box: to its right, to the right edge of the pane
    private static UILabel AddCheckLabel(UIPanel content, CheckBox check, int paneWidth, string name = "")
    {
        var label = new UILabel
        {
            Name = name,
            X = check.X + SETTING_LABEL_X,
            Y = check.Y,
            Width = paneWidth - check.X - SETTING_LABEL_X,
            Height = CheckBox.DEFAULT_SIZE,
            PaddingLeft = 0,
            PaddingTop = 0,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center
        };

        content.AddChild(label);

        return label;
    }

    //the switch of every toast (BRIG-162); a toast that is off goes to the System chat tab
    private static void ChooseShowToasts(bool show)
    {
        ClientSettings.ShowToasts = show;
        ClientSettings.Save();
    }

    /// <summary>Sets the display name for a setting (server response for server settings). Refreshes its label.</summary>
    public void SetSettingName(int index, string name)
    {
        if (index is < 0 or >= UserOptions.SETTING_COUNT)
            return;

        SettingBaseNames[index] = name;
        RefreshLabel(index);
    }

    /// <summary>The theme entries for the registered themes (<see cref="UiThemeChoices.EntriesFor" />). Internal for the tests.</summary>
    internal static List<UiThemeChoices.Entry> ThemeEntries() => UiThemeChoices.EntriesFor(AssetPackRegistry.UiThemePacks.Select(pack => pack.Manifest));

    //the choice applies the next time Brigid starts; the picker shows a hint until then
    private static void ChooseTheme(string? value)
    {
        ClientSettings.UiTheme = value;
        ClientSettings.Save();
    }

    private void CycleFont()
    {
        FontEngine.Instance.CycleFont();
        ClientSettings.FontIndex = FontEngine.Instance.ActiveFontIndex;
        ClientSettings.Save();
        FontButton.SetText($"Font : {FontEngine.Instance.ActiveFontName}");
    }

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
    ///     Fills the macro boxes from Macro.cfg. Null is a read that failed: the boxes are empty, and the tab does not save
    ///     them, so the player's file stays.
    /// </summary>
    public void SetMacros(string[]? macros)
    {
        MacrosLoaded = macros is not null;
        macros ??= [];

        for (var i = 0; i < MACRO_COUNT; i++)
            MacroBoxes[i].Text = i < macros.Length ? macros[i] : string.Empty;
    }

    //true once the macros loaded from Macro.cfg; only then does the Macros tab save them
    private bool MacrosLoaded;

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
