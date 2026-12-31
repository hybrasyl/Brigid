#region
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Brigid.Data.Models;
#endregion

namespace Brigid.Data.Repositories;

/// <summary>The per-character files that the client reads and saves.</summary>
public enum CharacterFile
{
    FamilyList,
    Family,
    FriendList,
    FriendNotes,
    Ignore,
    Macros,
    SkillChants,
    SpellChants,
    ProfileText,

    //the files of one server, in the server folder of the character
    Hotbar,
    PersonalView,
    Experience
}

/// <summary>
///     Manages per-character config files (macros, chants, friends, family) stored per-server, per-character under
///     <c>{AppPaths.ProfilesDir}/{serverKey}/{characterName}</c> — a writable per-user location, keyed by server so the
///     same character name on different servers no longer shares one folder. Legacy config from the old in-game-folder
///     location is imported once on init.
/// </summary>
/// <remarks>
///     Each file is a <see cref="GuardedFile" />, made again at each open: a file that another program holds, or that is
///     denied, loads as null, and its save is refused until a read of it succeeds, so that empty data never replaces
///     good data (BRIG-177). A save before the first read of its file after an open is refused too, with no notice: the
///     client then holds only defaults. The client does not support a hand edit of these files while it runs.
/// </remarks>
public sealed class LocalPlayerSettingsRepository
{
    private const string EXPERIENCE_FILE = "Experience.cfg";
    private const string LEVEL_KEY = "Level";
    private const string ABILITY_KEY = "Ability";
    private const string FAMILY_LIST_FILE = "Familylist.cfg";
    private const string FAMILY_FILE = "Family.cfg";
    private const string FRIEND_LIST_FILE = "Friendlist.cfg";
    private const string FRIEND_NOTES_FILE = "FriendNotes.cfg";
    private const string IGNORE_FILE = "Ignore.cfg";
    private const char FIELD = '|';
    private const string HOTBAR_FILE = "Hotbar.cfg";
    private const string MACRO_FILE = "Macro.cfg";
    private const string PERSONAL_VIEW_FILE = "PersonalView.cfg";
    private const string SKILL_BOOK_FILE = "SkillBook.cfg";
    private const string SPELL_BOOK_FILE = "SpellBook.cfg";
    private const string PROFILE_TEXT_FILE = "profile.txt";

    /// <summary>
    ///     The file in the character folder that says the legacy import is done: a later import copies nothing, so a file
    ///     that the player deleted (a journal) does not come back.
    /// </summary>
    internal const string LEGACY_IMPORT_DONE_FILE = "legacy-import.done";

    private string PlayerDirectory { get; set; } = null!;

    //the files of this character, made again at each open, so that a new character or session reads each file again
    private readonly Dictionary<CharacterFile, GuardedFile> Files = [];

    //the files of this open that a load read. A save of a file that was not read would write the client's defaults over
    //the player's file: before the first display of a new character, the folder is still the last character's
    private readonly HashSet<CharacterFile> ReadFiles = [];

    //the folder of this character's files that belong to one server: the hotbar, the level starts and the pins. The
    //character folder has one key for every Hybrasyl host (ServerProfileKey), so QA and production share it
    private string ServerDirectory { get; set; } = null!;

    public string ExperiencePath => Files[CharacterFile.Experience].Path;
    public string FamilyListPath => Files[CharacterFile.FamilyList].Path;
    public string FamilyPath => Files[CharacterFile.Family].Path;
    public string FriendListPath => Files[CharacterFile.FriendList].Path;
    public string FriendNotesPath => Files[CharacterFile.FriendNotes].Path;
    public string HotbarPath => Files[CharacterFile.Hotbar].Path;
    public string IgnorePath => Files[CharacterFile.Ignore].Path;
    public string MacroPath => Files[CharacterFile.Macros].Path;
    public string SkillBookPath => Files[CharacterFile.SkillChants].Path;
    public string SpellBookPath => Files[CharacterFile.SpellChants].Path;

    // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
    public bool IsInitialized => PlayerDirectory is not null;
    public string PersonalViewPath => Files[CharacterFile.PersonalView].Path;

    /// <summary>The character folder: it holds the journals and the notes of the Diary (BRIG-155, <see cref="DiaryStore" />).</summary>
    public string CharacterFolder => PlayerDirectory;

    /// <summary>
    ///     Joins a file name to the character folder. Returns false before Initialize, and for a name that is not a
    ///     bare, cross-platform file name (see <see cref="FileNames.IsSafeName" />). A caller can pass a server-sent
    ///     name, and Path.Combine follows a rooted name or ".." out of the folder.
    /// </summary>
    public bool TryGetFilePath(string fileName, [NotNullWhen(true)] out string? path)
    {
        path = IsInitialized ? CombineBareName(PlayerDirectory, fileName) : null;

        return path is not null;
    }

    internal static string? CombineBareName(string directory, string fileName)
        => FileNames.IsSafeName(fileName) ? Path.Combine(directory, fileName) : null;

    /// <summary>
    ///     Initializes the repository for a specific character on a specific server. Character config lives under
    ///     <c>{AppPaths.ProfilesDir}/{serverKey}/{characterName}</c> (writable per-user location, keyed by server so the
    ///     same name on different servers doesn't collide). Creates the directory and imports any legacy config from the old
    ///     in-game-folder location on first use. No empty default file is made (a missing file reads as empty), so a legacy
    ///     file that did not copy is tried again at the next import. The files that belong to one server go in a folder of
    ///     the character folder named <paramref name="server" /> (<see cref="ServerEndpoint.WorldKey" />). Only the retail
    ///     profile imports (<see cref="ImportsLegacyInto" />).
    /// </summary>
    //the character name is server-supplied — sanitize it before it becomes a path segment so a hostile/odd name
    //can't escape the profiles root. The legacy import still reads the raw-named legacy folder as its source.
    public void Initialize(string characterName, string serverKey, string server, bool importLegacy)
        => OpenAndImport(
            AppPaths.ProfileDir(serverKey, FileNames.ToSafeName(characterName)),
            server,
            serverKey,
            importLegacy ? LegacyFolderFor(AppPaths.LegacySource(DataContext.DataPath), characterName) : null);

    /// <summary>
    ///     True when the profile of <paramref name="serverKey" /> takes the legacy import. The legacy folders are the
    ///     retail client's, and only retail servers use them, so only the retail profile takes them. A character of
    ///     the same name on another server then never gets the files of the retail character, and its portrait and
    ///     profile text never go to that server.
    /// </summary>
    internal static bool ImportsLegacyInto(string serverKey) => serverKey == ServerProfileKey.RetailKey;

    private void OpenAndImport(string folder, string server, string serverKey, string? legacyDir)
    {
        Open(folder, server);

        if (legacyDir is not null && ImportsLegacyInto(serverKey))
            ImportLegacyCharacterFiles(legacyDir);
    }

    //a new character or server reads each file of a new path again, so a file that could not be read gets another try;
    //a file whose path does not change (the character files at a world transfer) keeps its read. A new session reads
    //every file again (CloseCharacter). The files that belong to one server go in a folder of the character folder
    //named after the world (ServerEndpoint.WorldKey)
    private void Open(string directory, string server)
    {
        PlayerDirectory = directory;
        ServerDirectory = Path.Combine(directory, FileNames.ToSafeName(server));

        foreach (var file in Enum.GetValues<CharacterFile>())
        {
            var (name, description, perServer) = SpecOf(file);
            var path = Path.Combine(perServer ? ServerDirectory : directory, name);

            if (Files.TryGetValue(file, out var open) && (open.Path == path))
                continue;

            Files[file] = new GuardedFile(path, description);
            ReadFiles.Remove(file);
        }

        DataDiagnostics.Try(() => Directory.CreateDirectory(ServerDirectory), "create profile dir");
    }

    /// <summary>
    ///     The end of a session: each save is refused until the next login reads its file again. Until then the folder is
    ///     still the last character's, and the empty boxes of the new session must not save over its files. A save that
    ///     does not go through in the next session gives a notice again.
    /// </summary>
    public void CloseCharacter()
    {
        ReadFiles.Clear();

        foreach (var file in Files.Values)
            file.ForgetNotice();
    }

    //the file name, what the file holds in the words of the player, and whether it goes in the server folder
    private static (string Name, string Description, bool PerServer) SpecOf(CharacterFile file)
        => file switch
        {
            CharacterFile.FamilyList   => (FAMILY_LIST_FILE, "legacy family list", false),
            CharacterFile.Family       => (FAMILY_FILE, "family", false),
            CharacterFile.FriendList   => (FRIEND_LIST_FILE, "friend list", false),
            CharacterFile.FriendNotes  => (FRIEND_NOTES_FILE, "friend notes", false),
            CharacterFile.Ignore       => (IGNORE_FILE, "ignore list", false),
            CharacterFile.Macros       => (MACRO_FILE, "macros", false),
            CharacterFile.SkillChants  => (SKILL_BOOK_FILE, "skill chants", false),
            CharacterFile.SpellChants  => (SPELL_BOOK_FILE, "spell chants", false),
            CharacterFile.ProfileText  => (PROFILE_TEXT_FILE, "profile text", false),
            CharacterFile.Hotbar       => (HOTBAR_FILE, "hotbar", true),
            CharacterFile.PersonalView => (PERSONAL_VIEW_FILE, "pinned stats", true),
            CharacterFile.Experience   => (EXPERIENCE_FILE, "level starts", true),
            _                          => throw new ArgumentOutOfRangeException(nameof(file), file, null)
        };

    /// <summary>Uses <paramref name="folder" /> as the character folder and its folder for <paramref name="server" />, with no import.</summary>
    internal void UseFolderForTests(string folder, string server = "test.example Test") => Open(folder, server);

    /// <summary>Opens <paramref name="folder" /> as <see cref="Initialize" /> does, with the import from <paramref name="legacyDir" />.</summary>
    internal void OpenWithImportForTests(string folder, string legacyDir, string serverKey = ServerProfileKey.RetailKey)
        => OpenAndImport(folder, "test.example Test", serverKey, legacyDir);

    /// <summary>
    ///     True when the old in-game-folder location holds per-character config worth importing — a subdirectory of
    ///     <c>DataPath</c> containing at least one recognizable config file. Drives the one-time import offer. Null when
    ///     the scan found none but could not read a folder (a denied <c>lost+found</c>), so the answer is not known. A
    ///     temporary app folder (<c>BRIGID_APP_ROOT</c>) finds none (<see cref="AppPaths.LegacySource" />).
    /// </summary>
    public bool? HasLegacyCharacterData() => HasLegacyCharacterData(AppPaths.LegacySource(DataContext.DataPath));

    /// <summary>As <see cref="HasLegacyCharacterData()" />, in <paramref name="dataPath" />. Internal for the tests.</summary>
    /// <param name="dataPath">The game folder.</param>
    /// <param name="listFolders">Lists the folders of the game folder; the tests give them in a fixed order.</param>
    /// <param name="listFiles">Lists the files of a folder; the tests give one that is denied.</param>
    internal static bool? HasLegacyCharacterData(string? dataPath, Func<string, string[]>? listFolders = null, Func<string, string[]>? listFiles = null)
    {
        if (string.IsNullOrEmpty(dataPath))
            return false;

        listFolders ??= Directory.GetDirectories;
        listFiles ??= Directory.GetFiles;
        var folders = Array.Empty<string>();
        var missing = false;

        //Directory.Exists is also false when the check fails, so only a listing that does not find the folder makes it
        //missing; a listing that fails otherwise is not known
        if (!DataDiagnostics.Try(
                () =>
                {
                    try
                    {
                        folders = listFolders(dataPath);
                    } catch (DirectoryNotFoundException)
                    {
                        missing = true;
                    }
                }, "list the data folder for legacy character data"))
            return null;

        if (missing)
            return false;

        //each folder on its own: one folder that cannot be read does not end the scan of the others
        var unknown = false;

        foreach (var folder in folders)
        {
            var names = Array.Empty<string>();

            if (!DataDiagnostics.Try(() => names = listFiles(folder).Select(Path.GetFileName).ToArray()!, $"scan {Path.GetFileName(folder)} for legacy character data"))
            {
                unknown = true;

                continue;
            }

            if (IsCharacterFolder(Path.GetFileName(folder), names))
                return true;
        }

        return unknown ? null : false;
    }

    //the files that a legacy character folder can hold: not the files of one server, which no legacy client wrote
    private static readonly CharacterFile[] LegacyFiles = Enum.GetValues<CharacterFile>().Where(file => !SpecOf(file).PerServer).ToArray();

    private static readonly HashSet<string> LegacyFileNames = LegacyFiles.Select(file => SpecOf(file).Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     The legacy character folder, <c>{dataPath}/{characterName}</c>, or null when there is no data folder or the name
    ///     is not a bare file name. The name comes from the server, and the legacy folder is always a direct child of the
    ///     data folder, so a name that Path.Combine would follow out of the game folder does not import.
    /// </summary>
    internal static string? LegacyFolderFor(string? dataPath, string characterName)
        => !string.IsNullOrEmpty(dataPath) && FileNames.IsSafeName(characterName) ? Path.Combine(dataPath, characterName) : null;

    /// <summary>
    ///     One-time best-effort import of a character's legacy config from the old <c>{DataPath}/{characterName}</c>
    ///     location (where retail Dark Ages and older Brigid builds wrote it) into the new per-user profile directory.
    ///     A folder with no file of a character imports nothing (<see cref="IsCharacterFolder" />). Copies only files that don't already exist in the target. When each copy went through, the import writes
    ///     <see cref="LEGACY_IMPORT_DONE_FILE" />, and a later init imports nothing; an import with a failed copy runs again
    ///     at the next init. The legacy files are left in place (the source may be read-only).
    /// </summary>
    private void ImportLegacyCharacterFiles(string legacyDir)
    {
        var done = Path.Combine(PlayerDirectory, LEGACY_IMPORT_DONE_FILE);

        if (File.Exists(done) || !Directory.Exists(legacyDir) || string.Equals(legacyDir, PlayerDirectory, StringComparison.OrdinalIgnoreCase))
            return;

        //materialize the listing under a guard — enumeration itself can throw (denied listing) on the legacy dir
        var names = Array.Empty<string>();

        if (!DataDiagnostics.Try(() => names = Directory.GetFiles(legacyDir).Select(Path.GetFileName).ToArray()!, "list legacy character files"))
        {
            //the folder is there, but its files are not known: a character file that the folder can hold is not saved,
            //or a save would make it, and the import would never copy it. The next login lists the folder again
            foreach (var file in LegacyFiles)
                if (!File.Exists(Files[file].Path))
                    Files[file].RefuseSavesUntilRead(legacyDir);

            return;
        }

        if (!IsCharacterFolder(Path.GetFileName(legacyDir), names))
            return;

        var complete = true;

        //a character file takes its legacy file in any case (an unpacker can write another case), under its own name
        foreach (var file in LegacyFiles)
        {
            var name = SpecOf(file).Name;

            if (DirectoryEntries.FirstMatch(names, name, StringComparison.OrdinalIgnoreCase) is not { } legacyName)
                continue;

            //the copy failed (another program holds the legacy file): refuse the saves of the file, or a save of the
            //defaults makes it, and the import never copies the player's file. The next login tries the copy again
            if (Import(Path.Combine(legacyDir, legacyName), Files[file].Path))
                continue;

            Files[file].RefuseSavesUntilRead(Path.Combine(legacyDir, legacyName));
            complete = false;
        }

        //each other file under its own name; a second case of a character file is not copied, and a temporary file is
        //not copied, because the copy of the file beside it writes through that name
        foreach (var name in names.Where(name => !LegacyFileNames.Contains(name) && !name.EndsWith(ThroughTemp.TEMP_EXTENSION, StringComparison.OrdinalIgnoreCase)))
            complete &= Import(Path.Combine(legacyDir, name), Path.Combine(PlayerDirectory, name));

        if (complete)
            ThroughTemp.WriteText(done, string.Empty, "mark legacy import done");
    }

    //a character can have the name of a folder of the game (music, npc), and the files of the game are not the character's.
    //A folder of a character holds a character file, a portrait or a journal of that name
    private static bool IsCharacterFolder(string character, string[] names)
    {
        var portraits = PortraitNames(character);

        return names.Any(
            name => LegacyFileNames.Contains(name)
                    || portraits.Contains(name, StringComparer.OrdinalIgnoreCase)
                    || DiaryStore.IsJournalName(name, character));
    }

    //the file names of a portrait, in the order that retail reads them
    private static string[] PortraitNames(string character) => [$"{character}.jpg", character];

    /// <summary>
    ///     Copies a legacy file that the character folder does not have; false when the copy failed. The copy goes through
    ///     <see cref="ThroughTemp" />, so a copy that stops part way (a full disk) leaves no cut file that the next login
    ///     takes as imported. The move does not replace a file. A legacy file can be read-only (a copy from a disc), and a
    ///     copy keeps the attribute, so the copy clears it: a read-only temporary file that a failed move left cannot be
    ///     deleted or copied over, and a read-only character file refuses each save. Internal for the tests, which give a
    ///     copy that fails.
    /// </summary>
    internal static bool Import(string source, string target, Action<string, string>? copy = null)
    {
        if (File.Exists(target))
            return true;

        copy ??= static (from, to) =>
        {
            ClearReadOnly(to);
            File.Copy(from, to, overwrite: true);
            ClearReadOnly(to);
        };

        return ThroughTemp.Write(target, temp => copy(source, temp), ThroughTemp.MoveIfMissing, $"import {Path.GetFileName(source)}");
    }

    //clears the read-only attribute of a file that is there
    private static void ClearReadOnly(string path)
    {
        var file = new FileInfo(path);

        if (file.Exists && file.IsReadOnly)
            file.IsReadOnly = false;
    }

    //the lines of a file: none when it is missing, and null when it cannot be read
    private string[]? ReadLines(CharacterFile file) => ReadFile<string[]>(file, File.ReadAllLines, []);

    //reads a file through its GuardedFile: null when it cannot be read, and its saves are then refused until a read
    //succeeds. The read lets the saves of the file go
    private T? ReadFile<T>(CharacterFile file, Func<string, T> read, T empty) where T : class
    {
        var guarded = Files[file];
        var value = guarded.Read(read, empty);
        ReadFiles.Add(file);

        return guarded.IsUnreadable ? null : value;
    }

    //a save of a file that this open has not read, or a save with no character open, is refused: the client holds only
    //defaults
    private bool MaySave(CharacterFile file)
    {
        if (ReadFiles.Contains(file))
            return true;

        var name = Files.TryGetValue(file, out var guarded) ? guarded.FileName : file.ToString();
        DataDiagnostics.Log?.Invoke($"[data] did not save {name}: it was not read for this character yet");

        return false;
    }

    private SaveResult SaveLines(CharacterFile file, IEnumerable<string> lines) => MaySave(file) ? Files[file].SaveLines(lines) : SaveResult.Unreadable;

    private SaveResult SaveText(CharacterFile file, Action<TextWriter> write) => MaySave(file) ? Files[file].SaveText(write) : SaveResult.Unreadable;

    /// <summary>
    ///     Loads the level starts from Experience.cfg (BRIG-148), in the folder of this server. A file that is absent gives no
    ///     starts. A file that cannot be read gives null, and its save is refused until a read succeeds.
    /// </summary>
    public SavedExperience? LoadExperience() => ReadLines(CharacterFile.Experience) is { } lines ? ParseExperience(lines) : null;

    /// <summary>Saves the level starts to Experience.cfg (BRIG-148), in the folder of this server.</summary>
    public SaveResult SaveExperience(SavedExperience experience) => SaveLines(CharacterFile.Experience, FormatExperience(experience));

    /// <summary>
    ///     Reads Experience.cfg lines: <c>Level: {level} {start}</c> and <c>Ability: {level} {start}</c>. A line that does not
    ///     parse, or a key that is absent, gives null for that start.
    /// </summary>
    internal static SavedExperience ParseExperience(IReadOnlyList<string> lines)
    {
        SavedLevelStart? level = null;
        SavedLevelStart? ability = null;

        foreach (var line in lines)
        {
            var colon = line.IndexOf(':');

            if (colon < 0)
                continue;

            var parts = line[(colon + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if ((parts.Length != 2)
                || !byte.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                || !ulong.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var start))
                continue;

            switch (line[..colon].Trim())
            {
                case LEVEL_KEY:
                    level = new SavedLevelStart(number, start);

                    break;
                case ABILITY_KEY:
                    ability = new SavedLevelStart(number, start);

                    break;
            }
        }

        return new SavedExperience(level, ability);
    }

    /// <summary>Formats the level starts as Experience.cfg lines; <see cref="ParseExperience" /> reads them back.</summary>
    internal static string[] FormatExperience(SavedExperience experience)
    {
        var lines = new List<string>();

        if (experience.Level is { } level)
            lines.Add(FormattableString.Invariant($"{LEVEL_KEY}: {level.Level} {level.Start}"));

        if (experience.Ability is { } ability)
            lines.Add(FormattableString.Invariant($"{ABILITY_KEY}: {ability.Level} {ability.Start}"));

        return lines.ToArray();
    }

    /// <summary>
    ///     Loads the pinned stats of Personal View from PersonalView.cfg (BRIG-151), one name for each line. A file that is
    ///     absent gives no pins. A file that cannot be read gives null, and its save is refused until a read succeeds.
    /// </summary>
    public string[]? LoadPersonalViewPins() => ReadLines(CharacterFile.PersonalView);

    /// <summary>Saves the pinned stats of Personal View to PersonalView.cfg (BRIG-151).</summary>
    public SaveResult SavePersonalViewPins(IEnumerable<string> names) => SaveLines(CharacterFile.PersonalView, names);

    /// <summary>
    ///     Loads the lines of the hotbar from Hotbar.cfg (BRIG-146). A file that is absent gives no lines. A file that cannot
    ///     be read gives null, and its save is refused until a read succeeds.
    /// </summary>
    public string[]? LoadHotbar() => ReadLines(CharacterFile.Hotbar);

    /// <summary>Saves the lines of the hotbar to Hotbar.cfg (BRIG-146). The hotbar saves at each change, also at each wheel notch.</summary>
    public SaveResult SaveHotbar(IEnumerable<string> lines) => SaveLines(CharacterFile.Hotbar, lines);

    //the saves of Family.cfg wait for a read of Familylist.cfg (LoadFamilyList), not for the legacy import
    private bool RefusedForFamilyList(GuardedFile family)
        => family.IsUnreadable && (family.UnreadableFileName == Files[CharacterFile.FamilyList].FileName);

    /// <summary>
    ///     Loads the family list from the legacy Familylist.cfg: ten lines, the mother, the father, two sons and six brothers.
    ///     A missing file is an empty family; null is a read that failed. While Family.cfg is missing, a read that fails
    ///     refuses the saves of Family.cfg until a read of the legacy file succeeds, so an empty Family.cfg does not take its
    ///     place for good, and the notice names the legacy file.
    /// </summary>
    public FamilyList? LoadFamilyList()
    {
        var family = Files[CharacterFile.Family];

        if (ReadLines(CharacterFile.FamilyList) is not { } lines)
        {
            if (family.WasMissing && !RefusedForFamilyList(family))
                family.RefuseSavesUntilRead(Files[CharacterFile.FamilyList].FileName);

            return null;
        }

        if (RefusedForFamilyList(family))
            family.EndRefusal();

        string At(int index) => index < lines.Length ? lines[index] : string.Empty;

        return new FamilyList
        {
            Mother = At(0),
            Father = At(1),
            Son1 = At(2),
            Son2 = At(3),
            Brother1 = At(4),
            Brother2 = At(5),
            Brother3 = At(6),
            Brother4 = At(7),
            Brother5 = At(8),
            Brother6 = At(9)
        };
    }

    /// <summary>
    ///     Loads the notes of the friends from FriendNotes.cfg (BRIG-154): <c>name|date|note</c> lines. Friendlist.cfg keeps the
    ///     names, which the Options tab of the retail layouts also reads. A missing file has no notes; null is a read that
    ///     failed, so the caller does not write over the file.
    /// </summary>
    public List<SocialEntry>? LoadFriendNotes() => ReadLines(CharacterFile.FriendNotes) is { } lines ? ParseEntries(lines) : null;

    /// <summary>Saves the notes of the friends that have one to FriendNotes.cfg.</summary>
    public SaveResult SaveFriendNotes(IEnumerable<SocialEntry> friends)
        => SaveLines(CharacterFile.FriendNotes, FormatEntries(friends.Where(friend => friend.Note.Length > 0)));

    /// <summary>
    ///     Loads the ignored Aislings from Ignore.cfg (BRIG-154): <c>name|date|note</c> lines. A missing file has none; null
    ///     is a read that failed, so the caller does not write over the file.
    /// </summary>
    public List<SocialEntry>? LoadIgnored() => ReadLines(CharacterFile.Ignore) is { } lines ? ParseEntries(lines) : null;

    /// <summary>Saves the ignored Aislings to Ignore.cfg.</summary>
    public SaveResult SaveIgnored(IEnumerable<SocialEntry> ignored) => SaveLines(CharacterFile.Ignore, FormatEntries(ignored));

    /// <summary>
    ///     Loads the family from Family.cfg (BRIG-154): <c>relation|name</c> lines. Null is a read that failed, so the caller
    ///     does not write over the file. <paramref name="missing" /> is true only when the read found no file (before the
    ///     first save): the caller then takes the ten fields of the legacy Familylist.cfg once. A check that fails is not a
    ///     missing file, so a file that could not be read is never replaced by the legacy family.
    /// </summary>
    public List<FamilyMember>? LoadFamily(out bool missing)
    {
        var lines = ReadLines(CharacterFile.Family);
        var family = Files[CharacterFile.Family];

        //a missing file is missing also while a Familylist.cfg that could not be read refuses its saves, so the caller
        //reads that file again. A refusal of the legacy import (a Family.cfg that it could not copy) keeps the family
        //blocked until the next login copies the file
        missing = family.WasMissing && (!family.IsUnreadable || RefusedForFamilyList(family));

        if (missing)
            return [];

        return lines is null ? null : ParseFamily(lines);
    }

    /// <summary>Saves the family to Family.cfg: the parents and the added members; the spouse comes from the server.</summary>
    public SaveResult SaveFamily(IEnumerable<FamilyMember> members) => SaveLines(CharacterFile.Family, FormatFamily(members));

    /// <summary>
    ///     Reads <c>name|date|note</c> lines. The date is <c>yyyy-MM-dd</c> or empty; the note is the rest of the line, so it
    ///     can hold the field separator. A line with no name is skipped.
    /// </summary>
    internal static List<SocialEntry> ParseEntries(IEnumerable<string> lines)
    {
        List<SocialEntry> entries = [];

        foreach (var line in lines)
        {
            var parts = line.Split(FIELD, 3);
            var name = parts[0].Trim();

            if (name.Length == 0)
                continue;

            DateOnly? date = (parts.Length > 1) && DateOnly.TryParseExact(parts[1], SocialEntry.DATE_FORMAT, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
                ? parsed
                : null;

            entries.Add(new SocialEntry(name, parts.Length > 2 ? parts[2] : string.Empty, date));
        }

        return entries;
    }

    /// <summary>Formats entries as <c>name|date|note</c> lines; <see cref="ParseEntries" /> reads them back.</summary>
    internal static string[] FormatEntries(IEnumerable<SocialEntry> entries)
        => entries.Select(entry => $"{entry.Name}{FIELD}{entry.NoteDate?.ToString(SocialEntry.DATE_FORMAT, CultureInfo.InvariantCulture)}{FIELD}{entry.Note.ReplaceLineEndings(" ")}").ToArray();

    /// <summary>
    ///     Reads <c>relation|name</c> lines; a line with a relation that is not known, or no name, is skipped. A parent line
    ///     with no name stays: it holds the row of the first parent, so the second parent does not move up.
    /// </summary>
    internal static List<FamilyMember> ParseFamily(IEnumerable<string> lines)
    {
        List<FamilyMember> members = [];

        foreach (var line in lines)
        {
            var parts = line.Split(FIELD, 2);

            if ((parts.Length == 2) && Enum.TryParse<FamilyRelation>(parts[0], true, out var relation) && ((parts[1].Trim().Length > 0) || (relation == FamilyRelation.Parent)))
                members.Add(new FamilyMember(relation, parts[1].Trim()));
        }

        return members;
    }

    /// <summary>
    ///     Formats members as <c>relation|name</c> lines; <see cref="ParseFamily" /> reads them back. An empty name is
    ///     skipped, except an empty first parent while the second parent has a name: its line holds the row.
    /// </summary>
    internal static string[] FormatFamily(IEnumerable<FamilyMember> members)
    {
        var list = members.ToList();
        var lastNamedParent = list.FindLastIndex(member => (member.Relation == FamilyRelation.Parent) && (member.Name.Length > 0));

        return list.Where((member, index) => (member.Name.Length > 0) || ((member.Relation == FamilyRelation.Parent) && (index < lastNamedParent)))
                   .Select(member => $"{member.Relation}{FIELD}{member.Name}")
                   .ToArray();
    }

    /// <summary>
    ///     Loads friend names from Friendlist.cfg: the first 20 lines that have a name, each trimmed, so that a name matches
    ///     its note. A missing file has no friends; null is a read that failed, so the caller does not write over the file.
    /// </summary>
    public List<string>? LoadFriendList() => ReadLines(CharacterFile.FriendList) is { } lines ? ParseFriendList(lines) : null;

    /// <summary>The first 20 names of Friendlist.cfg lines, each trimmed; a line with no name is skipped.</summary>
    internal static List<string> ParseFriendList(IEnumerable<string> lines)
        => lines.Select(line => line.Trim())
                .Where(line => line.Length > 0)
                .Take(20)
                .ToList();

    /// <summary>Saves the first 20 friend names to Friendlist.cfg.</summary>
    public SaveResult SaveFriendList(IEnumerable<string> names) => SaveLines(CharacterFile.FriendList, names.Take(20));

    /// <summary>
    ///     Loads macro text from Macro.cfg: the <see cref="MACRO_COUNT" /> macro slots. A missing file has empty macros; null
    ///     is a read that failed, and <see cref="SaveMacros" /> then refuses to write over the file.
    /// </summary>
    public string[]? LoadMacros() => ReadLines(CharacterFile.Macros) is { } lines ? ParseMacros(lines) : null;

    /// <summary>
    ///     The macro slots, one for each key of the number row: 1 to 9, 0, - and =. The retail client has the first ten, and
    ///     reads no line after them (BRIG-231).
    /// </summary>
    public const int MACRO_COUNT = 12;

    //the names of the lines, in the order of the slots; retail wrote the first ten
    private const string MACRO_KEYS = "1234567890-=";

    /// <summary>
    ///     Parses Macro.cfg lines into the macro slots. A slot with no line is empty, never null: a new character has no
    ///     Macro.cfg, and the Options macro boxes take these values as their text.
    /// </summary>
    internal static string[] ParseMacros(IReadOnlyList<string> lines)
    {
        var macros = new string[MACRO_COUNT];
        Array.Fill(macros, string.Empty);

        for (var i = 0; i < Math.Min(lines.Count, MACRO_COUNT); i++)
        {
            var line = lines[i];

            //strip 'macron: ' prefix if present
            var colonIndex = line.IndexOf(':');

            if (colonIndex >= 0)
                line = line[(colonIndex + 1)..]
                    .Trim();

            //strip surrounding double quotes
            if (line is ['"', _, ..] && (line[^1] == '"'))
                line = line[1..^1];

            macros[i] = line;
        }

        return macros;
    }

    /// <summary>Saves macro text to Macro.cfg. A save before a read of the file is refused.</summary>
    public SaveResult SaveMacros(string[] macros) => SaveLines(CharacterFile.Macros, FormatMacros(macros));

    /// <summary>Formats the macro slots as Macro.cfg lines; <see cref="ParseMacros" /> reads them back.</summary>
    internal static string[] FormatMacros(string[] macros)
    {
        var lines = new string[MACRO_COUNT];

        for (var i = 0; i < MACRO_COUNT; i++)
        {
            var value = i < macros.Length ? macros[i] : string.Empty;
            lines[i] = $"Macro{MACRO_KEYS[i]}: \"{value}\"";
        }

        return lines;
    }

    /// <summary>
    ///     The skill chants of SkillBook.cfg: none when the file is absent, and null when it cannot be read or its saves are
    ///     refused (a legacy file that the import could not copy). A caller does not save over a file that it could not read
    ///     (BRIG-187).
    /// </summary>
    public List<SkillChantEntry>? LoadSkillChants() => ReadLines(CharacterFile.SkillChants) is { } lines ? ParseSkillChants(lines) : null;

    /// <summary>The spell chants of SpellBook.cfg, as <see cref="LoadSkillChants" />.</summary>
    public List<SpellChantEntry>? LoadSpellChants() => ReadLines(CharacterFile.SpellChants) is { } lines ? ParseSpellChants(lines) : null;

    /// <summary>
    ///     The skill chant entries of the lines of SkillBook.cfg: a header, then pairs of (skill name, "Skill:" + chant).
    /// </summary>
    private static List<SkillChantEntry> ParseSkillChants(string[] lines)
    {
        var entries = new List<SkillChantEntry>();

        //skip first line (header), then read pairs
        for (var i = 1; i < (lines.Length - 1); i += 2)
        {
            var name = lines[i]
                .TrimEnd('\r');

            var chantLine = lines[i + 1]
                .TrimEnd('\r');

            //strip "skill:" prefix
            if (chantLine.StartsWith("Skill:", StringComparison.Ordinal))
                chantLine = chantLine[6..];

            //trim leading space after colon if present
            if (chantLine.StartsWith(' '))
                chantLine = chantLine[1..];

            entries.Add(
                new SkillChantEntry
                {
                    Name = name,
                    Chant = chantLine
                });
        }

        return entries;
    }

    /// <summary>
    ///     The spell chant entries of the lines of SpellBook.cfg: a header, then groups of (spell name, 10 "SpellN:" chant
    ///     lines).
    /// </summary>
    private static List<SpellChantEntry> ParseSpellChants(string[] lines)
    {
        var entries = new List<SpellChantEntry>();

        //skip first line (header), then read groups of 11 (name + 10 chant lines)
        var i = 1;

        while (i < lines.Length)
        {
            var name = lines[i]
                .TrimEnd('\r');
            i++;

            if (string.IsNullOrEmpty(name))
                break;

            var entry = new SpellChantEntry
            {
                Name = name
            };

            for (var j = 0; (j < 10) && (i < lines.Length); j++, i++)
            {
                var chantLine = lines[i]
                    .TrimEnd('\r');

                //strip "spelln:" prefix
                var colonIndex = chantLine.IndexOf(':');

                if (colonIndex >= 0)
                    chantLine = chantLine[(colonIndex + 1)..];

                if (chantLine.StartsWith(' '))
                    chantLine = chantLine[1..];

                entry.Chants[j] = chantLine;
            }

            entries.Add(entry);
        }

        return entries;
    }

    //a chant file: its header, then its lines, LF-delimited
    private SaveResult SaveChantFile(CharacterFile file, string header, IEnumerable<string> lines)
        => SaveText(
            file,
            writer =>
            {
                writer.NewLine = "\n";
                writer.WriteLine(header);

                foreach (var line in lines)
                    writer.WriteLine(line);
            });

    /// <summary>Saves the skill chant entries to SkillBook.cfg.</summary>
    public SaveResult SaveSkillChants(List<SkillChantEntry> entries)
        => SaveChantFile(CharacterFile.SkillChants, "SkillbookUsed", entries.SelectMany(entry => new[] { entry.Name, $"Skill:{entry.Chant}" }));

    /// <summary>Saves the spell chant entries to SpellBook.cfg.</summary>
    public SaveResult SaveSpellChants(List<SpellChantEntry> entries)
        => SaveChantFile(
            CharacterFile.SpellChants,
            "SpellbookUsed",
            entries.SelectMany(entry => (string[])[entry.Name, .. Enumerable.Range(0, 10).Select(i => $"Spell{i}:{entry.Chants[i]}")]));

    /// <summary>Loads the player's own profile text from profile.txt: an empty text when it is missing, and null when it cannot be read.</summary>
    public string? LoadProfileText() => IsInitialized ? ReadFile<string>(CharacterFile.ProfileText, File.ReadAllText, string.Empty) : null;

    /// <summary>Saves the player's own profile text to profile.txt.</summary>
    public SaveResult SaveProfileText(string text) => SaveText(CharacterFile.ProfileText, writer => writer.Write(text));

    /// <summary>
    ///     Loads the player's own portrait, <c>{name}.jpg</c> or a file named <c>{name}</c>, from the character folder, as
    ///     retail does (BRIG-106). Gives no bytes when there is no portrait. Returns false when a portrait file exists but
    ///     cannot be read, so that the caller keeps the portrait it has. The name comes from the server, so
    ///     <see cref="TryGetFilePath" /> refuses a name that leaves the character folder.
    /// </summary>
    public bool TryLoadPortrait(string name, out byte[] portrait)
    {
        portrait = [];

        if (string.IsNullOrEmpty(name))
            return true;

        foreach (var fileName in PortraitNames(name))
        {
            if (!TryGetFilePath(fileName, out var path))
                continue;

            //the read opens the file: File.Exists is also false when the check fails, and the portrait was then cleared
            var file = new GuardedFile(path, "portrait");
            var bytes = file.Read(File.ReadAllBytes, (byte[]?)null);

            if (file.IsUnreadable)
                return false;

            if (bytes is not null)
            {
                portrait = bytes;

                return true;
            }
        }

        return true;
    }
}
