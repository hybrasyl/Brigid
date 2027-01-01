using System.Globalization;
using Brigid.Data;
using Brigid.Definitions;
using Brigid.ViewModel;

namespace Brigid.Systems;

/// <summary>
///     Reads and writes the global client settings file (brigid.cfg) in the original DarkAges line-delimited
///     "Key : Value" format. Stored in the per-user app root (<see cref="AppPaths.SettingsFile" />); on first run,
///     settings are imported from the legacy <c>Darkages.cfg</c> in the game-data folder when the new file is absent.
///     Client-wide preferences only (volume, font, UI theme, option toggles) — not per-server/character.
/// </summary>
public static class ClientSettings
{
    private const string LEGACY_FILE_NAME = "Darkages.cfg";
    public static bool UseGroupWindow { get; set; } = true;
    public static int ChattingMode { get; set; }
    public static bool DoGroundAnimation { get; set; } = true;
    public static bool EnableProfileClick { get; set; } = true;

    //index into FontEngine's selectable UI faces; persisted in the legacy "EngFont" slot.
    public static int FontIndex { get; set; }

    //one-time decision on importing legacy per-character config from the old in-game-folder location.
    public const int MigrationUndecided = -1;
    public const int MigrationSkip = 0;
    public const int MigrationImport = 1;
    public static int LegacyCharacterImport { get; set; } = MigrationUndecided;

    //the pack_id of the selected ui_theme pack; null selects the first installed theme. Not a legacy key.
    public static string? UiTheme { get; set; }

    //the font of the buttons and the tabs (BRIG-251): a name of FontEngine.ButtonFontNames; null for the theme's font. Not
    //a legacy key.
    public static string? ButtonFont { get; set; }

    //the new HUD's chat box (BRIG-145): the name of the selected tab and whether the box is hidden. Not legacy keys.
    public static string SelectedChatTab { get; set; } = ChatTab.Chat.Name;
    public static bool ChatBoxHidden { get; set; }

    //the custom tabs of the chat box, in the order of the row: one ChatTab line each. Not a legacy key.
    public static IReadOnlyList<ChatTab> ChatTabs { get; set; } = [];

    //the toasts of the new HUD (BRIG-162): all of them, and the sources that the player turned off. Not legacy keys.
    public static bool ShowToasts { get; set; } = true;
    public static IReadOnlySet<string> ToastSourcesOff { get; set; } = new HashSet<string>();

    //the movable inventory window of the new HUD (BRIG-186): whether it is open, and its place in virtual px, or null for
    //the centre of the world. Not legacy keys.
    public static bool MovableInventoryOpen { get; set; }
    public static (int X, int Y)? MovableInventoryPlace { get; set; }

    //the view of the Vault window of the new HUD (BRIG-198): true for the grid of item slots, false for the rows. Not a
    //legacy key.
    public static bool VaultIconView { get; set; }

    //the view of the Inventory window and the movable inventory of the new HUD (BRIG-220): true for the rows, false for the
    //grid of slots. Not a legacy key.
    public static bool InventoryListView { get; set; }

    //the group unit frames of the new HUD (BRIG-200): true when the player folded them to their buttons. Not a legacy key.
    public static bool GroupFramesFolded { get; set; }

    //the chat of the new HUD (BRIG-216): true for focused chat, and the place of the windowed chat box in virtual px, or
    //null for its default place. Not legacy keys.
    public static bool ChatFocused { get; set; }
    public static (int X, int Y)? ChatBoxPlace { get; set; }

    //the layout of the HUD that the player used last on a retail server (BRIG-156 D-E13); any other server shows New. Not
    //a legacy key.
    public static HudLayout RetailHudLayout { get; set; }
    public static bool GroupOpen { get; set; }
    public static int MusicVolume { get; set; } = 5;
    public static int AmbienceVolume { get; set; } = 5;
    public static bool RecordNpcChat { get; set; } = true;
    public static int ScrollLevel { get; set; }

    //defaults match the original client
    public static int SoundVolume { get; set; } = 5;
    public static int Speed { get; set; } = 100;
    public static bool UseShiftKeyForAltPanels { get; set; } = true;

    private const string FILE_DESCRIPTION = "settings";

    private static string FilePath => AppPaths.SettingsFile;

    /// <summary>
    ///     True when a toast of <paramref name="source" /> shows: toasts are on, and the source is not off. A toast with no
    ///     source has only the switch of all toasts.
    /// </summary>
    public static bool ShowsToast(string? source) => ShowToasts && ((source is null) || !ToastSourcesOff.Contains(source));

    //legacy in-game-folder location, read once on first run when the new file doesn't exist yet; never for a temporary app
    //folder (BRIGID_APP_ROOT), which starts with only what the test put in it
    private static string? LegacyFilePath =>
        AppPaths.LegacySource(GlobalSettings.DataPath) is { } dataPath ? Path.Combine(dataPath, LEGACY_FILE_NAME) : null;

    /// <summary>
    ///     Replaces the saved settings with the choices made in the launcher, and saves. Call it after <see cref="Load" />,
    ///     which would otherwise replace them.
    /// </summary>
    public static void Apply(LauncherChoices choices)
    {
        UiTheme = choices.UiTheme;
        Save();
    }

    /// <summary>
    ///     The <c>UiTheme</c> value saved in <c>brigid.cfg</c>, read without <see cref="Load" />: the launcher shows it
    ///     before the settings load. Null when the file, the line or the value is absent, or the file cannot be read.
    /// </summary>
    public static string? ReadSavedUiTheme() => ReadSavedUiTheme(FilePath);

    /// <summary>The <c>UiTheme</c> value saved in the settings file at <paramref name="path" />. Internal for the tests.</summary>
    internal static string? ReadSavedUiTheme(string path)
    {
        if (!File.Exists(path))
            return null;

        try
        {
            foreach (var line in File.ReadLines(path))
                if (TrySplit(line, out var key, out var value) && (key == "UiTheme"))
                    return value.Length > 0 ? value : null;
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            //Load reads the file again when the assets load, and uses its defaults if it still cannot
        }

        return null;
    }

    //a "Key: Value" line, both trimmed
    private static bool TrySplit(string line, out string key, out string value)
    {
        var colonIndex = line.IndexOf(':');

        if (colonIndex < 0)
        {
            key = value = string.Empty;

            return false;
        }

        key = line[..colonIndex].Trim();
        value = line[(colonIndex + 1)..].Trim();

        return true;
    }

    /// <summary>A place written as "x,y" in whole numbers; false for anything else. Internal for the tests.</summary>
    internal static bool TryParsePlace(string value, out (int X, int Y) place)
    {
        place = default;
        var parts = value.Split(',');

        if ((parts.Length != 2)
            || !int.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var x)
            || !int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var y))
            return false;

        place = (x, y);

        return true;
    }

    /// <summary>
    ///     Loads settings into static properties. Reads the per-user <c>brigid.cfg</c>; on first run (before it exists)
    ///     falls back to the legacy <c>Darkages.cfg</c> and migrates it to the new location. Uses defaults if neither
    ///     file exists. A <c>brigid.cfg</c> that cannot be read gives the defaults, and its save is refused, so the
    ///     defaults do not replace the player's settings (see <see cref="GuardedFile" />).
    /// </summary>
    public static void Load() => Load(FilePath, LegacyFilePath);

    /// <summary>
    ///     Loads <paramref name="path" />, or, when it is missing, the legacy file at <paramref name="legacyPath" />, and
    ///     saves the legacy settings to <paramref name="path" />. Internal for the tests.
    /// </summary>
    /// <remarks>
    ///     Only a file that the read does not find is missing: a check that fails is not a missing file, and the legacy
    ///     settings then do not replace it. A legacy file that cannot be read refuses the saves of <paramref name="path" />
    ///     for the session; a save of the defaults would make <paramref name="path" />, and the legacy file would not be
    ///     tried again at the next start.
    /// </remarks>
    internal static void Load(string path, string? legacyPath)
    {
        var file = GuardedFile.ForSession(path, FILE_DESCRIPTION);
        Load(path);

        if (!file.WasMissing || legacyPath is null)
            return;

        var legacy = GuardedFile.ForSession(legacyPath, FILE_DESCRIPTION);

        if (!Load(legacyPath))
            file.RefuseSavesUntilRead(legacy.FileName);
        else if (!legacy.WasMissing)
            Save(path);
    }

    /// <summary>
    ///     Loads the settings file at <paramref name="path" /> into the static properties. Returns false when the file
    ///     cannot be read, so the first-run migration does not save. Internal for the tests.
    /// </summary>
    internal static bool Load(string path)
    {
        var file = GuardedFile.ForSession(path, FILE_DESCRIPTION);
        var lines = file.Read(File.ReadAllLines, []);

        if (file.IsUnreadable)
            return false;

        var chatTabs = new List<ChatTab>();
        ChatTabs = chatTabs;
        var toastSourcesOff = new HashSet<string>();
        ToastSourcesOff = toastSourcesOff;

        foreach (var line in lines)
        {
            if (!TrySplit(line, out var key, out var value))
                continue;

            switch (key)
            {
                case "Sound Volume":
                    if (int.TryParse(value, out var sv))
                        SoundVolume = Math.Clamp(sv, 0, 10);

                    break;

                case "Music Volume":
                    if (int.TryParse(value, out var mv))
                        MusicVolume = Math.Clamp(mv, 0, 10);

                    break;

                case "Ambience Volume":
                    if (int.TryParse(value, out var av))
                        AmbienceVolume = Math.Clamp(av, 0, 10);

                    break;

                case "doGroundAnimation":
                    DoGroundAnimation = value == "1";

                    break;

                case "SkillSpellSelectByToggle":
                    UseShiftKeyForAltPanels = value != "1";

                    break;

                case "GroupAnswer":
                    GroupOpen = value == "1";

                    break;

                case "ScrollLevel":
                    if (int.TryParse(value, out var sl))
                        ScrollLevel = sl;

                    break;

                case "UserClickMode":
                    EnableProfileClick = value != "1";

                    break;

                case "MonsterSayRecordMode":
                    RecordNpcChat = value == "1";

                    break;

                case "GroupObjectOption":
                    UseGroupWindow = value == "1";

                    break;

                case "Chatting Mode":
                    if (int.TryParse(value, out var cm))
                        ChattingMode = cm;

                    break;

                case "Speed":
                    if (int.TryParse(value, out var spd))
                        Speed = spd;

                    break;

                case "EngFont":
                    if (int.TryParse(value, out var ef) && ef >= 0)
                        FontIndex = ef;

                    break;

                case "ImportCharacterData":
                    if (int.TryParse(value, out var ci))
                        LegacyCharacterImport = ci;

                    break;

                case "UiTheme":
                    UiTheme = value.Length > 0 ? value : null;

                    break;

                case "ButtonFont":
                    ButtonFont = value.Length > 0 ? value : null;

                    break;

                case "SelectedChatTab":
                    if (value.Length > 0)
                        SelectedChatTab = value;

                    break;

                case "ChatBoxHidden":
                    ChatBoxHidden = value == "1";

                    break;

                case "ChatTab":
                    if (ChatTab.TryParseSetting(value, out var tab))
                        chatTabs.Add(tab);
                    else
                        DataDiagnostics.Log?.Invoke($"ClientSettings: skipped the chat tab line \"{value}\"");

                    break;

                case "ShowToasts":
                    ShowToasts = value == "1";

                    break;

                case "ToastSourceOff":
                    if (value.Length > 0)
                        toastSourcesOff.Add(value);

                    break;

                case "MovableInventoryOpen":
                    MovableInventoryOpen = value == "1";

                    break;

                case "VaultIconView":
                    VaultIconView = value == "1";

                    break;

                case "InventoryListView":
                    InventoryListView = value == "1";

                    break;

                case "GroupFramesFolded":
                    GroupFramesFolded = value == "1";

                    break;

                case "ChatFocused":
                    ChatFocused = value == "1";

                    break;

                case "RetailHudLayout":
                    if (Enum.GetNames<HudLayout>().Contains(value))
                        RetailHudLayout = Enum.Parse<HudLayout>(value);
                    else
                        DataDiagnostics.Log?.Invoke($"ClientSettings: skipped the HUD layout \"{value}\"");

                    break;

                case "ChatBoxPlace":
                    if (TryParsePlace(value, out var chatPlace))
                        ChatBoxPlace = chatPlace;
                    else
                        DataDiagnostics.Log?.Invoke($"ClientSettings: skipped the chat box place \"{value}\"");

                    break;

                case "MovableInventoryPlace":
                    if (TryParsePlace(value, out var place))
                        MovableInventoryPlace = place;
                    else
                        DataDiagnostics.Log?.Invoke($"ClientSettings: skipped the movable inventory place \"{value}\"");

                    break;
            }
        }

        return true;
    }

    /// <summary>
    ///     Saves the current settings to <c>brigid.cfg</c> (per-user app root) in the original format. Best-effort —
    ///     never throws on a write failure, and does not write a file whose read failed.
    /// </summary>
    public static void Save() => Save(FilePath);

    /// <summary>Saves the current settings to the file at <paramref name="path" />. Internal for the tests.</summary>
    internal static SaveResult Save(string path) => GuardedFile.ForSession(path, FILE_DESCRIPTION).SaveText(
        writer =>
        {
            writer.WriteLine("Version: 9728");
            writer.WriteLine("Port: 5");
            writer.WriteLine($"Speed: {Speed}");
            writer.WriteLine("KeyBoard: 0");
            writer.WriteLine("Tel: 1");
            writer.WriteLine("HanFont: 0");
            writer.WriteLine($"EngFont: {FontIndex}");
            writer.WriteLine($"ImportCharacterData: {LegacyCharacterImport}");
            writer.WriteLine($"UiTheme: {UiTheme}");
            writer.WriteLine($"ButtonFont: {ButtonFont}");
            writer.WriteLine($"SelectedChatTab: {SelectedChatTab}");
            writer.WriteLine($"ChatBoxHidden: {(ChatBoxHidden ? 1 : 0)}");

            foreach (var tab in ChatTabs)
                writer.WriteLine($"ChatTab: {tab.ToSetting()}");

            writer.WriteLine($"ShowToasts: {(ShowToasts ? 1 : 0)}");

            foreach (var source in ToastSourcesOff.Order(StringComparer.Ordinal))
                writer.WriteLine($"ToastSourceOff: {source}");

            writer.WriteLine($"MovableInventoryOpen: {(MovableInventoryOpen ? 1 : 0)}");
            writer.WriteLine($"VaultIconView: {(VaultIconView ? 1 : 0)}");
            writer.WriteLine($"InventoryListView: {(InventoryListView ? 1 : 0)}");
            writer.WriteLine($"GroupFramesFolded: {(GroupFramesFolded ? 1 : 0)}");
            writer.WriteLine($"ChatFocused: {(ChatFocused ? 1 : 0)}");
            writer.WriteLine($"RetailHudLayout: {RetailHudLayout}");

            if (ChatBoxPlace is { } chatPlace)
                writer.WriteLine($"ChatBoxPlace: {chatPlace.X},{chatPlace.Y}");

            if (MovableInventoryPlace is { } place)
                writer.WriteLine($"MovableInventoryPlace: {place.X},{place.Y}");

            writer.WriteLine("Tel1: \"Nexus\",\"1\"");
            writer.WriteLine("Tel2: \"Nexus\",\"2\"");
            writer.WriteLine("Tel3: \"Nexus\",\"3\"");
            writer.WriteLine("Tel4: \"Nexus\",\"4\"");
            writer.WriteLine($"Chatting Mode : {ChattingMode}");
            writer.WriteLine($"doGroundAnimation : {(DoGroundAnimation ? 1 : 0)}");
            writer.WriteLine($"Sound Volume : {SoundVolume}");
            writer.WriteLine($"Music Volume : {MusicVolume}");
            writer.WriteLine($"Ambience Volume : {AmbienceVolume}");
            writer.WriteLine($"SkillSpellSelectByToggle : {(UseShiftKeyForAltPanels ? 0 : 1)}");
            writer.WriteLine($"GroupAnswer : {(GroupOpen ? 1 : 0)}");
            writer.WriteLine($"ScrollLevel : {ScrollLevel}");
            writer.WriteLine($"UserClickMode : {(EnableProfileClick ? 0 : 1)}");
            writer.WriteLine($"MonsterSayRecordMode : {(RecordNpcChat ? 1 : 0)}");
            writer.WriteLine($"GroupObjectOption : {(UseGroupWindow ? 1 : 0)}");
        });
}