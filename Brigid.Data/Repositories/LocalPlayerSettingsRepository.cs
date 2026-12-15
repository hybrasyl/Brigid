#region
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Brigid.Data.Models;
#endregion

namespace Brigid.Data.Repositories;

/// <summary>
///     Manages per-character config files (macros, chants, friends, family) stored per-server, per-character under
///     <c>{AppPaths.ProfilesDir}/{serverKey}/{characterName}</c> — a writable per-user location, keyed by server so the
///     same character name on different servers no longer shares one folder. Legacy config from the old in-game-folder
///     location is imported once on init.
/// </summary>
public sealed class LocalPlayerSettingsRepository
{
    private const string EXPERIENCE_FILE = "Experience.cfg";
    private const string LEVEL_KEY = "Level";
    private const string ABILITY_KEY = "Ability";
    private const string FAMILY_LIST_FILE = "Familylist.cfg";

    /// <summary>
    ///     The file in the character folder that says the legacy import is done: a later import copies nothing, so a file
    ///     that the player deleted (a journal) does not come back.
    /// </summary>
    internal const string LEGACY_IMPORT_DONE_FILE = "legacy-import.done";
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
    private string PlayerDirectory { get; set; } = null!;

    //the folder of this character's files that belong to one server: the hotbar, the level starts and the pins. The
    //character folder has one key for every Hybrasyl host (ServerProfileKey), so QA and production share it
    private string ServerDirectory { get; set; } = null!;

    public string ExperiencePath => Path.Combine(ServerDirectory, EXPERIENCE_FILE);
    public string FamilyListPath => Path.Combine(PlayerDirectory, FAMILY_LIST_FILE);
    public string FriendListPath => Path.Combine(PlayerDirectory, FRIEND_LIST_FILE);
    public string FriendNotesPath => Path.Combine(PlayerDirectory, FRIEND_NOTES_FILE);
    public string IgnorePath => Path.Combine(PlayerDirectory, IGNORE_FILE);
    public string FamilyPath => Path.Combine(PlayerDirectory, FAMILY_FILE);
    public string HotbarPath => Path.Combine(ServerDirectory, HOTBAR_FILE);

    // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
    public bool IsInitialized => PlayerDirectory is not null;
    public string MacroPath => Path.Combine(PlayerDirectory, MACRO_FILE);
    public string PersonalViewPath => Path.Combine(ServerDirectory, PERSONAL_VIEW_FILE);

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
    public string SkillBookPath => Path.Combine(PlayerDirectory, SKILL_BOOK_FILE);
    public string SpellBookPath => Path.Combine(PlayerDirectory, SPELL_BOOK_FILE);

    /// <summary>
    ///     Initializes the repository for a specific character on a specific server. Character config lives under
    ///     <c>{AppPaths.ProfilesDir}/{serverKey}/{characterName}</c> (writable per-user location, keyed by server so the
    ///     same name on different servers doesn't collide). Creates the directory, imports any legacy config from the old
    ///     in-game-folder location on first use, and ensures the default files exist. The files that belong to one server
    ///     go in a folder of the character folder named after <paramref name="server" /> (the host and the server name).
    /// </summary>
    public void Initialize(string characterName, string serverKey, string server, bool importLegacy)
    {
        //the character name is server-supplied — sanitize it before it becomes a path segment so a hostile/odd name
        //can't escape the profiles root. The legacy import still reads the raw-named legacy folder as its source.
        PlayerDirectory = AppPaths.ProfileDir(serverKey, FileNames.ToSafeName(characterName));
        MacrosRead = false;
        ServerDirectory = Path.Combine(PlayerDirectory, FileNames.ToSafeName(server));
        DataDiagnostics.Try(() => Directory.CreateDirectory(ServerDirectory), "create profile dir");

        //only pull in the old in-game-folder config if the user opted into the one-time import. No empty default file is
        //made (a missing file reads as empty), so a legacy file that did not copy is tried again at the next import
        if (importLegacy)
            ImportLegacyCharacterFiles(characterName);
    }

    /// <summary>
    ///     Uses <paramref name="folder" /> as the character folder and its folder for <paramref name="server" />, with no
    ///     import and no default files.
    /// </summary>
    internal void UseFolderForTests(string folder, string server = "test.example Test")
    {
        PlayerDirectory = folder;
        MacrosRead = false;
        ServerDirectory = Path.Combine(folder, FileNames.ToSafeName(server));
        Directory.CreateDirectory(ServerDirectory);
    }

    /// <summary>
    ///     True when the old in-game-folder location holds per-character config worth importing — a subdirectory of
    ///     <c>DataPath</c> containing at least one recognizable config file. Drives the one-time import offer.
    /// </summary>
    public bool HasLegacyCharacterData()
    {
        if (string.IsNullOrEmpty(DataContext.DataPath) || !Directory.Exists(DataContext.DataPath))
            return false;

        string[] probe = [FAMILY_LIST_FILE, FRIEND_LIST_FILE, MACRO_FILE, SKILL_BOOK_FILE, SPELL_BOOK_FILE];
        var found = false;

        DataDiagnostics.Try(
            () =>
            {
                foreach (var dir in Directory.EnumerateDirectories(DataContext.DataPath))
                    if (probe.Any(f => File.Exists(Path.Combine(dir, f))))
                    {
                        found = true;

                        break;
                    }
            }, "scan legacy character data");

        return found;
    }

    /// <summary>
    ///     One-time best-effort import of a character's legacy config from the old <c>{DataPath}/{characterName}</c>
    ///     location (where retail Dark Ages and older Brigid builds wrote it) into the new per-user profile directory.
    ///     Copies only files that don't already exist in the target. When each file is in the target, the import writes
    ///     <see cref="LEGACY_IMPORT_DONE_FILE" />, and a later init imports nothing; an import with a failed copy runs again
    ///     at the next init. The legacy files are left in place (the source may be read-only).
    /// </summary>
    private void ImportLegacyCharacterFiles(string characterName)
    {
        if (string.IsNullOrEmpty(DataContext.DataPath))
            return;

        //characterName is server-supplied. The legacy folder is always a single direct child of DataPath, so a name
        //that is not a bare file name does not import: Path.Combine would follow it out of the game folder
        if (!FileNames.IsSafeName(characterName))
            return;

        ImportLegacyFiles(Path.Combine(DataContext.DataPath, characterName), PlayerDirectory);
    }

    /// <summary>
    ///     Copies each file of <paramref name="legacyDir" /> that <paramref name="playerDir" /> does not have, then writes
    ///     <see cref="LEGACY_IMPORT_DONE_FILE" /> when each copy went through. With that file, it copies nothing.
    /// </summary>
    internal static void ImportLegacyFiles(string legacyDir, string playerDir)
    {
        var done = Path.Combine(playerDir, LEGACY_IMPORT_DONE_FILE);

        if (File.Exists(done) || !Directory.Exists(legacyDir) || string.Equals(legacyDir, playerDir, StringComparison.OrdinalIgnoreCase))
            return;

        //materialize the listing under a guard — enumeration itself can throw (denied listing) on the legacy dir
        var sources = Array.Empty<string>();
        var complete = DataDiagnostics.Try(() => sources = Directory.GetFiles(legacyDir), "list legacy character files");

        foreach (var source in sources)
        {
            var target = Path.Combine(playerDir, Path.GetFileName(source));

            if (!File.Exists(target))
                complete &= DataDiagnostics.Try(() => File.Copy(source, target), $"import {Path.GetFileName(source)}");
        }

        if (complete)
            DataDiagnostics.Try(() => File.WriteAllText(done, string.Empty), "mark legacy import done");
    }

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
    ///     Loads the level starts from Experience.cfg (BRIG-148), in the folder of this server. A file that is absent gives no
    ///     starts. A file that cannot be read gives null, and the failure is logged: the caller must not write over it.
    /// </summary>
    public SavedExperience? LoadExperience()
        => ReadLinesOrNull(ExperiencePath, "LoadExperience") is { } lines ? ParseExperience(lines) : null;

    /// <summary>Saves the level starts to Experience.cfg (BRIG-148), in the folder of this server.</summary>
    public void SaveExperience(SavedExperience experience)
        => WriteLinesThroughTemp(ExperiencePath, FormatExperience(experience), "SaveExperience");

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
    ///     absent gives no pins. A file that cannot be read gives null, and the failure is logged: the caller must not
    ///     write over it.
    /// </summary>
    public string[]? LoadPersonalViewPins() => ReadLinesOrNull(PersonalViewPath, "LoadPersonalViewPins");

    /// <summary>Saves the pinned stats of Personal View to PersonalView.cfg (BRIG-151). Returns false on a failure.</summary>
    public bool SavePersonalViewPins(IEnumerable<string> names)
        => WriteLinesThroughTemp(PersonalViewPath, names, "SavePersonalViewPins");

    /// <summary>
    ///     Loads the lines of the hotbar from Hotbar.cfg (BRIG-146). A file that is absent gives no lines. A file that cannot
    ///     be read gives null, and the failure is logged: the caller must not write over it.
    /// </summary>
    public string[]? LoadHotbar() => ReadLinesOrNull(HotbarPath, "LoadHotbar");

    /// <summary>Saves the lines of the hotbar to Hotbar.cfg (BRIG-146). Returns false on a failure.</summary>
    public bool SaveHotbar(IEnumerable<string> lines) => WriteLinesThroughTemp(HotbarPath, lines, "SaveHotbar");

    //the lines of a file: none when the file is absent, and null when it cannot be read (the failure is logged).
    //File.Exists is also false when the check fails, so the read decides what is absent
    internal static string[]? ReadLinesOrNull(string path, string what) => ReadLinesOrNull(path, what, out _);

    //as above; missing is true only when the read found no file
    private static string[]? ReadLinesOrNull(string path, string what, out bool missing)
    {
        missing = false;

        try
        {
            return File.ReadAllLines(path);
        } catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            missing = true;

            return [];
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            DataDiagnostics.Log?.Invoke($"[data] IO failed ({what}): {ex.GetType().Name}: {ex.Message}");

            return null;
        }
    }

    /// <summary>The suffix of the file that a save writes before it replaces the file.</summary>
    internal const string TEMP_SUFFIX = ".tmp";

    //UTF-8 with no byte order mark. A lone half of a surrogate pair (half an emoji) is written as U+FFFD: the default
    //encoder of File.WriteAllText throws on it, which no caller catches
    internal static readonly Encoding FileText = new UTF8Encoding(false);

    //the hotbar saves at each change, also at each wheel notch: the lines go to a file beside the target, which then
    //replaces it, so a crash or a write that fails part way keeps the old file. Returns false on a failure
    internal static bool WriteLinesThroughTemp(string path, IEnumerable<string> lines, string what)
        => WriteThroughTemp(path, temp => File.WriteAllLines(temp, lines, FileText), what);

    //as above, for a text that is one file (a Diary note, BRIG-155)
    internal static bool WriteTextThroughTemp(string path, string text, string what)
        => WriteThroughTemp(path, temp => File.WriteAllText(temp, text, FileText), what);

    private static bool WriteThroughTemp(string path, Action<string> write, string what)
    {
        var temp = path + TEMP_SUFFIX;

        if (DataDiagnostics.Try(
                () =>
                {
                    write(temp);
                    File.Move(temp, path, overwrite: true);
                }, what))
            return true;

        DataDiagnostics.Try(() => File.Delete(temp), $"{what} (delete {Path.GetFileName(temp)})");

        return false;
    }

    /// <summary>
    ///     Loads the family list from the legacy Familylist.cfg: ten lines, the mother, the father, two sons and six brothers.
    ///     A missing file is an empty family; null is a read that failed, so the caller does not write over the family.
    /// </summary>
    public FamilyList? LoadFamilyList()
    {
        if (ReadLinesOrNull(FamilyListPath, "LoadFamilyList") is not { } lines)
            return null;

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
    ///     names, which the Options tab of the classic HUDs also reads. A missing file has no notes; null is a read that
    ///     failed, so the caller does not write over the file.
    /// </summary>
    public List<SocialEntry>? LoadFriendNotes() => ReadLinesOrNull(FriendNotesPath, "LoadFriendNotes") is { } lines ? ParseEntries(lines) : null;

    /// <summary>Saves the notes of the friends that have one to FriendNotes.cfg.</summary>
    public bool SaveFriendNotes(IEnumerable<SocialEntry> friends)
        => WriteLinesThroughTemp(FriendNotesPath, FormatEntries(friends.Where(friend => friend.Note.Length > 0)), "SaveFriendNotes");

    /// <summary>
    ///     Loads the ignored Aislings from Ignore.cfg (BRIG-154): <c>name|date|note</c> lines. A missing file has none; null
    ///     is a read that failed, so the caller does not write over the file.
    /// </summary>
    public List<SocialEntry>? LoadIgnored() => ReadLinesOrNull(IgnorePath, "LoadIgnored") is { } lines ? ParseEntries(lines) : null;

    /// <summary>Saves the ignored Aislings to Ignore.cfg.</summary>
    public bool SaveIgnored(IEnumerable<SocialEntry> ignored) => WriteLinesThroughTemp(IgnorePath, FormatEntries(ignored), "SaveIgnored");

    /// <summary>
    ///     Loads the family from Family.cfg (BRIG-154): <c>relation|name</c> lines. Null is a read that failed, so the caller
    ///     does not write over the file. <paramref name="missing" /> is true only when the read found no file (before the
    ///     first save): the caller then takes the ten fields of the legacy Familylist.cfg once. A check that fails is not a
    ///     missing file, so a file that could not be read is never replaced by the legacy family.
    /// </summary>
    public List<FamilyMember>? LoadFamily(out bool missing)
        => ReadLinesOrNull(FamilyPath, "LoadFamily", out missing) is { } lines ? ParseFamily(lines) : null;

    /// <summary>Saves the family to Family.cfg: the parents and the added members; the spouse comes from the server.</summary>
    public bool SaveFamily(IEnumerable<FamilyMember> members) => WriteLinesThroughTemp(FamilyPath, FormatFamily(members), "SaveFamily");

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

            DateOnly? date = (parts.Length > 1) && DateOnly.TryParseExact(parts[1], SocialEntry.DATE_FORMAT, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsed)
                ? parsed
                : null;

            entries.Add(new SocialEntry(name, parts.Length > 2 ? parts[2] : string.Empty, date));
        }

        return entries;
    }

    /// <summary>Formats entries as <c>name|date|note</c> lines; <see cref="ParseEntries" /> reads them back.</summary>
    internal static string[] FormatEntries(IEnumerable<SocialEntry> entries)
        => entries.Select(entry => $"{entry.Name}{FIELD}{entry.NoteDate?.ToString(SocialEntry.DATE_FORMAT, System.Globalization.CultureInfo.InvariantCulture)}{FIELD}{entry.Note.ReplaceLineEndings(" ")}").ToArray();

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
    public List<string>? LoadFriendList()
        => ReadLinesOrNull(FriendListPath, "LoadFriendList") is { } lines ? ParseFriendList(lines) : null;

    /// <summary>The first 20 names of Friendlist.cfg lines, each trimmed; a line with no name is skipped.</summary>
    internal static List<string> ParseFriendList(IEnumerable<string> lines)
        => lines.Select(line => line.Trim())
                .Where(line => line.Length > 0)
                .Take(20)
                .ToList();

    /// <summary>
    ///     Loads macro text from Macro.cfg: the 10 macro slots. A missing file has empty macros; null is a read that failed,
    ///     and <see cref="SaveMacros" /> then refuses to write over the file.
    /// </summary>
    public string[]? LoadMacros()
    {
        var macros = ReadLinesOrNull(MacroPath, "LoadMacros") is { } lines ? ParseMacros(lines) : null;
        MacrosRead = macros is not null;

        return macros;
    }

    //true once the last read of Macro.cfg for this character succeeded: before the load, or after a read that failed, the
    //macro boxes are empty, and a save would write empty macros over the player's file
    private bool MacrosRead;

    /// <summary>
    ///     The end of a session: the next login reads its files again before a save. Until then the folder is still the last
    ///     character's, and the empty macro boxes of the new session must not save over its Macro.cfg.
    /// </summary>
    public void CloseCharacter() => MacrosRead = false;

    /// <summary>
    ///     Parses Macro.cfg lines into the 10 macro slots. A slot with no line is empty, never null: a new character has no
    ///     Macro.cfg, and the Options macro boxes take these values as their text.
    /// </summary>
    internal static string[] ParseMacros(IReadOnlyList<string> lines)
    {
        var macros = new string[10];
        Array.Fill(macros, string.Empty);

        for (var i = 0; i < Math.Min(lines.Count, 10); i++)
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

    /// <summary>
    ///     The skill chants of SkillBook.cfg: none when the file is absent, and null when it cannot be read (the failure is
    ///     logged). A caller does not save over a file that it could not read (BRIG-187).
    /// </summary>
    public List<SkillChantEntry>? LoadSkillChants()
        => ReadLinesOrNull(SkillBookPath, "LoadSkillChants") is { } lines ? ParseSkillChants(lines) : null;

    /// <summary>The spell chants of SpellBook.cfg, as <see cref="LoadSkillChants" />.</summary>
    public List<SpellChantEntry>? LoadSpellChants()
        => ReadLinesOrNull(SpellBookPath, "LoadSpellChants") is { } lines ? ParseSpellChants(lines) : null;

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

    //a chant file: its header, then its lines, LF-delimited. It goes through a temporary file, so a write that fails part
    //way keeps the old file. Returns false on a failure
    private static bool SaveChantFile(string path, string header, IEnumerable<string> lines, string what)
        => WriteThroughTemp(
            path,
            temp =>
            {
                using var writer = new StreamWriter(temp, false, Encoding.UTF8);
                writer.NewLine = "\n";
                writer.WriteLine(header);

                foreach (var line in lines)
                    writer.WriteLine(line);
            },
            what);

    /// <summary>
    ///     Saves the family list to Familylist.cfg.
    /// </summary>
    public void SaveFamilyList(FamilyList family)
    {
        var lines = new[]
        {
            family.Mother,
            family.Father,
            family.Son1,
            family.Son2,
            family.Brother1,
            family.Brother2,
            family.Brother3,
            family.Brother4,
            family.Brother5,
            family.Brother6
        };

        WriteLinesThroughTemp(FamilyListPath, lines, "SaveFamilyList");
    }

    /// <summary>Saves the first 20 friend names to Friendlist.cfg. Returns false on a failure; the old file then stays.</summary>
    public bool SaveFriendList(IEnumerable<string> names) => WriteLinesThroughTemp(FriendListPath, names.Take(20), "SaveFriendList");

    /// <summary>
    ///     Saves macro text to Macro.cfg. Returns false on a failure, and before a read of the file succeeded; the old file
    ///     then stays.
    /// </summary>
    public bool SaveMacros(string[] macros) => MacrosRead && WriteLinesThroughTemp(MacroPath, FormatMacros(macros), "SaveMacros");

    /// <summary>Formats the 10 macro slots as Macro.cfg lines; <see cref="ParseMacros" /> reads them back.</summary>
    internal static string[] FormatMacros(string[] macros)
    {
        var lines = new string[10];

        for (var i = 0; i < 10; i++)
        {
            var label = i < 9 ? $"Macro{i + 1}" : "Macro0";
            var value = i < macros.Length ? macros[i] : string.Empty;
            lines[i] = $"{label}: \"{value}\"";
        }

        return lines;
    }

    /// <summary>Saves the skill chant entries to SkillBook.cfg. Returns false when the save did not go through.</summary>
    public bool SaveSkillChants(List<SkillChantEntry> entries)
        => SaveChantFile(SkillBookPath, "SkillbookUsed", entries.SelectMany(entry => new[] { entry.Name, $"Skill:{entry.Chant}" }), "SaveSkillChants");

    /// <summary>Saves the spell chant entries to SpellBook.cfg. Returns false when the save did not go through.</summary>
    public bool SaveSpellChants(List<SpellChantEntry> entries)
        => SaveChantFile(
            SpellBookPath,
            "SpellbookUsed",
            entries.SelectMany(entry => (string[])[entry.Name, .. Enumerable.Range(0, 10).Select(i => $"Spell{i}:{entry.Chants[i]}")]),
            "SaveSpellChants");
}