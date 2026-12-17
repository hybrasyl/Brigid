using System.Collections.Concurrent;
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
    Failed,

    /// <summary>
    ///     Nothing was written: a save only while the file is missing (<see cref="GuardedFile.SaveJsonIfMissing{T}" />)
    ///     found a file that another client wrote, and that file stays. Nothing failed, so no notice is raised.
    /// </summary>
    Kept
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
        => SessionFiles.GetOrAdd(path, static (p, d) => new GuardedFile(p, d, readAgainAtLogin: false), description);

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
    public bool IsUnreadable => ReadFailed || (UnreadableSource is not null);

    //the last read of this file failed (or a corrupt file could not be kept); the next read decides again
    private volatile bool ReadFailed;

    /// <summary>
    ///     The name of the file whose read failed: this file, or the file that it takes the place of
    ///     (<see cref="RefuseSavesUntilRead" />). The notice names it, because the player must close the program that
    ///     holds that file.
    /// </summary>
    public string UnreadableFileName => ReadFailed ? FileName : UnreadableSource ?? FileName;

    //the legacy file that this file waits for (RefuseSavesUntilRead): only a read of this file or EndRefusal ends it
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

        //only a read of the file ends a legacy refusal: after a read that fails or finds no file, the legacy file is still
        //not taken into this one
        ReadFailed = !ok;

        if (ok && !missing)
            UnreadableSource = null;

        RefusalLogged = false;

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

    /// <summary>
    ///     Saves <paramref name="value" /> as JSON only while the file is missing: a file that another client wrote after the
    ///     read stays, and the result is <see cref="SaveResult.Kept" /> (a move of a legacy file into the place of a missing
    ///     file).
    /// </summary>
    public SaveResult SaveJsonIfMissing<T>(T value, JsonSerializerOptions options)
        => SaveText(writer => writer.Write(JsonSerializer.Serialize(value, options)), ifMissing: true);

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
    ///     byte order mark (<see cref="ThroughTemp.FileText" />). Half an emoji is written as U+FFFD. Save a text
    ///     file through these methods, not through <see cref="Save(Action{string})" />, whose writer chooses its encoding.
    /// </summary>
    public SaveResult SaveText(Action<TextWriter> write) => SaveText(write, ifMissing: false);

    private SaveResult SaveText(Action<TextWriter> write, bool ifMissing)
        => Save(
            path =>
            {
                using var writer = new StreamWriter(path, false, ThroughTemp.FileText);
                write(writer);
            }, ifMissing ? ThroughTemp.MoveIfMissing : ThroughTemp.Replace, ifMissing);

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
        UnreadableSource = source;
        DataDiagnostics.Log?.Invoke($"[data] {FileName} is not saved this session: the legacy {source} was not taken into it, and it is tried again at the next {(ReadAgainAtLogin ? "login" : "start")}");
    }

    /// <summary>
    ///     Ends a refusal of <see cref="RefuseSavesUntilRead" />: the legacy file was read now, and its contents go into this
    ///     file at the next save. A refusal of a failed read of this file stays.
    /// </summary>
    public void EndRefusal()
    {
        if (UnreadableSource is null)
            return;

        UnreadableSource = null;
        RefusalLogged = false;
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
            ReadFailed = true;
            DataDiagnostics.Log?.Invoke($"[data] {FileName} could not be parsed ({reason}), and no copy could be made; its save is refused");
        }
    }

    /// <summary>
    ///     Writes the file through <see cref="ThroughTemp" />, unless the last read of it failed. A save that is refused or
    ///     whose write fails logs and raises <see cref="NotSaved" />. <paramref name="write" /> writes to the path that it is
    ///     given, a file beside the target that then replaces the target, so a write that fails part way keeps the old file.
    /// </summary>
    public SaveResult Save(Action<string> write) => Save(write, ThroughTemp.Replace);

    /// <param name="write">Writes the file to the path that it is given.</param>
    /// <param name="move">Moves the written file over the target; the tests give a move that fails for a moment.</param>
    internal SaveResult Save(Action<string> write, Action<string, string> move) => Save(write, move, false);

    /// <param name="ifMissing">
    ///     <paramref name="move" /> does not replace a file, and a file that is there is <see cref="SaveResult.Kept" />.
    /// </param>
    private SaveResult Save(Action<string> write, Action<string, string> move, bool ifMissing)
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

        //two threads can save one file (the trust store saves on the game loop and on the connect task), and they share
        //the temporary file of this process, so one save at a time
        using (SaveGate.EnterScope())
        {
            if (ThroughTemp.Write(Path, write, move, $"save {FileName}"))
                return SaveResult.Saved;

            if (ifMissing && File.Exists(Path))
                return SaveResult.Kept;
        }

        RaiseNotSaved(SaveResult.Failed);

        return SaveResult.Failed;
    }

    /// <summary>
    ///     Lets the next save of this file that does not go through raise <see cref="NotSaved" /> again: a file of one
    ///     character, at the end of its session, because the player logs in again to try it.
    /// </summary>
    public void ForgetNotice()
    {
        using (NoticeGate.EnterScope())
            Noticed.Remove(Path);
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
