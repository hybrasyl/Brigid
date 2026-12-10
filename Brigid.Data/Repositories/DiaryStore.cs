#region
using System.Globalization;
using System.Text;
#endregion

namespace Brigid.Data.Repositories;

/// <summary>One journal: the file of a chat recording, and the time that the recording started.</summary>
public sealed record DiaryJournal(string FileName, DateTime Started);

/// <summary>One note: its file name, the time in its name, its title (null when it cannot be read) and its author.</summary>
public sealed record DiaryNote(string FileName, DateTime Written, string? Title, string? Author);

/// <summary>The text of a note: the title, the author (null when the file does not name one) and the body.</summary>
public sealed record NoteText(string Title, string? Author, string Body);

/// <summary>
///     The Diary of one character (BRIG-155, BRIG-183), in the character folder.
///     <para>
///         A journal is a chat recording in the retail format: the file <c>&lt;character&gt;&lt;MMddHHmm&gt;.txt</c> in the
///         character folder, which <see cref="StartRecording" /> writes. The file name has no year; the year comes from the
///         time that the file changed.
///     </para>
///     <para>
///         A note is the player's own text: one file in <see cref="NOTES_FOLDER" />, named by the time that it was made
///         (<c>yyyyMMdd-HHmmss.md</c>). The lines <c>title:</c> and <c>author:</c> are over the body, and an empty line
///         divides them from it. A save writes a temp file and moves it over the note. A note that could not be read is not
///         saved again in that session, so a save never writes over a note that the player could not see.
///     </para>
/// </summary>
public sealed class DiaryStore
{
    /// <summary>The folder of the notes in the character folder.</summary>
    public const string NOTES_FOLDER = "Notes";

    /// <summary>The extension of a note file.</summary>
    public const string NOTE_EXTENSION = ".md";

    /// <summary>The extension of a journal file.</summary>
    public const string JOURNAL_EXTENSION = ".txt";

    /// <summary>The most characters in the body of a note.</summary>
    public const int MAX_NOTE_LENGTH = 32000;

    /// <summary>The most characters in the title of a note.</summary>
    public const int MAX_TITLE_LENGTH = 32;

    /// <summary>The title of a note with no title and no text.</summary>
    public const string UNTITLED = "Untitled";

    private const string NOTE_NAME_FORMAT = "yyyyMMdd-HHmmss";
    private const string JOURNAL_NAME_FORMAT = "MMddHHmm";
    private const string TITLE_KEY = "title:";
    private const string AUTHOR_KEY = "author:";

    private readonly HashSet<string> Unreadable = new(StringComparer.Ordinal);

    public DiaryStore(string folder, string character)
    {
        Folder = folder;
        Character = character;
    }

    /// <summary>The character folder.</summary>
    public string Folder { get; }

    /// <summary>The name of the character: the start of a journal's file name, and the author of a new note.</summary>
    public string Character { get; }

    /// <summary>The folder of the notes.</summary>
    public string NotesFolder => Path.Combine(Folder, NOTES_FOLDER);

    //opens a file to read it; a test replaces it to make a file that cannot be read. The share lets a journal be read while
    //its recording writes it
    internal Func<string, TextReader> OpenText { get; set; }
        = path => new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));

    // ── journals ──

    /// <summary>The journals of the character, the newest first. A folder that cannot be listed gives none.</summary>
    public IReadOnlyList<DiaryJournal> Journals()
    {
        List<DiaryJournal> journals = [];
        List<string> files = [];
        DataDiagnostics.Try(
            () =>
            {
                if (Directory.Exists(Folder))
                    files.AddRange(Directory.EnumerateFiles(Folder, "*" + JOURNAL_EXTENSION));
            }, "list journals");

        foreach (var file in files)
        {
            var name = Path.GetFileName(file);

            if (StartedOf(name, file) is { } started)
                journals.Add(new DiaryJournal(name, started));
        }

        journals.Sort((a, b) => b.Started != a.Started ? b.Started.CompareTo(a.Started) : string.CompareOrdinal(b.FileName, a.FileName));

        return journals;
    }

    /// <summary>The text of a journal, or null when it cannot be read.</summary>
    public string? ReadJournal(string journal) => PathIn(Folder, journal) is { } path ? ReadAll(path, "read journal") : null;

    /// <summary>Deletes a journal. Returns false on a failure.</summary>
    public bool DeleteJournal(string journal)
        => PathIn(Folder, journal) is { } path && DataDiagnostics.Try(() => File.Delete(path), "delete journal");

    /// <summary>The file name of the journal of a recording that starts at <paramref name="now" />.</summary>
    public string JournalNameAt(DateTime now)
        => FileNames.ToSafeName(Character) + now.ToString(JOURNAL_NAME_FORMAT, CultureInfo.InvariantCulture) + JOURNAL_EXTENSION;

    /// <summary>
    ///     Starts a chat recording at <paramref name="now" />: opens its journal to append (as retail does, a second
    ///     recording in the same minute goes on in the same file) and writes the start line. Returns null on a failure.
    /// </summary>
    public JournalRecording? StartRecording(DateTime now)
    {
        var name = JournalNameAt(now);
        JournalRecording? recording = null;

        DataDiagnostics.Try(
            () =>
            {
                Directory.CreateDirectory(Folder);
                var stream = new FileStream(Path.Combine(Folder, name), FileMode.Append, FileAccess.Write, FileShare.Read | FileShare.Delete);
                recording = new JournalRecording(name, new StreamWriter(stream, new UTF8Encoding(false)));
            }, "start journal");

        return recording is not null && recording.Begin() ? recording : null;
    }

    //the time that a journal started: the month, day, hour and minute of its name, in the year of the time that the file
    //changed, or the year before when that time is earlier (a recording that started in December and ended in January).
    //Null for a file that is not a journal of this character
    private DateTime? StartedOf(string name, string path)
    {
        var prefix = FileNames.ToSafeName(Character);
        var stamp = name.Length - JOURNAL_EXTENSION.Length - JOURNAL_NAME_FORMAT.Length;

        if ((stamp != prefix.Length) || !name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            || !name.EndsWith(JOURNAL_EXTENSION, StringComparison.OrdinalIgnoreCase))
            return null;

        var digits = name.AsSpan(stamp, JOURNAL_NAME_FORMAT.Length);

        foreach (var c in digits)
            if (!char.IsAsciiDigit(c))
                return null;

        var changed = DateTime.Now;
        DataDiagnostics.Try(() => changed = File.GetLastWriteTime(path), "journal time");

        for (var year = changed.Year; year >= changed.Year - 1; year--)
            if (DateTime.TryParseExact(
                    $"{year:D4}{digits}",
                    "yyyy" + JOURNAL_NAME_FORMAT,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var started)
                && (started <= changed.AddDays(1)))
                return started;

        return changed;
    }

    // ── notes ──

    /// <summary>The notes, the newest first. A note that cannot be read has a null title.</summary>
    public IReadOnlyList<DiaryNote> Notes()
    {
        List<DiaryNote> notes = [];
        List<string> files = [];
        DataDiagnostics.Try(
            () =>
            {
                if (Directory.Exists(NotesFolder))
                    files.AddRange(Directory.EnumerateFiles(NotesFolder, "*" + NOTE_EXTENSION));
            }, "list notes");

        foreach (var file in files)
        {
            var name = Path.GetFileName(file);

            //the list reads each note to the end of its header, for its title and author only: a read that fails here does
            //not stop the save of a note that the player opened and read
            NoteText? head = null;
            DataDiagnostics.Try(() => head = ReadHead(file), "read note title");
            notes.Add(new DiaryNote(name, WrittenOf(name, file), head?.Title, head?.Author));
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
    public NoteText? ReadNote(string note)
    {
        if (PathIn(NotesFolder, note) is not { } path)
            return null;

        if (ReadAll(path, "read note") is { } text)
            return Parse(text);

        Unreadable.Add(path);

        return null;
    }

    /// <summary>False for a note that could not be read in this session.</summary>
    public bool CanSave(string note) => PathIn(NotesFolder, note) is { } path && !Unreadable.Contains(path);

    /// <summary>
    ///     Saves a note: its title (on one line, cut to <see cref="MAX_TITLE_LENGTH" />), its author and its body (cut to
    ///     <see cref="MAX_NOTE_LENGTH" />). Makes the notes folder when it is absent. Returns false on a failure, and for a
    ///     note that could not be read in this session.
    /// </summary>
    public bool SaveNote(string note, NoteText text)
    {
        if (!CanSave(note) || PathIn(NotesFolder, note) is not { } path)
            return false;

        return DataDiagnostics.Try(() => Directory.CreateDirectory(NotesFolder), "create notes folder")
               && LocalPlayerSettingsRepository.WriteTextThroughTemp(path, Format(text), "save note");
    }

    /// <summary>Deletes a note. Returns false on a failure.</summary>
    public bool DeleteNote(string note)
        => PathIn(NotesFolder, note) is { } path && DataDiagnostics.Try(() => File.Delete(path), "delete note");

    /// <summary>The file name of a new note made at <paramref name="now" />, with a number after it when the name is in use.</summary>
    public string NewNoteName(DateTime now)
    {
        var stem = now.ToString(NOTE_NAME_FORMAT, CultureInfo.InvariantCulture);
        var name = stem + NOTE_EXTENSION;

        for (var n = 2; PathIn(NotesFolder, name) is { } path && File.Exists(path); n++)
            name = $"{stem}-{n}{NOTE_EXTENSION}";

        return name;
    }

    /// <summary>A title as a note keeps it: on one line, trimmed, cut to <see cref="MAX_TITLE_LENGTH" />, else <see cref="UNTITLED" />.</summary>
    public static string CleanTitle(string title)
    {
        var line = title.ReplaceLineEndings(" ").Trim();

        if (line.Length > MAX_TITLE_LENGTH)
            line = line[..(char.IsHighSurrogate(line[MAX_TITLE_LENGTH - 1]) ? MAX_TITLE_LENGTH - 1 : MAX_TITLE_LENGTH)].TrimEnd();

        return line.Length > 0 ? line : UNTITLED;
    }

    /// <summary>
    ///     The parts of a note's text: the <c>title:</c> and <c>author:</c> lines at its top, then one empty line, then the
    ///     body. A note with no title line (one written outside the client) takes its first line with text as the title.
    /// </summary>
    public static NoteText Parse(string text)
    {
        string? title = null;
        string? author = null;
        var position = 0;
        var header = false;

        while (position < text.Length)
        {
            var end = text.IndexOf('\n', position);
            var next = end < 0 ? text.Length : end + 1;
            var line = text.AsSpan(position, (end < 0 ? text.Length : end) - position).TrimEnd('\r');

            if (line.StartsWith(TITLE_KEY, StringComparison.OrdinalIgnoreCase))
                title = line[TITLE_KEY.Length..].Trim().ToString();
            else if (line.StartsWith(AUTHOR_KEY, StringComparison.OrdinalIgnoreCase))
                author = line[AUTHOR_KEY.Length..].Trim().ToString();
            else
            {
                if (header && line.IsEmpty)
                    position = next;

                break;
            }

            header = true;
            position = next;
        }

        var body = text[position..];

        return new NoteText(CleanTitle(title ?? FirstLineOf(body)), string.IsNullOrEmpty(author) ? null : author, body);
    }

    /// <summary>The text of a note file: the header lines, an empty line and the body.</summary>
    public static string Format(NoteText text)
    {
        var builder = new StringBuilder();
        builder.Append(TITLE_KEY).Append(' ').Append(CleanTitle(text.Title)).Append('\n');

        if (!string.IsNullOrWhiteSpace(text.Author))
            builder.Append(AUTHOR_KEY).Append(' ').Append(text.Author.ReplaceLineEndings(" ").Trim()).Append('\n');

        var body = text.Body.Length > MAX_NOTE_LENGTH
            ? text.Body[..(char.IsHighSurrogate(text.Body[MAX_NOTE_LENGTH - 1]) ? MAX_NOTE_LENGTH - 1 : MAX_NOTE_LENGTH)]
            : text.Body;

        return builder.Append('\n').Append(body).ToString();
    }

    //the first line with text, with no leading #, else empty
    private static string FirstLineOf(string text)
    {
        foreach (var line in text.AsSpan().EnumerateLines())
        {
            var title = line.TrimStart().TrimStart('#').Trim();

            if (!title.IsEmpty)
                return title.ToString();
        }

        return string.Empty;
    }

    //the header of a note: the lines to the first line that is not a header line, and the first line with text after it
    //when the note has no title line
    private NoteText ReadHead(string path)
    {
        using var reader = OpenText(path);
        var head = new StringBuilder();

        while (reader.ReadLine() is { } line)
        {
            head.Append(line).Append('\n');

            var isHeader = line.StartsWith(TITLE_KEY, StringComparison.OrdinalIgnoreCase)
                           || line.StartsWith(AUTHOR_KEY, StringComparison.OrdinalIgnoreCase);

            if (!isHeader && (line.Trim().Length > 0))
                break;
        }

        return Parse(head.ToString());
    }

    private string? ReadAll(string path, string what)
    {
        string? text = null;

        return DataDiagnostics.Try(
            () =>
            {
                using var reader = OpenText(path);
                text = reader.ReadToEnd();
            }, what)
            ? text
            : null;
    }

    //the time in a note's name, else the time the file changed
    private static DateTime WrittenOf(string name, string path)
    {
        var stem = Path.GetFileNameWithoutExtension(name);

        if ((stem.Length >= NOTE_NAME_FORMAT.Length)
            && DateTime.TryParseExact(stem[..NOTE_NAME_FORMAT.Length], NOTE_NAME_FORMAT, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            return time;

        var written = DateTime.MinValue;
        DataDiagnostics.Try(() => written = File.GetLastWriteTime(path), "note time");

        return written;
    }

    private static string? PathIn(string folder, string name) => LocalPlayerSettingsRepository.CombineBareName(folder, name);
}

/// <summary>
///     A chat recording that writes its journal (<see cref="DiaryStore.StartRecording" />), in the retail format: the line
///     <c>Start Recording...</c>, each chat line after a line break, and the line <c>End Recording...</c>, with CRLF line
///     breaks. Each line is written to the file at once, so a crash keeps the lines before it.
/// </summary>
public sealed class JournalRecording : IDisposable
{
    private const string NEW_LINE = "\r\n";
    private const string START_LINE = "Start Recording...";
    private const string END_LINE = "End Recording...";

    private StreamWriter? Writer;

    internal JournalRecording(string fileName, StreamWriter writer)
    {
        FileName = fileName;
        Writer = writer;
    }

    /// <summary>The file name of the journal.</summary>
    public string FileName { get; }

    /// <summary>False after <see cref="Stop" />, and after a write that failed.</summary>
    public bool IsOpen => Writer is not null;

    internal bool Begin() => WriteRaw(NEW_LINE + START_LINE + NEW_LINE);

    /// <summary>Writes one chat line. Returns false when the write failed; the recording is then closed.</summary>
    public bool Write(string line) => WriteRaw(NEW_LINE + line.ReplaceLineEndings(" "));

    /// <summary>Writes the end line and closes the journal. Returns false when the end line could not be written.</summary>
    public bool Stop()
    {
        if (Writer is null)
            return false;

        var written = WriteRaw(NEW_LINE + END_LINE + NEW_LINE);
        Dispose();

        return written;
    }

    public void Dispose()
    {
        var writer = Writer;
        Writer = null;

        if (writer is not null)
            DataDiagnostics.Try(writer.Dispose, "close journal");
    }

    private bool WriteRaw(string text)
    {
        if (Writer is not { } writer)
            return false;

        if (DataDiagnostics.Try(
                () =>
                {
                    writer.Write(text);
                    writer.Flush();
                }, "write journal"))
            return true;

        Dispose();

        return false;
    }
}
