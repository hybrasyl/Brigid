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
    FriendList,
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
///     denied, loads as empty, and its save is refused until a read of it succeeds, so that empty data never replaces
///     good data (BRIG-177). The client does not support a hand edit of these files while it runs.
/// </remarks>
public sealed class LocalPlayerSettingsRepository
{
    private const string EXPERIENCE_FILE = "Experience.cfg";
    private const string LEVEL_KEY = "Level";
    private const string ABILITY_KEY = "Ability";
    private const string FAMILY_LIST_FILE = "Familylist.cfg";
    private const string FRIEND_LIST_FILE = "Friendlist.cfg";
    private const string HOTBAR_FILE = "Hotbar.cfg";
    private const string MACRO_FILE = "Macro.cfg";
    private const string PERSONAL_VIEW_FILE = "PersonalView.cfg";
    private const string SKILL_BOOK_FILE = "SkillBook.cfg";
    private const string SPELL_BOOK_FILE = "SpellBook.cfg";
    private const string PROFILE_TEXT_FILE = "profile.txt";
    private string PlayerDirectory { get; set; } = null!;

    //the files of this character, made again at each open, so that a new character or session reads each file again
    private readonly Dictionary<CharacterFile, GuardedFile> Files = [];

    //the folder of this character's files that belong to one server: the hotbar, the level starts and the pins. The
    //character folder has one key for every Hybrasyl host (ServerProfileKey), so QA and production share it
    private string ServerDirectory { get; set; } = null!;

    public string ExperiencePath => Files[CharacterFile.Experience].Path;
    public string HotbarPath => Files[CharacterFile.Hotbar].Path;

    // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
    public bool IsInitialized => PlayerDirectory is not null;
    public string PersonalViewPath => Files[CharacterFile.PersonalView].Path;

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

    //an empty file in place of a legacy file that could not be copied would count as imported; only that refusal can
    //mark a file unreadable before its first read
    private void EnsureFileExists(CharacterFile file)
    {
        if (Files[file].IsUnreadable)
            return;

        var path = Files[file].Path;

        if (!File.Exists(path))
            DataDiagnostics.Try(() => File.Create(path).Dispose(), $"create {Files[file].FileName}");
    }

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
        Open(AppPaths.ProfileDir(serverKey, FileNames.ToSafeName(characterName)), server);

        //only pull in the old in-game-folder config if the user opted into the one-time import
        ImportAndMakeDefaultFiles(importLegacy ? LegacyFolderFor(DataContext.DataPath, characterName) : null);
    }

    private void ImportAndMakeDefaultFiles(string? legacyDir)
    {
        if (legacyDir is not null)
            ImportLegacyCharacterFiles(legacyDir);

        EnsureFileExists(CharacterFile.FamilyList);
        EnsureFileExists(CharacterFile.FriendList);
        EnsureFileExists(CharacterFile.Macros);
    }

    //a new character or session reads every file again, so a file that could not be read gets another try. The files
    //that belong to one server go in a folder of the character folder named after the server (the host and its name)
    private void Open(string directory, string server)
    {
        PlayerDirectory = directory;
        ServerDirectory = Path.Combine(directory, FileNames.ToSafeName(server));
        Files.Clear();

        foreach (var file in Enum.GetValues<CharacterFile>())
        {
            var (name, description, perServer) = SpecOf(file);
            Files[file] = new GuardedFile(Path.Combine(perServer ? ServerDirectory : directory, name), description);
        }

        DataDiagnostics.Try(() => Directory.CreateDirectory(ServerDirectory), "create profile dir");
    }

    //the file name, what the file holds in the words of the player, and whether it goes in the server folder
    private static (string Name, string Description, bool PerServer) SpecOf(CharacterFile file)
        => file switch
        {
            CharacterFile.FamilyList   => (FAMILY_LIST_FILE, "family list", false),
            CharacterFile.FriendList   => (FRIEND_LIST_FILE, "friend list", false),
            CharacterFile.Macros       => (MACRO_FILE, "macros", false),
            CharacterFile.SkillChants  => (SKILL_BOOK_FILE, "skill chants", false),
            CharacterFile.SpellChants  => (SPELL_BOOK_FILE, "spell chants", false),
            CharacterFile.ProfileText  => (PROFILE_TEXT_FILE, "profile text", false),
            CharacterFile.Hotbar       => (HOTBAR_FILE, "hotbar", true),
            CharacterFile.PersonalView => (PERSONAL_VIEW_FILE, "pinned stats", true),
            CharacterFile.Experience   => (EXPERIENCE_FILE, "level starts", true),
            _                          => throw new ArgumentOutOfRangeException(nameof(file), file, null)
        };

    /// <summary>
    ///     Uses <paramref name="folder" /> as the character folder and its folder for <paramref name="server" />, with no
    ///     import and no default files.
    /// </summary>
    internal void UseFolderForTests(string folder, string server = "test.example Test") => Open(folder, server);

    /// <summary>Opens <paramref name="folder" /> as <see cref="Initialize" /> does, with the import from <paramref name="legacyDir" />.</summary>
    internal void OpenWithImportForTests(string folder, string legacyDir)
    {
        Open(folder, "test.example Test");
        ImportAndMakeDefaultFiles(legacyDir);
    }

    /// <summary>
    ///     True when the old in-game-folder location holds per-character config worth importing — a subdirectory of
    ///     <c>DataPath</c> containing at least one recognizable config file. Drives the one-time import offer. Null when
    ///     the scan found none but could not read a folder (a denied <c>lost+found</c>), so the answer is not known.
    /// </summary>
    public bool? HasLegacyCharacterData() => HasLegacyCharacterData(DataContext.DataPath);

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
            var names = Array.Empty<string?>();

            if (!DataDiagnostics.Try(() => names = listFiles(folder).Select(Path.GetFileName).ToArray(), $"scan {Path.GetFileName(folder)} for legacy character data"))
            {
                unknown = true;

                continue;
            }

            if (names.Any(name => name is not null && LegacyProbeFiles.Contains(name)))
                return true;
        }

        return unknown ? null : false;
    }

    //the character files whose presence in a folder of the game folder makes it legacy character data, in any case
    private static readonly HashSet<string> LegacyProbeFiles = new(
        [FAMILY_LIST_FILE, FRIEND_LIST_FILE, MACRO_FILE, SKILL_BOOK_FILE, SPELL_BOOK_FILE],
        StringComparer.OrdinalIgnoreCase);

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
    ///     Copies only files that don't already exist in the target, so it runs harmlessly on every init and does nothing
    ///     once migrated. The legacy files are left in place (the source may be read-only).
    /// </summary>
    private void ImportLegacyCharacterFiles(string legacyDir)
    {
        if (!Directory.Exists(legacyDir) || string.Equals(legacyDir, PlayerDirectory, StringComparison.OrdinalIgnoreCase))
            return;

        //materialize the listing under a guard — enumeration itself can throw (denied listing) on the legacy dir
        var names = Array.Empty<string>();

        if (!DataDiagnostics.Try(() => names = Directory.GetFiles(legacyDir).Select(Path.GetFileName).ToArray()!, "list legacy character files"))
        {
            //the folder is there, but its files are not known: a character file that the folder can hold is not made,
            //or the import would never copy it. The next login lists the folder again
            foreach (var file in Enum.GetValues<CharacterFile>())
                if (!SpecOf(file).PerServer && !File.Exists(Files[file].Path))
                    Files[file].RefuseSavesUntilRead(legacyDir);

            return;
        }

        var characterNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        //a character file takes its legacy file in any case (an unpacker can write another case), under its own name
        foreach (var file in Enum.GetValues<CharacterFile>())
        {
            var (name, _, perServer) = SpecOf(file);

            if (perServer)
                continue;

            characterNames.Add(name);

            if (DirectoryEntries.FirstMatch(names, name, StringComparison.OrdinalIgnoreCase) is not { } legacyName)
                continue;

            //the copy failed (another program holds the legacy file): refuse the saves of the file, or a save of the
            //defaults makes it, and the import never copies the player's file. The next login tries the copy again
            if (!Import(Path.Combine(legacyDir, legacyName), Files[file].Path))
                Files[file].RefuseSavesUntilRead(Path.Combine(legacyDir, legacyName));
        }

        //each other file under its own name; a second case of a character file is not copied, and a temporary file is
        //not copied, because the copy of the file beside it writes through that name
        foreach (var name in names.Where(name => !characterNames.Contains(name) && !name.EndsWith(GuardedFile.TEMP_SUFFIX, StringComparison.OrdinalIgnoreCase)))
            Import(Path.Combine(legacyDir, name), Path.Combine(PlayerDirectory, name));
    }

    /// <summary>
    ///     Copies a legacy file that the character folder does not have; false when the copy failed. The copy goes through
    ///     <see cref="GuardedFile.WriteThroughTemp" />, so a copy that stops part way (a full disk) leaves no cut file that the
    ///     next login takes as imported. The move does not replace a file. A legacy file can be read-only (a copy from a
    ///     disc), and a copy keeps the attribute, so the copy clears it: a read-only temporary file that a failed move left
    ///     cannot be deleted or copied over, and a read-only character file refuses each save. Internal for the tests, which
    ///     give a copy that fails.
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

        return GuardedFile.WriteThroughTemp(target, temp => copy(source, temp), static (temp, to) => File.Move(temp, to), $"import {Path.GetFileName(source)}");
    }

    //clears the read-only attribute of a file that is there
    private static void ClearReadOnly(string path)
    {
        var file = new FileInfo(path);

        if (file.Exists && file.IsReadOnly)
            file.IsReadOnly = false;
    }

    /// <summary>
    ///     Loads skill chant entries from a chant book config file.
    /// </summary>
    /// <remarks>
    ///     File format: LF-delimited, first line is a header, then repeating pairs of (skill name, "Skill:" + chant text).
    /// </remarks>
    private static List<SkillChantEntry> ParseChantBook(string text)
    {
        var entries = new List<SkillChantEntry>();
        var lines = text.Split('\n');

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

    //the lines of a file: none when it is missing, and null when it cannot be read
    private string[]? ReadLines(CharacterFile file)
    {
        var guarded = Files[file];
        var lines = guarded.Read(File.ReadAllLines, []);

        return guarded.IsUnreadable ? null : lines;
    }

    private SaveResult SaveLines(CharacterFile file, IEnumerable<string> lines) => Files[file].SaveLines(lines);

    /// <summary>
    ///     Loads the family list from Familylist.cfg.
    /// </summary>
    public FamilyList LoadFamilyList()
    {
        var family = new FamilyList();
        var lines = Files[CharacterFile.FamilyList].Read(File.ReadAllLines, []);

        if (lines.Length > 0)
            family.Mother = lines[0];

        if (lines.Length > 1)
            family.Father = lines[1];

        if (lines.Length > 2)
            family.Son1 = lines[2];

        if (lines.Length > 3)
            family.Son2 = lines[3];

        if (lines.Length > 4)
            family.Brother1 = lines[4];

        if (lines.Length > 5)
            family.Brother2 = lines[5];

        if (lines.Length > 6)
            family.Brother3 = lines[6];

        if (lines.Length > 7)
            family.Brother4 = lines[7];

        if (lines.Length > 8)
            family.Brother5 = lines[8];

        if (lines.Length > 9)
            family.Brother6 = lines[9];

        return family;
    }

    /// <summary>
    ///     Loads friend names from Friendlist.cfg. Returns the first 20 non-empty lines.
    /// </summary>
    public List<string> LoadFriendList()
        => Files[CharacterFile.FriendList].Read(File.ReadAllLines, [])
           .Where(line => !string.IsNullOrWhiteSpace(line))
           .Take(20)
           .ToList();

    /// <summary>
    ///     Loads macro text from Macro.cfg. Returns a 10-element array of macro strings.
    /// </summary>
    public string[] LoadMacros() => ParseMacros(Files[CharacterFile.Macros].Read(File.ReadAllLines, []));

    /// <summary>
    ///     Parses Macro.cfg lines into the 10 macro slots. A slot with no line is empty, never null: Initialize writes an
    ///     empty Macro.cfg for a new character, and the Options macro boxes take these values as their text.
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

    public List<SkillChantEntry> LoadSkillChants() => ParseChantBook(Files[CharacterFile.SkillChants].Read(File.ReadAllText, string.Empty));

    /// <summary>
    ///     Loads the skill chants. Returns false when the file cannot be read, so that the caller keeps the chants it has. A
    ///     missing file whose saves the import refused has no chants to keep, so it loads as empty.
    /// </summary>
    public bool TryLoadSkillChants(out List<SkillChantEntry> entries)
    {
        entries = LoadSkillChants();

        return LoadedOrMissing(CharacterFile.SkillChants);
    }

    /// <summary>Loads the spell chants, as <see cref="TryLoadSkillChants" /> does.</summary>
    public bool TryLoadSpellChants(out List<SpellChantEntry> entries)
    {
        entries = LoadSpellChants();

        return LoadedOrMissing(CharacterFile.SpellChants);
    }

    private bool LoadedOrMissing(CharacterFile file) => !Files[file].IsUnreadable || Files[file].WasMissing;

    /// <summary>
    ///     Loads spell chant entries from SpellBook.cfg.
    /// </summary>
    /// <remarks>
    ///     File format: LF-delimited, first line is a header, then repeating groups of (spell name, 10 "SpellN:" chant lines).
    /// </remarks>
    public List<SpellChantEntry> LoadSpellChants()
    {
        var entries = new List<SpellChantEntry>();
        var lines = Files[CharacterFile.SpellChants].Read(File.ReadAllText, string.Empty)
            .Split('\n');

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

    /// <summary>
    ///     Saves skill chant entries to a chant book config file.
    /// </summary>
    private static SaveResult SaveChantBook(GuardedFile file, List<SkillChantEntry> entries) => file.SaveText(
        writer =>
        {
            writer.NewLine = "\n";

            writer.WriteLine("SkillbookUsed");

            foreach (var entry in entries)
            {
                writer.WriteLine(entry.Name);
                writer.WriteLine($"Skill:{entry.Chant}");
            }
        });

    /// <summary>
    ///     Saves the family list to Familylist.cfg.
    /// </summary>
    public SaveResult SaveFamilyList(FamilyList family)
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

        return SaveLines(CharacterFile.FamilyList, lines);
    }

    /// <summary>
    ///     Saves friend names to Friendlist.cfg.
    /// </summary>
    public SaveResult SaveFriendList(List<string> names)
        => SaveLines(CharacterFile.FriendList, names.Take(20));

    /// <summary>
    ///     Saves macro text to Macro.cfg.
    /// </summary>
    public SaveResult SaveMacros(string[] macros)
    {
        var lines = FormatMacros(macros);

        return SaveLines(CharacterFile.Macros, lines);
    }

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

    public SaveResult SaveSkillChants(List<SkillChantEntry> entries) => SaveChantBook(Files[CharacterFile.SkillChants], entries);

    /// <summary>
    ///     Saves spell chant entries to SpellBook.cfg.
    /// </summary>
    public SaveResult SaveSpellChants(List<SpellChantEntry> entries) => Files[CharacterFile.SpellChants].SaveText(
        writer =>
        {
            writer.NewLine = "\n";

            writer.WriteLine("SpellbookUsed");

            foreach (var entry in entries)
            {
                writer.WriteLine(entry.Name);

                for (var i = 0; i < 10; i++)
                    writer.WriteLine($"Spell{i}:{entry.Chants[i]}");
            }
        });

    /// <summary>Loads the player's own profile text from profile.txt, or an empty text.</summary>
    public string LoadProfileText() => IsInitialized ? Files[CharacterFile.ProfileText].Read(File.ReadAllText, string.Empty) : string.Empty;

    /// <summary>Saves the player's own profile text to profile.txt.</summary>
    public SaveResult SaveProfileText(string text)
    {
        if (IsInitialized)
            return Files[CharacterFile.ProfileText].SaveText(text);

        DataDiagnostics.Log?.Invoke("[data] did not save profile.txt: no character is open");

        return SaveResult.Failed;
    }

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

        foreach (var fileName in new[] { $"{name}.jpg", name })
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