#region
using System.IO.Compression;
using System.Text;
using SkiaSharp;
#endregion

namespace Brigid.Data.AssetPacks;

/// <summary>
///     A UI theme pack backed by a <c>.datf</c> ZIP archive. <c>theme.json</c> at the archive root names each art part,
///     colour and font by role (see <see cref="UiTheme" />); the part images are PNG or WebP entries. Primitive controls
///     that opt in to the theme draw these parts and fall back to their flat look for a role the pack does not supply.
///     A pack with no <c>theme.json</c>, or one that does not parse, registers with an empty theme, so every role falls
///     back. A pack whose <c>theme.json</c> cannot be read now also registers with an empty theme, and reads it again
///     after its retry time (<see cref="ReadThemeAgainIfDue" />, BRIG-227), so a theme that the player selected shows the
///     flat look meanwhile and never another theme. Decoded <see cref="SKImage" /> results must be disposed by the caller.
/// </summary>
public sealed class UiThemePack : AssetPack
{
    public const string THEME_ENTRY_NAME = "theme.json";

    private readonly MissedKeys<string> ThemeMisses;

    public UiTheme Theme { get; private set; }

    /// <summary>
    ///     None. Themes are alternatives, not layers: one theme is active, and it never takes a part from another theme,
    ///     so two installed themes share no key and give no overlap warning.
    /// </summary>
    public override IEnumerable<string> CoverageKeys => [];

    internal UiThemePack(ZipArchive archive, AssetPackManifest manifest, Func<long>? clock = null)
        : base(archive, manifest)
    {
        ThemeMisses = new MissedKeys<string>(clock);
        Theme = ReadTheme();
    }

    /// <summary>
    ///     Reads <c>theme.json</c> again when its last read could not reach the pack and its retry time ended. True when
    ///     the theme then changed, so the caller drops what it made from the empty theme. A hit is one count check.
    /// </summary>
    public bool ReadThemeAgainIfDue()
    {
        if ((ThemeMisses.Count == 0) || !ThemeMisses.IsDue(THEME_ENTRY_NAME))
            return false;

        var theme = ReadTheme();

        if (ReferenceEquals(theme, UiTheme.Empty))
            return false;

        Theme = theme;

        return true;
    }

    //the theme of theme.json, else the empty theme; a read that cannot reach the pack waits for its retry time
    private UiTheme ReadTheme()
    {
        var read = ReadEntry(THEME_ENTRY_NAME, out var bytes);
        ThemeMisses.Note(THEME_ENTRY_NAME, read);

        switch (read)
        {
            case PackRead.Found:
                return UiTheme.Parse(Encoding.UTF8.GetString(bytes!), Warn) ?? UiTheme.Empty;
            case PackRead.Unreadable:
                Warn($"{THEME_ENTRY_NAME} cannot be read now; every role uses the flat look until it reads");

                return UiTheme.Empty;
            default:
                Warn($"no {THEME_ENTRY_NAME}; every role uses the flat look");

                return UiTheme.Empty;
        }
    }

    private void Warn(string message) => DataDiagnostics.Log?.Invoke($"[asset-pack] ui_theme '{Manifest.PackId}': {message}");

    /// <summary>
    ///     Gets the part for <paramref name="role" /> and decodes its image. A role that the theme does not have, or whose
    ///     entry is absent or does not decode, is <see cref="PackRead.Missing" />; when the result is not
    ///     <see cref="PackRead.Found" />, the caller draws its flat look and <paramref name="part" /> is null.
    /// </summary>
    public PackRead ReadPartImage(string role, out UiThemePart? part, out SKImage? image)
    {
        image = null;

        if (!Theme.Parts.TryGetValue(role, out part))
            return PackRead.Missing;

        var read = ReadImage(part.File, out image);

        if (read == PackRead.Found)
            return read;

        DataDiagnostics.Log?.Invoke(read == PackRead.Unreadable
            ? $"[asset-pack] ui_theme '{Manifest.PackId}': part '{role}' entry '{part.File}' cannot be read now"
            : $"[asset-pack] ui_theme '{Manifest.PackId}': part '{role}' entry '{part.File}' is absent or does not decode");
        part = null;

        return read;
    }

    /// <summary>Reads the raw bytes of the font for <paramref name="role" />, for example <c>title</c>.</summary>
    public PackRead ReadFontBytes(string role, out byte[]? bytes)
    {
        bytes = null;

        return Theme.Fonts.TryGetValue(role, out var file) ? ReadEntry(file, out bytes) : PackRead.Missing;
    }
}
