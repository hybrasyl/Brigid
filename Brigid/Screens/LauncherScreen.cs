#region
using Brigid.Controls.Components;
using Brigid.Controls.LobbyLogin;
using Brigid.Controls.Scrolling;
using Brigid.Data;
using Brigid.Data.AssetPacks;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Systems;
using Brigid.Utilities;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Screens;

/// <summary>
///     The launcher screen, which shows at the start when the client is not set up, or when the player asked for it (see
///     <see cref="GlobalSettings.ShowLauncher" />, BRIG-218). Renders entirely without Dark Ages assets, through
///     <see cref="SystemTextPainter" /> (OS-typeface text and solid rectangles), so it can run before any <c>.dat</c> is
///     loaded. Lets the user pick a saved server, choose the UI theme, the window size and the data folder (through the
///     native folder dialog), set whether the screen shows at each start, and connect. The Servers window of the main
///     menu adds and removes servers; the launcher only picks one. On connect it persists <see cref="LauncherConfig" />
///     and calls <see cref="ChaosGame.FinishAssetInitialization" />, which loads the assets and continues to the lobby.
///     <para>
///         The theme choice is the one of the Config panel (<see cref="ClientSettings.UiTheme" />). The settings are not
///         loaded yet, so the choice goes in a <see cref="LauncherChoices" /> to
///         <see cref="ChaosGame.FinishAssetInitialization" />, which saves it and applies it as the packs load.
///     </para>
/// </summary>
public sealed class LauncherScreen : IScreen, ISaveNoticeHost
{
    private enum Mode
    {
        Main,
        Dropdown,
        ThemeDropdown,
        ResolutionDropdown
    }

    private const float TEXT_SIZE = 13f;
    private const float HINT_SIZE = 11f;
    private const float TITLE_SIZE = 18f;

    private const int ROW_HEIGHT = 24;

    //a list shows up to this many rows, and fewer when the window ends first; it scrolls with the wheel
    internal const int MAX_LIST_ROWS = 10;

    private static readonly Rectangle Panel = new(110, 90, 420, 290);
    private static readonly Color Backdrop = new(10, 12, 20);
    private static readonly Color PanelFill = new(28, 32, 44);
    private static readonly Color PanelBorder = new(80, 90, 110);
    private static readonly Color FieldFill = new(38, 42, 56);
    private static readonly Color FieldFocusFill = new(48, 54, 70);
    private static readonly Color FieldBorder = new(70, 78, 96);
    private static readonly Color FocusBorder = new(120, 160, 220);
    private static readonly Color LabelColor = new(180, 188, 200);
    private static readonly Color TitleColor = new(235, 240, 250);
    private static readonly Color OkColor = new(120, 210, 130);
    private static readonly Color BadColor = new(225, 130, 120);

    private readonly SystemTextPainter Painter = new();

    //the saves that did not go through while the launcher shows, one line for each (SaveNotices); a player who quits from
    //the launcher saw none of them before
    private readonly List<string> SaveNoticeLines = [];
    private readonly List<(Rectangle Row, SavedServer Entry)> DropdownRows = [];
    private readonly List<(Rectangle Row, int Multiplier)> ResolutionRows = [];
    private readonly List<(Rectangle Row, int Index)> ThemeRows = [];

    private ChaosGame Game = null!;

    private Mode CurrentMode = Mode.Main;

    //the server that the player picked in the list; the config gets it only at Connect, so the other saves of this
    //screen (the start box, the window size) do not store a pick that the player did not connect with
    private string? PickedServerKey;

    private readonly ScrollModel ListScroll = new();
    private int ResolutionCount;
    private string AssetPath = "";

    //why the data folder is not usable, in words for the player, or null when it is usable; the constructor sets it
    private string? AssetPathProblem;
    private bool AssetPathValid => AssetPathProblem is null;

    //the text of the folder problem and the notices below the panel; they change only with the folder and with a save that
    //did not go through, so they are made then, not at each draw
    private string AssetPathProblemText = "";
    private List<string> Notices = [];
    private bool Completed;

    //the theme entries and the chosen value; ThemeChosen is set by a choice, which Connect hands on
    private List<UiThemeChoices.Entry> ThemeEntries = [];
    private string? ThemeValue;
    private bool ThemeChosen;

    //Browse is armed on press and fires on release; see HandleMouse
    private bool AssetButtonArmed;

    //recomputed each frame from current state
    private Rectangle DropdownButton;
    private Rectangle ThemeButton;
    private Rectangle ResolutionButton;
    private Rectangle AssetButton;
    private Rectangle ConnectButton;
    private Rectangle ShowAtStartRow;

    public UIPanel? Root => null;

    /// <summary>The server that Connect uses: the pick of the player, else the saved server. Internal for the tests.</summary>
    internal SavedServer? PickedServer
        => LauncherConfig.Servers.Find(server => server.Key == PickedServerKey) ?? LauncherConfig.GetSelectedServer();

    /// <summary>Picks a server of the list for Connect, and saves nothing. Internal for the tests.</summary>
    internal void Pick(SavedServer server)
    {
        PickedServerKey = server.Key;
        CurrentMode = Mode.Main;
    }

    public void Initialize(ChaosGame game)
    {
        Game = game;

        AssetPath = string.IsNullOrWhiteSpace(GlobalSettings.DataPath)
            ? GlobalSettings.DefaultAssetPathGuess
            : GlobalSettings.DataPath;

        RevalidateAssetPath();

        ThemeEntries = UiThemeChoices.EntriesFor(AssetPackRegistry.ScanUiThemes());
        ThemeValue = ClientSettings.ReadSavedUiTheme();
    }

    public void LoadContent(GraphicsDevice graphicsDevice) => Painter.LoadContent(graphicsDevice);

    public void Update(GameTime gameTime)
    {
        if (Completed)
            return;

        Layout();
        HandleMouse();
    }

    //the world/render-target pass is unused: the launcher has no world layer and draws entirely in the native pass so its
    //SystemFontText labels render crisp at the window resolution instead of sharing the 640×480 render target's upscale.
    public void Draw(SpriteBatch spriteBatch, GameTime gameTime) { }

    public void DrawNative(SpriteBatch spriteBatch, float scaleX, float scaleY)
    {
        Painter.Begin(spriteBatch, scaleX, scaleY);

        //virtual 640×480 layout drawn under a Scale(sx,sy) transform: solid rects point-scale crisply, and text cancels
        //the transform per draw (rasterized at native size) so it stays sharp. Mirrors the main UI's native pass.
        spriteBatch.Begin(samplerState: GlobalSettings.Sampler, transformMatrix: Matrix.CreateScale(scaleX, scaleY, 1f));

        Painter.FillRect(new Rectangle(0, 0, ChaosGame.VIRTUAL_WIDTH, ChaosGame.VIRTUAL_HEIGHT), Backdrop);
        Painter.FillRect(Panel, PanelFill);
        Painter.BorderRect(Panel, PanelBorder);

        DrawMain();

        spriteBatch.End();
    }

    /// <summary>
    ///     Shows a save that did not go through below the panel (<see cref="SaveNotices.ShowOn" />). A save of the config
    ///     file that its own failed read refused adds no line while <see cref="CONFIG_UNREADABLE_NOTICE" /> shows, which
    ///     says the same; a refusal for the legacy config names the legacy file.
    /// </summary>
    public void ShowSaveNotice(GuardedFile file, SaveResult result)
    {
        if ((result == SaveResult.Unreadable) && (file.Path == LauncherConfig.FilePath) && LauncherConfig.IsUnreadable
            && (file.UnreadableFileName == file.FileName))
            return;

        SaveNoticeLines.Add(MenuAlerts.NotSavedLine(file, result));
        RefreshNotices();
    }

    /// <summary>The notices that the launcher shows, for the tests.</summary>
    internal IReadOnlyList<string> NoticesForTests => Notices;

    public void UnloadContent() => Painter.Dispose();

    public void Dispose() => UnloadContent();

    #region Layout

    private void Layout()
    {
        DropdownButton = new Rectangle(Panel.X + 90, Panel.Y + 52, Panel.Right - 20 - (Panel.X + 90), ROW_HEIGHT);
        ThemeButton = new Rectangle(Panel.X + 90, Panel.Y + 86, Panel.Right - 20 - (Panel.X + 90), ROW_HEIGHT);
        AssetButton = new Rectangle(Panel.Right - 100, Panel.Y + 156, 80, ROW_HEIGHT);
        ResolutionButton = new Rectangle(Panel.X + 90, Panel.Y + 192, Panel.Right - 20 - (Panel.X + 90), ROW_HEIGHT);
        ConnectButton = new Rectangle(Panel.Right - 120, Panel.Bottom - 40, 100, 26);

        //clickable box + label at the bottom-left; toggles LauncherConfig.ShowLauncherAtStart
        ShowAtStartRow = new Rectangle(Panel.X + 20, Panel.Bottom - 34, 210, 16);

        DropdownRows.Clear();
        ThemeRows.Clear();
        ResolutionRows.Clear();

        ListScroll.SetMetrics(ListCount(), ListRows());

        if (CurrentMode == Mode.Dropdown)
            AddListRows(DropdownRows, DropdownButton, static i => LauncherConfig.Servers[i]);

        if (CurrentMode == Mode.ThemeDropdown)
            AddListRows(ThemeRows, ThemeButton, static i => i);

        if (CurrentMode == Mode.ResolutionDropdown)
            AddListRows(ResolutionRows, ResolutionButton, static i => i + 1);
    }

    //the rows of the open list below its button, from the first row that the scroll shows
    private void AddListRows<T>(List<(Rectangle Row, T Value)> rows, Rectangle button, Func<int, T> valueAt)
    {
        var y = button.Bottom;
        var end = Math.Min(ListScroll.Extent, ListScroll.Offset + ListScroll.Viewport);

        for (var i = ListScroll.Offset; i < end; i++)
        {
            rows.Add((new Rectangle(button.X, y, button.Width, ROW_HEIGHT), valueAt(i)));
            y += ROW_HEIGHT;
        }
    }

    private int ListCount() =>
        CurrentMode switch
        {
            Mode.Dropdown => LauncherConfig.Servers.Count,
            Mode.ThemeDropdown => ThemeEntries.Count,
            Mode.ResolutionDropdown => ResolutionCount,
            _ => 0
        };

    //the rows that the open list shows: up to MAX_LIST_ROWS, and only the rows that fit between its button and the bottom
    //of the window
    private int ListRows() => VisibleListRows(ListButton().Bottom);

    private Rectangle ListButton() =>
        CurrentMode switch
        {
            Mode.ThemeDropdown => ThemeButton,
            Mode.ResolutionDropdown => ResolutionButton,
            _ => DropdownButton
        };

    /// <summary>
    ///     The rows that a list below a button whose bottom is at <paramref name="top" /> shows: up to
    ///     <see cref="MAX_LIST_ROWS" />, and only the rows that fit in the window.
    /// </summary>
    internal static int VisibleListRows(int top) => Math.Clamp((ChaosGame.VIRTUAL_HEIGHT - top) / ROW_HEIGHT, 1, MAX_LIST_ROWS);

    //opens a list with its selection in view, at the bottom of the view when it is low
    private void OpenList(Mode mode, int selected)
    {
        CurrentMode = mode;

        if (mode == Mode.ResolutionDropdown)
            ResolutionCount = Game.MaxWindowMultiplierForDisplay();

        ListScroll.SetMetrics(ListCount(), ListRows());
        ListScroll.ScrollTo(selected - ListScroll.Viewport + 1);
    }

    #endregion

    #region Input

    private void HandleMouse()
    {
        //consume the discrete per-event stream (same contract as InputDispatcher) rather than edge-detecting the
        //polled IsLeftButtonHeld bool — polling drops a click whose down+up are drained in the same frame, which is
        //timing-dependent and diverged by platform (dead on Windows, fine on macOS).
        foreach (var evt in InputBuffer.Events)
        {
            //the wheel scrolls the open list one row a notch
            if ((evt.Kind == BufferedInputKind.MouseWheel) && (CurrentMode != Mode.Main))
            {
                ListScroll.WheelNotch(evt.WheelDelta);

                continue;
            }

            if ((evt.Kind != BufferedInputKind.MouseButton) || (evt.Button != MouseButton.Left))
                continue;

            var cursor = new Point(evt.X, evt.Y);

            //open the folder picker on the release. The picker stops the game loop until its dialog closes. If it opens on
            //the press, SDL does not see the release, and on X11 SDL keeps the pointer capture of the held button. Then no
            //window, the picker included, gets a click until the process stops.
            if (!evt.IsPress)
            {
                if (AssetButtonArmed && (CurrentMode == Mode.Main) && AssetButton.Contains(cursor))
                    BrowseForAssetFolder();

                AssetButtonArmed = false;

                continue;
            }

            //each press clears an old arm, because a focus change can lose a release
            AssetButtonArmed = false;

            switch (CurrentMode)
            {
                case Mode.Main:
                    HandleMainClick(cursor);

                    break;

                case Mode.Dropdown:
                    HandleDropdownClick(cursor);

                    break;

                case Mode.ThemeDropdown:
                    HandleThemeDropdownClick(cursor);

                    break;

                case Mode.ResolutionDropdown:
                    HandleResolutionDropdownClick(cursor);

                    break;
            }

            //Connect() replaces this screen mid-loop — stop touching state once that happens.
            if (Completed)
                return;
        }
    }

    private void HandleMainClick(Point cursor)
    {
        if (DropdownButton.Contains(cursor))
        {
            OpenList(Mode.Dropdown, LauncherConfig.Servers.IndexOf(PickedServer!));

            return;
        }

        if (ThemeButton.Contains(cursor))
        {
            OpenList(Mode.ThemeDropdown, UiThemeChoices.IndexOf(ThemeEntries, ThemeValue));

            return;
        }

        if (AssetButton.Contains(cursor))
        {
            AssetButtonArmed = true;

            return;
        }

        if (ResolutionButton.Contains(cursor))
        {
            OpenList(Mode.ResolutionDropdown, Game.CurrentWindowMultiplier - 1);

            return;
        }

        if (ShowAtStartRow.Contains(cursor))
        {
            ClientChoices.SetShowLauncherAtStart(!LauncherConfig.ShowLauncherAtStart);

            return;
        }

        if (ConnectButton.Contains(cursor) && CanConnect())
            Connect();
    }

    private void HandleThemeDropdownClick(Point cursor)
    {
        //clicking the button again closes the open dropdown
        if (ThemeButton.Contains(cursor))
        {
            CurrentMode = Mode.Main;

            return;
        }

        foreach (var (row, index) in ThemeRows)
            if (row.Contains(cursor))
            {
                ChooseTheme(ThemeEntries[index].Value);
                CurrentMode = Mode.Main;

                return;
            }

        //click anywhere else closes the dropdown
        CurrentMode = Mode.Main;
    }

    private void HandleResolutionDropdownClick(Point cursor)
    {
        //clicking the button again closes the open dropdown
        if (ResolutionButton.Contains(cursor))
        {
            CurrentMode = Mode.Main;

            return;
        }

        foreach (var (row, multiplier) in ResolutionRows)
            if (row.Contains(cursor))
            {
                //apply live so the window resizes immediately, then persist the (display-clamped) result
                ClientChoices.SetWindowSize(Game, multiplier);
                CurrentMode = Mode.Main;

                return;
            }

        //click anywhere else closes the dropdown
        CurrentMode = Mode.Main;
    }

    private void HandleDropdownClick(Point cursor)
    {
        //clicking the button again closes the open dropdown
        if (DropdownButton.Contains(cursor))
        {
            CurrentMode = Mode.Main;

            return;
        }

        foreach (var (row, entry) in DropdownRows)
            if (row.Contains(cursor))
            {
                Pick(entry);

                return;
            }

        //click anywhere else closes the dropdown
        CurrentMode = Mode.Main;
    }

    #endregion

    #region Actions

    private void BrowseForAssetFolder()
    {
        var picked = FolderPicker.Pick("Select your Dark Ages data folder", AssetPath);

        //the dialog ran its own message loop while the game loop waited; drop what the SDL watcher buffered in that time
        //(for example the click that closed the dialog), so that it is not a click on the launcher at the next frame
        InputBuffer.DiscardPending();

        //the picker is another process on macOS (osascript) and on Linux (zenity or kdialog), and it can keep the
        //activation when it closes. On macOS the hide of the system cursor then has no effect, and the OS cursor draws over
        //the game cursor. Raising the window when it is already in front does nothing, so raise it on every platform
        Game.RaiseWindow();

        if (picked is null)
            return;

        AssetPath = picked;
        RevalidateAssetPath();
    }

    //the settings are not loaded yet, so Connect hands the choice on
    private void ChooseTheme(string? value)
    {
        ThemeValue = value;
        ThemeChosen = true;
    }

    private void RevalidateAssetPath()
    {
        AssetPathProblem = DataContext.DataDirectoryProblem(AssetPath.Trim());
        AssetPathProblemText = $"Not a Dark Ages data folder: {AssetPathProblem}";
        RefreshNotices();
    }

    private void RefreshNotices()
        => Notices = [.. StartNotices(LauncherConfig.IsUnreadable, LauncherConfig.LoadFailureOf(AssetPath), LauncherConfig.LoadNotice), .. SaveNoticeLines];

    private bool CanConnect() => PickedServer is not null && AssetPathValid;

    private void Connect()
    {
        var server = PickedServer;

        if (server is null)
            return;

        LauncherConfig.AssetPath = AssetPath.Trim();
        LauncherConfig.SelectedServer = server.Key;
        LauncherConfig.Save();

        GlobalSettings.SetLobbyServer(server.Host, server.Port);
        GlobalSettings.DataPath = AssetPath.Trim();

        Completed = true;

        //replaces this screen (UnloadContent + Dispose) with the lobby screen — must be the last thing we do
        Game.FinishAssetInitialization(ThemeChosen ? new LauncherChoices(ThemeValue) : null);
    }

    #endregion

    #region Drawing

    private void DrawMain()
    {
        Painter.DrawText("Brigid", new Vector2(Panel.X + 20, Panel.Y + 16), TitleColor, TITLE_SIZE);
        Painter.DrawText("Server", new Vector2(Panel.X + 20, Painter.TextTop(DropdownButton, TEXT_SIZE)), LabelColor, TEXT_SIZE);

        var selected = PickedServer;
        Painter.FillRect(DropdownButton, FieldFill);
        Painter.BorderRect(DropdownButton, FieldBorder);

        var labelBox = new Rectangle(DropdownButton.X, DropdownButton.Y, DropdownButton.Width - 18, DropdownButton.Height);
        DrawClippedEnd(selected?.Display ?? "(no servers)", labelBox, selected is null ? BadColor : Color.White, TEXT_SIZE);
        DrawDownTriangle(DropdownButton.Right - 14, DropdownButton.Y + 10, LabelColor);

        DrawThemeRow();
        DrawAssetRow();
        DrawResolutionRow();
        DrawShowAtStartCheckbox();
        DrawButton(ConnectButton, "Connect", CanConnect(), new Color(60, 110, 70), new Color(110, 180, 120));

        //an open list can reach the bottom of the window, so it draws over the notices below the panel
        DrawStartNotices();

        if (CurrentMode == Mode.Dropdown)
            DrawDropdownList();

        if (CurrentMode == Mode.ThemeDropdown)
            DrawThemeDropdownList();

        if (CurrentMode == Mode.ResolutionDropdown)
            DrawResolutionDropdownList();
    }

    //why the launcher shows when the player did not ask for it, and the saves that failed, below the panel; each notice wraps
    //to the width of the panel, and the lines stop at the bottom of the window
    private void DrawStartNotices()
    {
        var y = Panel.Bottom + 8;

        foreach (var notice in Notices)
            foreach (var line in Painter.Wrap(notice, HINT_SIZE, Panel.Width - 12))
            {
                if (y + NOTICE_LINE_H > ChaosGame.VIRTUAL_HEIGHT)
                    return;

                Painter.DrawText(line, new Vector2(Panel.X + 6, y), BadColor, HINT_SIZE);
                y += NOTICE_LINE_H;
            }
    }

    private const int NOTICE_LINE_H = 15;

    /// <summary>
    ///     The notices below the panel: the config file could not be read, so the session does not save; the load of the
    ///     data folder ended the last start (<paramref name="loadFailure" />, with the archive that it names); the load of the
    ///     config file lost the player's choice (<paramref name="loadNotice" />). The saves that did not go through come after
    ///     them (<see cref="ShowSaveNotice" />). Internal for the tests.
    /// </summary>
    internal static List<string> StartNotices(bool configUnreadable, FailedFolder? loadFailure, string? loadNotice)
    {
        List<string> notices = [];

        if (configUnreadable)
            notices.Add(CONFIG_UNREADABLE_NOTICE);

        if (loadNotice is not null)
            notices.Add(loadNotice);

        if (loadFailure is not null)
            notices.Add(LoadFailedNotice(loadFailure.Archive));

        return notices;
    }

    internal const string CONFIG_UNREADABLE_NOTICE = "Brigid could not read its settings, so it does not save your choices this session.";

    /// <summary>The notice of a data folder whose load ended the last start: it names the archive that could not be read, when the load named one.</summary>
    internal static string LoadFailedNotice(string? archive)
        => $"The last start could not load this data folder{(string.IsNullOrWhiteSpace(archive) ? "" : $": it could not read {archive}")}. Repair it, or choose another.";

    private void DrawThemeRow()
    {
        Painter.DrawText("Theme", new Vector2(Panel.X + 20, Painter.TextTop(ThemeButton, TEXT_SIZE)), LabelColor, TEXT_SIZE);

        Painter.FillRect(ThemeButton, FieldFill);
        Painter.BorderRect(ThemeButton, FieldBorder);

        //a choice applies at the lobby that follows
        var labelBox = new Rectangle(ThemeButton.X, ThemeButton.Y, ThemeButton.Width - 18, ThemeButton.Height);
        DrawClippedEnd(ThemeEntries[UiThemeChoices.IndexOf(ThemeEntries, ThemeValue)].Label, labelBox, Color.White, TEXT_SIZE);
        DrawDownTriangle(ThemeButton.Right - 14, ThemeButton.Y + 10, LabelColor);
    }

    private void DrawThemeDropdownList()
    {
        var selected = UiThemeChoices.IndexOf(ThemeEntries, ThemeValue);

        foreach (var (row, index) in ThemeRows)
        {
            Painter.FillRect(row, index == selected ? FieldFocusFill : FieldFill);
            Painter.BorderRect(row, FieldBorder);
            DrawClippedEnd(ThemeEntries[index].Label, row, Color.White, TEXT_SIZE);
        }

        DrawListScrollBar();
    }

    private void DrawResolutionRow()
    {
        Painter.DrawText("Resolution", new Vector2(Panel.X + 20, Painter.TextTop(ResolutionButton, TEXT_SIZE)), LabelColor, TEXT_SIZE);

        Painter.FillRect(ResolutionButton, FieldFill);
        Painter.BorderRect(ResolutionButton, FieldBorder);

        var labelBox = new Rectangle(ResolutionButton.X, ResolutionButton.Y, ResolutionButton.Width - 18, ResolutionButton.Height);
        DrawClippedEnd(ClientChoices.WindowSizeLabel(Game.CurrentWindowMultiplier), labelBox, Color.White, TEXT_SIZE);
        DrawDownTriangle(ResolutionButton.Right - 14, ResolutionButton.Y + 10, LabelColor);
    }

    private void DrawResolutionDropdownList()
    {
        foreach (var (row, multiplier) in ResolutionRows)
        {
            var isSelected = multiplier == Game.CurrentWindowMultiplier;
            Painter.FillRect(row, isSelected ? FieldFocusFill : FieldFill);
            Painter.BorderRect(row, FieldBorder);
            DrawClippedEnd(ClientChoices.WindowSizeLabel(multiplier), row, Color.White, TEXT_SIZE);
        }

        DrawListScrollBar();
    }

    private void DrawAssetRow()
    {
        var labelY = Panel.Y + 128;
        var pathBox = new Rectangle(Panel.X + 20, AssetButton.Y, AssetButton.X - 8 - (Panel.X + 20), AssetButton.Height);

        Painter.DrawText("Data folder", new Vector2(Panel.X + 20, labelY), LabelColor, TEXT_SIZE);

        if (AssetPathValid)
        {
            DrawClippedFront(AssetPath, pathBox, OkColor, HINT_SIZE);
            DrawButton(AssetButton, "Change", true, new Color(45, 50, 62), FieldBorder);
        } else
        {
            DrawClippedEnd(AssetPathProblemText, pathBox, BadColor, HINT_SIZE);
            DrawButton(AssetButton, "Browse", true, new Color(60, 70, 92), FocusBorder);
        }
    }

    private void DrawShowAtStartCheckbox()
    {
        var box = new Rectangle(ShowAtStartRow.X, ShowAtStartRow.Y, 14, 14);
        Painter.FillRect(box, FieldFill);
        Painter.BorderRect(box, LauncherConfig.ShowLauncherAtStart ? FocusBorder : FieldBorder);

        if (LauncherConfig.ShowLauncherAtStart)
            Painter.FillRect(new Rectangle(box.X + 3, box.Y + 3, 8, 8), OkColor);

        Painter.DrawText(ClientChoices.SHOW_LAUNCHER_AT_START, new Vector2(box.Right + 8, Painter.TextTop(box, HINT_SIZE)), LabelColor, HINT_SIZE);
    }

    private void DrawDropdownList()
    {
        foreach (var (row, entry) in DropdownRows)
        {
            var isSelected = entry == PickedServer;
            Painter.FillRect(row, isSelected ? FieldFocusFill : FieldFill);
            Painter.BorderRect(row, FieldBorder);
            DrawClippedEnd(entry.Display, row, Color.White, TEXT_SIZE);
        }

        DrawListScrollBar();
    }

    //a thin bar at the right of a list that scrolls: its length and place show the rows in view
    private void DrawListScrollBar()
    {
        if (!ListScroll.CanScroll)
            return;

        //the rows touch, so the list is the view of the model below the button
        var button = ListButton();
        var list = new Rectangle(button.X, button.Bottom, button.Width, ListScroll.Viewport * ROW_HEIGHT);
        var length = Math.Max(8, list.Height * ListScroll.Viewport / ListScroll.Extent);
        var top = list.Y + (list.Height - length) * ListScroll.Offset / ListScroll.Max;
        Painter.FillRect(new Rectangle(list.Right - 4, top, 3, length), FocusBorder);
    }

    private void DrawButton(Rectangle rect, string label, bool enabled, Color fill, Color border)
    {
        Painter.FillRect(rect, enabled ? fill : new Color(45, 50, 62));
        Painter.BorderRect(rect, enabled ? border : FieldBorder);

        var width = Painter.Measure(label, TEXT_SIZE);
        var pos = new Vector2(rect.X + (rect.Width - width) / 2f, Painter.TextTop(rect, TEXT_SIZE));
        Painter.DrawText(label, pos, enabled ? Color.White : new Color(120, 128, 140), TEXT_SIZE);
    }

    private void DrawDownTriangle(int centerX, int top, Color color)
    {
        //axis-aligned approximation of a downward triangle: stacked centered rows of decreasing width
        for (var row = 0; row < 4; row++)
        {
            var halfWidth = 4 - row;
            Painter.FillRect(new Rectangle(centerX - halfWidth, top + row, halfWidth * 2 + 1, 1), color);
        }
    }

    //left-aligned within box, trimming the FRONT so the tail (e.g. the end of a path) stays visible
    private void DrawClippedFront(string text, Rectangle box, Color color, float size)
    {
        var x = box.X + 2;

        if (string.IsNullOrEmpty(text))
            return;

        var maxWidth = box.Width - 4;
        var drawn = text;

        //once trimming starts the ellipsis is part of the drawn width, so measure it with the tail
        if (Painter.Measure(text, size) > maxWidth)
        {
            var shown = text;

            do
                shown = shown[1..];
            while (shown.Length > 1 && Painter.Measure("..." + shown, size) > maxWidth);

            drawn = "..." + shown;
        }

        Painter.DrawText(drawn, new Vector2(x, Painter.TextTop(box, size)), color, size);
    }

    //left-aligned within box, trimming the END to fit
    private void DrawClippedEnd(string text, Rectangle box, Color color, float size)
    {
        if (string.IsNullOrEmpty(text))
            return;

        var maxWidth = box.Width - 12;
        var shown = text;

        while (shown.Length > 1 && Painter.Measure(shown + "...", size) > maxWidth)
            shown = shown[..^1];

        if (shown.Length < text.Length)
            shown += "...";

        Painter.DrawText(shown, new Vector2(box.X + 6, Painter.TextTop(box, size)), color, size);
    }

    #endregion
}
