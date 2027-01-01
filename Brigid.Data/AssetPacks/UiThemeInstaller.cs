#region
using System.IO.Compression;
using System.Text.Json;
using Brigid.Data.Utilities;
#endregion

namespace Brigid.Data.AssetPacks;

/// <summary>Checks the bytes of a font. False, with the reason, for a font that the client must not load.</summary>
public delegate bool ThemeFontCheck(ReadOnlySpan<byte> bytes, out string problem);

/// <summary>
///     A theme file that <see cref="UiThemeInstaller.Prepare" /> read: a checked copy that waits in the themes folder, or
///     the reason that the file cannot be installed, as a text for the player.
/// </summary>
public sealed record PreparedTheme(string? TempPath, AssetPackManifest? Manifest, string? Problem)
{
    /// <summary>A file that cannot be installed, for the reason <paramref name="problem" />.</summary>
    public static PreparedTheme Refused(string problem) => new(null, null, problem);
}

/// <summary>
///     Installs a <c>ui_theme</c> pack that the player gives into <see cref="AppPaths.ThemesDir" /> (BRIG-133). The work
///     has two steps. <see cref="Prepare" /> can run on any thread: it copies the file and checks the copy, so a change of
///     the source after the check changes nothing. <see cref="Install" /> runs on the game thread, because the registry
///     does: it gives the copy its name and registers it. No entry of the archive is written to the disk, so a path in the
///     archive cannot leave the folder. A file that is refused changes nothing.
/// </summary>
public static class UiThemeInstaller
{
    /// <summary>The largest theme file that the client installs. A real theme has 2 to 7 MB.</summary>
    internal const long MAX_FILE_BYTES = 64L * 1024 * 1024;

    //not a .datf, so the start never registers a copy that did not complete
    private const string TEMP_PREFIX = "install-";
    private static readonly TimeSpan TempAge = TimeSpan.FromHours(1);

    /// <summary>Copies the file at <paramref name="sourcePath" /> to <paramref name="themesDir" /> and checks the copy.</summary>
    public static PreparedTheme Prepare(string sourcePath, string themesDir, ThemeFontCheck checkFont)
    {
        var name = TextCut.To(Path.GetFileName(sourcePath), 60);
        var temp = Path.Combine(themesDir, $"{TEMP_PREFIX}{Guid.NewGuid():N}{ThroughTemp.TEMP_EXTENSION}");
        var keep = false;

        try
        {
            FileStream source;

            try
            {
                source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return Refused("The file cannot be read.", ex.Message);
            }

            using (source)
            {
                Directory.CreateDirectory(themesDir);
                DeleteOldTemps(themesDir);

                if (!TryCopy(source, temp))
                    return Refused($"The file is larger than {MAX_FILE_BYTES / (1024 * 1024)} MB.");
            }

            using var archive = ZipFile.OpenRead(temp);

            if (AssetPackRegistry.ReadManifest(archive, out var problem) is not { } manifest)
                return Refused("The file is not a theme.", problem);

            if (manifest.ContentType != AssetPackRegistry.UI_THEME)
                return Refused("The file is an asset pack of another kind, not a theme.", manifest.ContentType);

            if (manifest.SchemaVersion > AssetPackRegistry.SUPPORTED_SCHEMA_VERSION)
                return Refused("The theme needs a newer version of Brigid.");

            if (AssetPackRegistry.GetManifestRejection(manifest) is { } rejection)
                return Refused($"Its manifest is not valid: it {TextCut.To(rejection, 200)}.");

            using var pack = new UiThemePack(archive, manifest);

            if (pack.FindProblem(checkFont) is { } themeProblem)
                return Refused($"The theme is not complete. {themeProblem}");

            keep = true;

            return new PreparedTheme(temp, manifest, null);
        } catch (Exception ex) when (ex is InvalidDataException or JsonException or NotSupportedException)
        {
            return Refused("The file is not a theme.", ex.Message);
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Refused("The file cannot be copied to the themes folder.", ex.Message);
        } finally
        {
            if (!keep)
                Delete(temp);
        }

        PreparedTheme Refused(string reason, string? detail = null)
        {
            DataDiagnostics.Log?.Invoke($"[theme-install] refused '{sourcePath}': {reason} {detail}");

            return PreparedTheme.Refused($"{name} cannot be installed. {reason}");
        }
    }

    /// <summary>
    ///     Installs a theme that passed <see cref="Prepare" />, and registers it. Null when it is installed; else the reason
    ///     for the player, and the copy is deleted. A theme with an id that is installed is refused: the player removes the
    ///     old one first.
    /// </summary>
    public static string? Install(PreparedTheme theme, string assetsDir, string themesDir)
    {
        if (theme is not { TempPath: { } temp, Manifest: { } manifest })
            return theme.Problem;

        var shown = TextCut.To(manifest.DisplayName, 60);

        if (AssetPackRegistry.FindPack(manifest.PackId) is not null)
            return Refused(AssetPackRegistry.IsPlayerTheme(manifest.PackId)
                ? $"{shown} is installed already. Remove it first to install this file."
                : $"{shown} is installed already.");

        //a pack that came after this client started has the id at the next start
        if (AssetPackRegistry.ScanPacks(assetsDir, themesDir)
                             .Find(other => string.Equals(other.PackId, manifest.PackId, StringComparison.OrdinalIgnoreCase)) is { } taken)
            return Refused(taken.ContentType == AssetPackRegistry.UI_THEME
                ? $"{shown} is installed already. Start Brigid again to see it."
                : $"{shown} has the pack_id of another asset pack, {TextCut.To(taken.DisplayName, 60)}.");

        if (MoveToFreeName(temp, themesDir, FileNames.ToSafeName(manifest.PackId)) is not { } path)
            return Refused($"{shown} cannot be saved in the themes folder.");

        if (!AssetPackRegistry.RegisterPlayerTheme(path))
        {
            Delete(path);

            return $"{shown} cannot be loaded.";
        }

        DataDiagnostics.Log?.Invoke($"[theme-install] installed '{manifest.PackId}' as '{path}'");

        return null;

        string Refused(string reason)
        {
            Delete(temp);

            return reason;
        }
    }

    //a file that is there is never replaced: it can be a pack that the registry refused, which is still the player's
    private static string? MoveToFreeName(string temp, string themesDir, string name)
    {
        for (var number = 1; number <= 100; number++)
        {
            var path = Path.Combine(themesDir, number == 1 ? $"{name}.datf" : $"{name}-{number}.datf");

            if (File.Exists(path))
                continue;

            if (DataDiagnostics.Try(() => ThroughTemp.MoveOver(temp, path, ThroughTemp.MoveIfMissing), $"move the theme to {path}"))
                return path;

            //another failure than a name that another client just took: a new name does not help
            if (!File.Exists(path))
                return null;
        }

        return null;
    }

    //false when the source is larger than the limit; the length of a file can change, so the copy counts too
    private static bool TryCopy(Stream source, string target)
    {
        if (source.Length > MAX_FILE_BYTES)
            return false;

        using var copy = new FileStream(target, FileMode.CreateNew, FileAccess.Write);
        var buffer = new byte[81920];
        var total = 0L;
        int read;

        while ((read = source.Read(buffer)) > 0)
        {
            total += read;

            if (total > MAX_FILE_BYTES)
                return false;

            copy.Write(buffer, 0, read);
        }

        return true;
    }

    //a client that stopped during an install leaves its copy
    private static void DeleteOldTemps(string themesDir)
    {
        foreach (var path in Directory.EnumerateFiles(themesDir, $"{TEMP_PREFIX}*{ThroughTemp.TEMP_EXTENSION}"))
            if (DateTime.UtcNow - File.GetLastWriteTimeUtc(path) > TempAge)
                Delete(path);
    }

    private static void Delete(string path) => DataDiagnostics.Try(() => File.Delete(path), $"delete {path}");
}
