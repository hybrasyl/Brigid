#region
using Brigid.Data.Utilities;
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
        var prefix = FileNames.ToSafeName(Character);

        foreach (var (name, _, changed) in FilesIn(Folder, JOURNAL_EXTENSION, "list journals"))
            if (StartedOf(name, prefix, changed) is { } started)
                journals.Add(new DiaryJournal(name, started));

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
                recording = new JournalRecording(name, new StreamWriter(stream, ThroughTemp.FileText));
            }, "start journal");

        return recording is not null && recording.Begin() ? recording : null;
    }

    /// <summary>
    ///     True when <paramref name="name" /> has the form of a journal of the character with the safe name
    ///     <paramref name="prefix" />: that name, the eight digits of a time, and <see cref="JOURNAL_EXTENSION" />.
    /// </summary>
    internal static bool IsJournalName(string name, string prefix)
        => (name.Length == prefix.Length + JOURNAL_NAME_FORMAT.Length + JOURNAL_EXTENSION.Length)
           && name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
           && name.EndsWith(JOURNAL_EXTENSION, StringComparison.OrdinalIgnoreCase)
           && !name.AsSpan(prefix.Length, JOURNAL_NAME_FORMAT.Length).ContainsAnyExceptInRange('0', '9');

    //the time that a journal started: the month, day, hour and minute of its name, in the year of the time that the file
    //changed, or the year before when that time is earlier (a recording that started in December and ended in January).
    //Null for a file that is not a journal of this character: its name does not start with the safe name (prefix), or its
    //digits are not a date
    private static DateTime? StartedOf(string name, string prefix, DateTime changed)
    {
        if (!IsJournalName(name, prefix))
            return null;

        var digits = name.AsSpan(prefix.Length, JOURNAL_NAME_FORMAT.Length);

        for (var year = changed.Year; year >= changed.Year - 1; year--)
            if (DateTime.TryParseExact(
                    $"{year:D4}{digits}",
                    "yyyy" + JOURNAL_NAME_FORMAT,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var started)
                && (started <= changed.AddDays(1)))
                return started;

        return null;
    }

    // ── notes ──

    /// <summary>The notes, the newest first. A note that cannot be read has a null title.</summary>
    public IReadOnlyList<DiaryNote> Notes()
    {
        List<DiaryNote> notes = [];

        foreach (var (name, path, changed) in FilesIn(NotesFolder, NOTE_EXTENSION, "list notes"))
        {
            //the list reads each note to the end of its header, for its title and author only: a read that fails here does
            //not stop the save of a note that the player opened and read
            NoteText? head = null;
            DataDiagnostics.Try(() => head = ReadHead(path), "read note title");
            notes.Add(new DiaryNote(name, WrittenOf(name, changed), head?.Title, head?.Author));
        }

        //two notes of one second: the one with the number after its name is the newer, and a longer number is larger
        notes.Sort((a, b) => b.Written != a.Written ? b.Written.CompareTo(a.Written)
            : b.FileName.Length != a.FileName.Length ? b.FileName.Length.CompareTo(a.FileName.Length)
            : string.CompareOrdinal(b.FileName, a.FileName));

        return notes;
    }

    /// <summary>
    ///     The text of a note, or null when it cannot be read or its file is missing. A note that cannot be read is not saved
    ///     again until a read of it succeeds (<see cref="CanSave" />); a missing note can be saved, which makes it again.
    /// </summary>
    public NoteText? ReadNote(string note) => ReadNote(note, guardSaves: true, out _);

    /// <summary>
    ///     The text of a note, as <see cref="ReadNote(string)" />. With <paramref name="guardSaves" /> false, a read that
    ///     fails does not stop the saves: a rename reads the body that another editor wrote, and the box of the note keeps
    ///     the text that the player can still save. <paramref name="missing" /> is true when the file is not there.
    /// </summary>
    public NoteText? ReadNote(string note, bool guardSaves, out bool missing)
    {
        missing = false;

        if (PathIn(NotesFolder, note) is not { } path)
            return null;

        var text = ReadAll(path, "read note", out missing);

        if (text is null && !missing)
        {
            if (guardSaves)
                Unreadable.Add(path);
        } else
            Unreadable.Remove(path);

        return text is null ? null : Parse(text);
    }

    /// <summary>False for a note whose last read in this session failed.</summary>
    public bool CanSave(string note) => PathIn(NotesFolder, note) is { } path && !Unreadable.Contains(path);

    /// <summary>
    ///     Saves a note: its title (on one line, cut to <see cref="MAX_TITLE_LENGTH" />), its author and its body (cut to
    ///     <see cref="MAX_NOTE_LENGTH" />), through <see cref="GuardedFile" />, so a save that fails reaches the save notices.
    ///     The save makes the notes folder when it is absent. Returns false on a failure, and for a note whose last read in
    ///     this session failed.
    /// </summary>
    public bool SaveNote(string note, NoteText text)
        => CanSave(note)
           && PathIn(NotesFolder, note) is { } path
           && (new GuardedFile(path, "Diary note").SaveText(Format(text)) == SaveResult.Saved);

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

        line = TextCut.To(line, MAX_TITLE_LENGTH).TrimEnd();

        return line.Length > 0 ? line : UNTITLED;
    }

    /// <summary>
    ///     The parts of a note's text: the <c>title:</c> and <c>author:</c> lines at its top, then one empty line, then the
    ///     body. A note with no title line (one written outside the client) takes its first line with text as the title. The
    ///     body has LF line ends: a note written with CR LF line ends in another editor shows no CR in the text box.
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

            if (IsKey(line, TITLE_KEY))
                title = line[TITLE_KEY.Length..].Trim().ToString();
            else if (IsKey(line, AUTHOR_KEY))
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

        var body = text[position..].Replace("\r\n", "\n", StringComparison.Ordinal);

        return new NoteText(CleanTitle(title ?? FirstLineOf(body)), string.IsNullOrEmpty(author) ? null : author, body);
    }

    /// <summary>The text of a note file: the header lines, an empty line and the body.</summary>
    public static string Format(NoteText text)
    {
        var builder = new StringBuilder();
        builder.Append(TITLE_KEY).Append(' ').Append(CleanTitle(text.Title)).Append('\n');

        if (!string.IsNullOrWhiteSpace(text.Author))
            builder.Append(AUTHOR_KEY).Append(' ').Append(text.Author.ReplaceLineEndings(" ").Trim()).Append('\n');

        return builder.Append('\n').Append(TextCut.To(text.Body, MAX_NOTE_LENGTH)).ToString();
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

            if (!IsKey(line, TITLE_KEY) && !IsKey(line, AUTHOR_KEY) && (line.Trim().Length > 0))
                break;
        }

        return Parse(head.ToString());
    }

    private static bool IsKey(ReadOnlySpan<char> line, string key) => line.StartsWith(key, StringComparison.OrdinalIgnoreCase);

    //the files of a folder with an extension: the name, the path and the time that the file changed. A folder that is
    //absent, or that cannot be listed, gives none
    private static List<(string Name, string Path, DateTime Changed)> FilesIn(string folder, string extension, string what)
    {
        List<(string, string, DateTime)> files = [];
        DataDiagnostics.Try(
            () =>
            {
                if (Directory.Exists(folder))
                    files.AddRange(new DirectoryInfo(folder).EnumerateFiles("*" + extension).Select(file => (file.Name, file.FullName, file.LastWriteTime)));
            }, what);

        return files;
    }

    private string? ReadAll(string path, string what) => ReadAll(path, what, out _);

    //the text of a file, or null; missing is true when the file or its folder is not there
    private string? ReadAll(string path, string what, out bool missing)
    {
        string? text = null;
        var gone = false;

        var read = DataDiagnostics.Try(
            () =>
            {
                try
                {
                    using var reader = OpenText(path);
                    text = reader.ReadToEnd();
                } catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
                {
                    gone = true;
                }
            }, what);

        missing = gone;

        return read ? text : null;
    }

    //the time in a note's name, else the time the file changed
    private static DateTime WrittenOf(string name, DateTime changed)
    {
        var stem = Path.GetFileNameWithoutExtension(name);

        return (stem.Length >= NOTE_NAME_FORMAT.Length)
               && DateTime.TryParseExact(stem[..NOTE_NAME_FORMAT.Length], NOTE_NAME_FORMAT, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? time
            : changed;
    }

    private static string? PathIn(string folder, string name) => LocalPlayerSettingsRepository.CombineBareName(folder, name);
}

/// <summary>
///     A chat recording that writes its journal (<see cref="DiaryStore.StartRecording" />), in the format of the retail
///     journals: the line <c>Start Recording...</c>, then each chat line after a line break, with CRLF line breaks. A stop
///     writes no end line. Each line is written to the file at once, so a crash keeps the lines before it.
/// </summary>
public sealed class JournalRecording : IDisposable
{
    private const string NEW_LINE = "\r\n";
    private const string START_LINE = "Start Recording...";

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
