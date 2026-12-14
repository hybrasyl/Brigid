using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;

namespace Brigid.Data;

/// <summary>What a save of a <see cref="GuardedFile" /> did.</summary>
public enum SaveResult
{
    /// <summary>The file was written.</summary>
    Saved,

    /// <summary>
    ///     Nothing was written: the last read of the file failed, so the client holds no good copy of it, and its defaults
    ///     must not replace the file.
    /// </summary>
    Unreadable,

    /// <summary>The write failed, and the failure was logged.</summary>
    Failed
}

/// <summary>
///     One file of the player's settings that the client reads and saves. A read that fails (another program holds the
///     file, or it is denied) marks the file unreadable, and each save is refused while it is unreadable, so that defaults
///     never replace the player's file (BRIG-177). A later read that succeeds clears the mark. A file that reads but does
///     not parse is copied to <c>&lt;name&gt;.bad</c> (<see cref="MarkCorrupt" />), and its saves are allowed.
/// </summary>
/// <remarks>
///     The client does not support a hand edit of a file while it runs: the next save writes over it. A save that is
///     refused or whose write fails raises <see cref="NotSaved" /> one time for each file in a session, so that the client
///     can tell the player.
/// </remarks>
public sealed class GuardedFile
{
    private static readonly Lock NoticeGate = new();
    private static readonly HashSet<string> Noticed = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, GuardedFile> SessionFiles = new(StringComparer.Ordinal);

    //the encoding of each text file that a save writes: UTF-8 with no byte order mark. A lone half of a surrogate pair
    //(half an emoji, in typed text or in a name from the server) is written as U+FFFD. The default encoder of
    //File.WriteAllText and StreamWriter throws on it, and no caller catches that
    private static readonly Encoding TextEncoding = new UTF8Encoding(false);

    /// <summary>
    ///     A file of one character, which the client reads again at the next login (<see cref="ReadAgainAtLogin" />). Make
    ///     a new one at each login, so that a file that could not be read gets another try.
    /// </summary>
    public GuardedFile(string path, string description) : this(path, description, readAgainAtLogin: true) { }

    private GuardedFile(string path, string description, bool readAgainAtLogin)
    {
        Path = path;
        Description = description;
        ReadAgainAtLogin = readAgainAtLogin;
    }

    /// <summary>
    ///     The one <see cref="GuardedFile" /> of a path for the session, for a file that the client reads at the start and
    ///     saves many times (the client settings). The client reads it again at the next start. The first call for a path
    ///     sets its description, and the file stays in memory for the session.
    /// </summary>
    public static GuardedFile ForSession(string path, string description)
        => SessionFiles.GetOrAdd(path, p => new GuardedFile(p, description, readAgainAtLogin: false));

    /// <summary>The full path of the file.</summary>
    public string Path { get; }

    /// <summary>The file name, for the log and the player.</summary>
    public string FileName => System.IO.Path.GetFileName(Path);

    /// <summary>What the file holds, in the words of the player ("macros", "key bindings").</summary>
    public string Description { get; }

    /// <summary>True when the client reads the file again at the next login; false when it reads it again at the next start.</summary>
    public bool ReadAgainAtLogin { get; }

    /// <summary>
    ///     True while the last read of the file failed. A save is refused while it is true. A file can be read on one
    ///     thread and saved on another (the trust store saves on the handshake thread), so the flag is volatile.
    /// </summary>
    public bool IsUnreadable => UnreadableFlag;

    private volatile bool UnreadableFlag;

    /// <summary>
    ///     The name of the file whose read failed: this file, or the file that it takes the place of
    ///     (<see cref="RefuseSavesUntilRead" />). The notice names it, because the player must close the program that
    ///     holds that file.
    /// </summary>
    public string UnreadableFileName => UnreadableSource ?? FileName;

    private volatile string? UnreadableSource;

    //the refusal of a save was logged since the last read
    private volatile bool RefusalLogged;

    /// <summary>True when the last read found no file. A file that cannot be read is not missing.</summary>
    public bool WasMissing { get; private set; }

    //one save at a time for this file: the saves share its temporary file
    private readonly Lock SaveGate = new();

    /// <summary>
    ///     Raised when a save does not go through, with why: <see cref="SaveResult.Unreadable" /> (the last read failed,
    ///     so the save was refused) or <see cref="SaveResult.Failed" /> (the write failed: another program holds the file,
    ///     or it is denied). One time for each file path in a session. It can be raised on any thread that saves. An event
    ///     with no listener is not counted, so subscribe before the first save (<c>Program.cs</c> starts
    ///     <c>SaveNotices</c>).
    /// </summary>
    public static event Action<GuardedFile, SaveResult>? NotSaved;

    /// <summary>
    ///     Reads the file through <see cref="DataDiagnostics.Try" />. A missing file gives <paramref name="empty" /> and
    ///     sets <see cref="WasMissing" />. A file that cannot be read gives <paramref name="empty" /> and is marked
    ///     unreadable.
    /// </summary>
    /// <remarks>
    ///     The read opens the file, and only a file that is not found is missing. <see cref="File.Exists" /> is also false
    ///     when the check fails (a folder that is denied), so a file that a check could not see loaded as missing, the read
    ///     succeeded with the defaults, and the next save wrote them over the player's file.
    /// </remarks>
    public T Read<T>(Func<string, T> read, T empty)
    {
        var value = empty;
        var missing = false;
        var ok = DataDiagnostics.Try(
            () =>
            {
                try
                {
                    value = read(Path);
                } catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
                {
                    missing = true;
                }
            }, $"read {FileName}");

        //a read that finds no file does not end a legacy refusal: the legacy file is still not taken into this one
        if (!(ok && missing && (UnreadableSource is not null)))
        {
            UnreadableFlag = !ok;
            UnreadableSource = null;
            RefusalLogged = false;
        }

        WasMissing = ok && missing;

        return value;
    }

    /// <summary>
    ///     Reads the file as JSON. A missing file and a file that cannot be read give null, as <see cref="Read{T}" /> does.
    ///     JSON that does not parse gives null, and the file is copied to <c>&lt;name&gt;.bad</c> (<see cref="MarkCorrupt" />).
    /// </summary>
    public T? ReadJson<T>(JsonSerializerOptions options) where T : class
    {
        if (Read(File.ReadAllText, (string?)null) is not { } text)
            return null;

        try
        {
            return JsonSerializer.Deserialize<T>(text, options);
        } catch (JsonException ex)
        {
            MarkCorrupt(ex.Message);

            return null;
        }
    }

    /// <summary>Saves <paramref name="value" /> as JSON (<see cref="Save(Action{string})" />).</summary>
    public SaveResult SaveJson<T>(T value, JsonSerializerOptions options) => SaveText(JsonSerializer.Serialize(value, options));

    /// <summary>Saves <paramref name="text" /> as the file (<see cref="SaveText(Action{TextWriter})" />).</summary>
    public SaveResult SaveText(string text) => SaveText(writer => writer.Write(text));

    /// <summary>Saves <paramref name="lines" />, one line each (<see cref="SaveText(Action{TextWriter})" />).</summary>
    public SaveResult SaveLines(IEnumerable<string> lines)
        => SaveText(
            writer =>
            {
                foreach (var line in lines)
                    writer.WriteLine(line);
            });

    /// <summary>
    ///     Saves the text that <paramref name="write" /> writes (<see cref="Save(Action{string})" />), in UTF-8 with no
    ///     byte order mark, and makes the folder when it is not there. Half an emoji is written as U+FFFD. Save a text
    ///     file through these methods, not through <see cref="Save(Action{string})" />, whose writer chooses its encoding.
    /// </summary>
    public SaveResult SaveText(Action<TextWriter> write)
        => Save(
            path =>
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);

                using var writer = new StreamWriter(path, false, TextEncoding);
                write(writer);
            });

    /// <summary>
    ///     Refuses each save of the file, as a failed read does: the file is missing, and the legacy file that it takes the
    ///     place of was not taken into it (the legacy <c>Darkages.cfg</c> of <c>brigid.cfg</c>). A save of the defaults
    ///     would make the file, and the client would not try the legacy file again. Only for a legacy file that the client
    ///     tries again: at each start, or at each login for a character file (a legacy character file that the import could
    ///     not copy). A read that finds no file keeps the refusal; a read of the file ends it.
    /// </summary>
    /// <param name="source">The name or path of the legacy file, as the player can find it.</param>
    public void RefuseSavesUntilRead(string source)
    {
        UnreadableFlag = true;
        UnreadableSource = source;
        DataDiagnostics.Log?.Invoke($"[data] {FileName} is not saved this session: the legacy {source} was not taken into it, and it is tried again at the next {(ReadAgainAtLogin ? "login" : "start")}");
    }

    /// <summary>
    ///     The caller read the file but could not parse it, and uses its defaults. The file is copied to
    ///     <c>&lt;name&gt;.bad</c> (one copy, the newest), so the player's contents are kept, and the next save can write
    ///     the defaults. When the copy fails, the file is marked unreadable, because the file is then the one copy.
    /// </summary>
    public void MarkCorrupt(string reason)
    {
        var badPath = Path + ".bad";

        if (DataDiagnostics.Try(() => File.Copy(Path, badPath, true), $"copy {FileName} to {FileName}.bad"))
            DataDiagnostics.Log?.Invoke($"[data] {FileName} could not be parsed ({reason}); the defaults load, and {FileName}.bad holds the file");
        else
        {
            UnreadableFlag = true;
            DataDiagnostics.Log?.Invoke($"[data] {FileName} could not be parsed ({reason}), and no copy could be made; its save is refused");
        }
    }

    /// <summary>The suffix of the file that a save writes before it replaces the file.</summary>
    public const string TEMP_SUFFIX = ".tmp";

    /// <summary>
    ///     Writes the file through <see cref="DataDiagnostics.Try" />, unless the last read of it failed. A save that is
    ///     refused or whose write fails logs and raises <see cref="NotSaved" />. <paramref name="write" /> writes to the
    ///     path that it is given, a file beside the target that then replaces the target, so a write that fails part way
    ///     keeps the old file.
    /// </summary>
    public SaveResult Save(Action<string> write) => Save(write, static (temp, target) => File.Move(temp, target, overwrite: true));

    /// <param name="write">Writes the file to the path that it is given.</param>
    /// <param name="move">Moves the written file over the target; the tests give a move that fails for a moment.</param>
    internal SaveResult Save(Action<string> write, Action<string, string> move)
    {
        if (IsUnreadable)
        {
            //a file that saves at each change (the hotbar at each wheel notch) logs its refusal once
            if (!RefusalLogged)
            {
                RefusalLogged = true;
                DataDiagnostics.Log?.Invoke($"[data] did not save {FileName}: the last read of it failed");
            }

            RaiseNotSaved(SaveResult.Unreadable);

            return SaveResult.Unreadable;
        }

        //the write goes to a file beside the target, which then replaces the target, so a write that fails part way
        //leaves the old file as it was. Two threads can save one file (the trust store saves on the game loop and on the
        //connect task), and they share the temporary file, so one save at a time
        using (SaveGate.EnterScope())
            if (WriteThroughTemp(Path, write, move, $"save {FileName}"))
                return SaveResult.Saved;

        RaiseNotSaved(SaveResult.Failed);

        return SaveResult.Failed;
    }

    /// <summary>
    ///     Writes <paramref name="target" /> through <c>&lt;target&gt;.tmp</c>: <paramref name="write" /> writes the temporary
    ///     file, which <paramref name="move" /> then moves over the target (tried again while a virus scanner holds it; a
    ///     move that does not replace a file fails each try when the target is there), so a write that fails part way keeps
    ///     the old file. A failure is logged, the temporary file is deleted, and the
    ///     result is false. Raises no <see cref="NotSaved" />: that is for <see cref="Save(Action{string})" />.
    /// </summary>
    internal static bool WriteThroughTemp(string target, Action<string> write, Action<string, string> move, string what)
    {
        var temp = target + TEMP_SUFFIX;

        if (DataDiagnostics.TryWrite(
                () =>
                {
                    write(temp);
                    MoveOver(temp, target, move);
                }, what))
            return true;

        DataDiagnostics.Try(() => File.Delete(temp), $"delete {System.IO.Path.GetFileName(temp)}");

        return false;
    }

    /// <summary>The tries of the move over the file, which a virus scanner or a search indexer can hold for a moment.</summary>
    internal const int MOVE_TRIES = 3;

    private const int MOVE_RETRY_MS = 50;

    //a program that opens the new file just after the write (a virus scanner, the search indexer) makes the move fail
    //for a moment; the last failure goes on to the caller
    private static void MoveOver(string temp, string target, Action<string, string> move)
    {
        for (var tries = 1; ; tries++)
            try
            {
                move(temp, target);

                return;
            } catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && (tries < MOVE_TRIES))
            {
                Thread.Sleep(MOVE_RETRY_MS);
            }
    }

    private void RaiseNotSaved(SaveResult result)
    {
        if (NotSaved is null)
            return;

        using (NoticeGate.EnterScope())
            if (!Noticed.Add(Path))
                return;

        NotSaved?.Invoke(this, result);
    }
}
