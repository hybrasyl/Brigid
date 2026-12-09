#region
using System.Globalization;
#endregion

namespace Brigid.Data.Repositories;

/// <summary>One note of a journal: its file name, the time in its name, and its title (null when it cannot be read).</summary>
public sealed record JournalNote(string FileName, DateTime Written, string? Title);

/// <summary>
///     The journals of one character (BRIG-155): a folder for each journal in the character folder, and a Markdown file
///     for each note, named by the time it was made. A save writes a temp file and moves it over the note. A note that
///     could not be read is not saved again in that session, so a save never writes over a note the player could not see.
/// </summary>
public sealed class JournalStore
{
    /// <summary>The folder of the journals in the character folder.</summary>
    public const string FOLDER = "Journals";

    /// <summary>The extension of a note file.</summary>
    public const string NOTE_EXTENSION = ".md";

    /// <summary>The most characters in a note.</summary>
    public const int MAX_NOTE_LENGTH = 32000;

    /// <summary>The most characters in a journal name.</summary>
    public const int MAX_NAME_LENGTH = 32;

    /// <summary>The title of a note with no text.</summary>
    public const string UNTITLED = "Untitled";

    private const string NAME_FORMAT = "yyyyMMdd-HHmmss";

    private readonly HashSet<string> Unreadable = new(StringComparer.Ordinal);

    /// <summary>The folder that holds the journal folders.</summary>
    public string Root { get; }

    //opens a note to read it; a test replaces it to make a note that cannot be read
    internal Func<string, TextReader> OpenText { get; set; } = File.OpenText;

    public JournalStore(string root) => Root = root;

    /// <summary>The names of the journals, in name order. A folder that cannot be listed gives none.</summary>
    public IReadOnlyList<string> Journals()
    {
        List<string> names = [];

        DataDiagnostics.Try(
            () =>
            {
                if (Directory.Exists(Root))
                    names.AddRange(Directory.EnumerateDirectories(Root).Select(Path.GetFileName).OfType<string>());
            }, "list journals");

        names.Sort(StringComparer.OrdinalIgnoreCase);

        return names;
    }

    /// <summary>The journal that changed last (a note added, saved or deleted), or null when there is none.</summary>
    public string? LastChanged()
    {
        string? last = null;
        var lastTime = DateTime.MinValue;

        foreach (var journal in Journals())
        {
            var time = DateTime.MinValue;
            DataDiagnostics.Try(() => time = Directory.GetLastWriteTimeUtc(Path.Combine(Root, journal)), "journal time");

            if (last is null || (time > lastTime))
                (last, lastTime) = (journal, time);
        }

        return last;
    }

    /// <summary>
    ///     Makes a journal. The name becomes a safe folder name of at most <see cref="MAX_NAME_LENGTH" /> characters, and
    ///     a number goes after a name that is in use. Returns the name of the folder, or null on a failure.
    /// </summary>
    public string? CreateJournal(string name)
    {
        var folder = FreeName(name, null);

        return DataDiagnostics.Try(() => Directory.CreateDirectory(Path.Combine(Root, folder)), "create journal") ? folder : null;
    }

    /// <summary>Gives a journal a new name, made as for <see cref="CreateJournal" />. Returns the new name, or null on a failure.</summary>
    public string? RenameJournal(string journal, string name)
    {
        if (JournalPath(journal) is not { } from)
            return null;

        var folder = FreeName(name, journal);

        if (folder == journal)
            return folder;

        //a change of case only is a move to the same folder on Windows and macOS, so it goes through a temp name; a failed
        //second move puts the folder back
        var to = Path.Combine(Root, folder);
        var temp = to + LocalPlayerSettingsRepository.TEMP_SUFFIX;

        if (!DataDiagnostics.Try(() => Directory.Move(from, temp), "rename journal"))
            return null;

        if (DataDiagnostics.Try(() => Directory.Move(temp, to), "rename journal"))
            return folder;

        DataDiagnostics.Try(() => Directory.Move(temp, from), "rename journal (move back)");

        return null;
    }

    /// <summary>Deletes a journal and its notes. Returns false on a failure.</summary>
    public bool DeleteJournal(string journal)
        => JournalPath(journal) is { } path && DataDiagnostics.Try(() => Directory.Delete(path, recursive: true), "delete journal");

    /// <summary>The notes of a journal, the newest first. A note that cannot be read has a null title.</summary>
    public IReadOnlyList<JournalNote> Notes(string journal)
    {
        List<JournalNote> notes = [];

        if (JournalPath(journal) is not { } folder)
            return notes;

        List<string> files = [];
        DataDiagnostics.Try(() => files.AddRange(Directory.EnumerateFiles(folder)), "list notes");

        foreach (var file in files)
        {
            var name = Path.GetFileName(file);

            if (!string.Equals(Path.GetExtension(name), NOTE_EXTENSION, StringComparison.OrdinalIgnoreCase))
                continue;

            //the list reads each note to its first line with text, for its title only: a read that fails here does not
            //stop the save of a note that the player opened and read
            string? title = null;
            DataDiagnostics.Try(() => title = ReadTitle(file), "read note title");
            notes.Add(new JournalNote(name, WrittenOf(name, file), title));
        }

        //two notes of one second: the one with the number after its name is the newer, and a longer number is larger
        notes.Sort((a, b) => b.Written != a.Written ? b.Written.CompareTo(a.Written)
            : b.FileName.Length != a.FileName.Length ? b.FileName.Length.CompareTo(a.FileName.Length)
            : string.CompareOrdinal(b.FileName, a.FileName));

        return notes;
    }

    /// <summary>
    ///     The text of a note, or null when it cannot be read. A note that cannot be read is not saved again in this
    ///     session (<see cref="CanSave" />).
    /// </summary>
    public string? ReadNote(string journal, string note)
    {
        if (NotePath(journal, note) is not { } path)
            return null;

        string? text = null;

        if (DataDiagnostics.Try(
                () =>
                {
                    using var reader = OpenText(path);
                    text = reader.ReadToEnd();
                }, "read note"))
            return text;

        Unreadable.Add(path);

        return null;
    }

    /// <summary>False for a note that could not be read in this session.</summary>
    public bool CanSave(string journal, string note) => NotePath(journal, note) is { } path && !Unreadable.Contains(path);

    /// <summary>
    ///     Saves a note, cut to <see cref="MAX_NOTE_LENGTH" /> characters. Makes the journal folder when it is absent.
    ///     Returns false on a failure, and for a note that could not be read in this session.
    /// </summary>
    public bool SaveNote(string journal, string note, string text)
    {
        if (!CanSave(journal, note) || NotePath(journal, note) is not { } path)
            return false;

        if (text.Length > MAX_NOTE_LENGTH)
            text = text[..MAX_NOTE_LENGTH];

        return DataDiagnostics.Try(() => Directory.CreateDirectory(Path.GetDirectoryName(path)!), "create journal")
               && LocalPlayerSettingsRepository.WriteTextThroughTemp(path, text, "save note");
    }

    /// <summary>Deletes a note. Returns false on a failure.</summary>
    public bool DeleteNote(string journal, string note)
        => NotePath(journal, note) is { } path && DataDiagnostics.Try(() => File.Delete(path), "delete note");

    /// <summary>The file name of a new note made at <paramref name="now" />, with a number after it when the name is in use.</summary>
    public string NewNoteName(string journal, DateTime now)
    {
        var stem = now.ToString(NAME_FORMAT, CultureInfo.InvariantCulture);
        var name = stem + NOTE_EXTENSION;

        for (var n = 2; NotePath(journal, name) is { } path && File.Exists(path); n++)
            name = $"{stem}-{n}{NOTE_EXTENSION}";

        return name;
    }

    /// <summary>The title of a note: its first line that is not blank, with no leading <c>#</c>, or <see cref="UNTITLED" />.</summary>
    public static string TitleOf(string text)
    {
        foreach (var line in text.AsSpan().EnumerateLines())
            if (TitleOfLine(line) is { } title)
                return title;

        return UNTITLED;
    }

    private static string? TitleOfLine(ReadOnlySpan<char> line)
    {
        var title = line.TrimStart().TrimStart('#').Trim();

        return title.IsEmpty ? null : title.ToString();
    }

    //the title, read only to the first line with text
    private string ReadTitle(string path)
    {
        using var reader = OpenText(path);

        while (reader.ReadLine() is { } line)
            if (TitleOfLine(line) is { } title)
                return title;

        return UNTITLED;
    }

    //the time in a note's name, else the time the file changed
    private static DateTime WrittenOf(string name, string path)
    {
        var stem = Path.GetFileNameWithoutExtension(name);

        if (stem.Length >= NAME_FORMAT.Length
            && DateTime.TryParseExact(stem[..NAME_FORMAT.Length], NAME_FORMAT, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            return time;

        var written = DateTime.MinValue;
        DataDiagnostics.Try(() => written = File.GetLastWriteTime(path), "note time");

        return written;
    }

    //a safe folder name for a journal that no other journal uses; keep is the journal that is renamed
    private string FreeName(string name, string? keep)
    {
        var stem = FileNames.ToSafeName(CutName(name));
        var used = Journals().Where(j => !string.Equals(j, keep, StringComparison.Ordinal)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var folder = stem;

        for (var n = 2; used.Contains(folder); n++)
            folder = $"{stem} {n}";

        return folder;
    }

    //the name cut to MAX_NAME_LENGTH, not between the two halves of a surrogate pair
    internal static string CutName(string name)
    {
        if (name.Length <= MAX_NAME_LENGTH)
            return name;

        var length = char.IsHighSurrogate(name[MAX_NAME_LENGTH - 1]) ? MAX_NAME_LENGTH - 1 : MAX_NAME_LENGTH;

        return name[..length];
    }

    private string? JournalPath(string journal) => LocalPlayerSettingsRepository.CombineBareName(Root, journal);

    private string? NotePath(string journal, string note)
        => JournalPath(journal) is { } folder ? LocalPlayerSettingsRepository.CombineBareName(folder, note) : null;
}
