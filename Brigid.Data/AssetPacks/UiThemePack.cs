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
///     back; a pack whose <c>theme.json</c> cannot be read is not made, and the registry skips it. Decoded
///     <see cref="SKImage" /> results must be disposed by the caller.
/// </summary>
public sealed class UiThemePack : AssetPack
{
    public const string THEME_ENTRY_NAME = "theme.json";

    public UiTheme Theme { get; }

    /// <summary>
    ///     None. Themes are alternatives, not layers: one theme is active, and it never takes a part from another theme,
    ///     so two installed themes share no key and give no overlap warning.
    /// </summary>
    public override IEnumerable<string> CoverageKeys => [];

    internal UiThemePack(ZipArchive archive, AssetPackManifest manifest)
        : base(archive, manifest)
    {
        void Warn(string message) => DataDiagnostics.Log?.Invoke($"[asset-pack] ui_theme '{manifest.PackId}': {message}");

        UiTheme? theme = null;

        var read = ReadEntry(THEME_ENTRY_NAME, out var bytes);

        //the registry skips a pack whose constructor throws, as it skips one whose manifest it cannot read; an empty theme
        //would show the flat look for the session with no word why
        if (read == PackRead.Unreadable)
            throw new IOException($"ui_theme '{manifest.PackId}' cannot read {THEME_ENTRY_NAME}");

        if (read == PackRead.Found)
            theme = UiTheme.Parse(Encoding.UTF8.GetString(bytes!), Warn);
        else
            Warn($"no {THEME_ENTRY_NAME}; every role uses the flat look");

        Theme = theme ?? UiTheme.Empty;
    }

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
