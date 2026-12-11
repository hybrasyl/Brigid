#region
using Brigid.Data;
using Brigid.Data.AssetPacks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SkiaSharp;
#endregion

namespace Brigid.Rendering;

/// <summary>
///     Draws the cursor (BRIG-217): the part of the active <c>ui_theme</c> pack for a cursor role
///     (<see cref="ThemeRoles.CursorPointer" />, <see cref="ThemeRoles.CursorHand" />), else Brigid's own image
///     (<see cref="BuiltInArt" />). It reads no legacy art, so the cursor shows from the launcher on.
///     <para>
///         A cursor draws at its own size: a theme part at the size of its image at the theme's density, at most
///         <see cref="MAX_SIZE" /> logical px, and the built-in art at <see cref="BUILT_IN_SIZE" /> logical px. Its hotspot, the
///         point on the pointer position, is the part's <c>hotspot</c> in <c>theme.json</c>; with none,
///         <see cref="ScanHotspot" /> finds it from the image. A theme part that is too large, has no visible pixel or does not
///         draw gives Brigid's own cursor. Like a theme part, the cursor is composited at its native pixel size and drawn with
///         the inverse of the pass scale, at the exact pointer position, so it is sharp and moves by native pixels. It keeps
///         its shape in a window that is not 4:3. Call only from the UI thread.
///     </para>
/// </summary>
public static class CursorArt
{
    /// <summary>The size of Brigid's own cursor images, in logical px.</summary>
    internal const int BUILT_IN_SIZE = 16;

    /// <summary>The largest theme cursor, in logical px on each axis. A larger part is not used.</summary>
    internal const int MAX_SIZE = 64;

    //the hotspot of each built-in image, in logical px: the tip of the pointer and the tip of the index finger. These are
    //points of the SVG sources in Resources/BuiltIn/src, which have a 16-unit grid; a test checks them against the PNGs
    private static readonly Dictionary<string, Vector2> BuiltInHotspots = new(StringComparer.OrdinalIgnoreCase)
    {
        [ThemeRoles.CursorPointer] = new Vector2(1.5f, 1.5f),
        [ThemeRoles.CursorHand] = new Vector2(7f, 1.5f)
    };

    //the logical size and the hotspot of each theme cursor, or null for a part that is not usable, for the pack in
    //PartLayoutPack; a change of theme empties it
    private static readonly Dictionary<string, (Vector2 Size, Vector2 Hotspot)?> PartLayouts = new(StringComparer.OrdinalIgnoreCase);
    private static UiThemePack? PartLayoutPack;

    /// <summary>
    ///     Draws the cursor for <paramref name="role" /> with its hotspot on <paramref name="pointer" />, in logical
    ///     coordinates with the fractional part. Call in a batch of the native UI pass, where the transform scales logical
    ///     space to the window. Returns false, and draws nothing, when there is no art for the role; the caller then shows
    ///     the system cursor.
    /// </summary>
    public static bool TryDraw(SpriteBatch spriteBatch, string role, Vector2 pointer)
    {
        var (scaleX, scaleY) = FontEngine.Instance.NativeScale;

        if (!TryGetLayout(role, out var size, out var hotspot, out var fromTheme))
            return false;

        if (TryDrawAt(spriteBatch, role, fromTheme, pointer, size, hotspot, scaleX, scaleY))
            return true;

        //a theme part that does not composite gives Brigid's own cursor
        return fromTheme
               && TryGetBuiltInLayout(role, out size, out hotspot)
               && TryDrawAt(spriteBatch, role, false, pointer, size, hotspot, scaleX, scaleY);
    }

    /// <summary>
    ///     The native pixel rectangle of a cursor of logical <paramref name="size" /> whose <paramref name="hotspot" /> is on
    ///     <paramref name="pointer" />. The pointer goes to native pixels at the scale of each axis, as the hit tests do; the
    ///     cursor itself has one scale, the smaller of the two, so that it keeps its shape in a maximized window that is not
    ///     4:3. A half pixel rounds up, so the cursor moves by even steps. Internal for the tests.
    /// </summary>
    internal static Rectangle NativeBounds(Vector2 pointer, Vector2 size, Vector2 hotspot, float scaleX, float scaleY)
    {
        var scale = MathF.Min(scaleX, scaleY);

        return new Rectangle(
            RoundHalfUp(pointer.X * scaleX - hotspot.X * scale),
            RoundHalfUp(pointer.Y * scaleY - hotspot.Y * scale),
            RoundHalfUp(size.X * scale),
            RoundHalfUp(size.Y * scale));
    }

    /// <summary>
    ///     The hotspot that a cursor image with no <c>hotspot</c> gets: the first pixel that is not fully transparent, from
    ///     the top row down and from left to right in a row. A pointer gets the tip of its arrow, and a hand that points up
    ///     gets the tip of its finger. Null for an image with no visible pixel. <paramref name="alpha" /> holds one byte for
    ///     each pixel, row by row. Internal for the tests.
    /// </summary>
    internal static SKPointI? ScanHotspot(ReadOnlySpan<byte> alpha, int width)
    {
        if (width <= 0)
            return null;

        for (var i = 0; i < alpha.Length; i++)
            if (alpha[i] != 0)
                return new SKPointI(i % width, i / width);

        return null;
    }

    /// <summary>
    ///     The logical size and hotspot of a theme cursor part: the image at <paramref name="density" />, and the part's
    ///     hotspot (held inside the image), else the scan of the image. Null, with a log line, for a part that cannot be a
    ///     cursor: its pixels do not decode, it has no visible pixel, or it is larger than <see cref="MAX_SIZE" />. Internal
    ///     for the tests.
    /// </summary>
    internal static (Vector2 Size, Vector2 Hotspot)? PartLayout(string role, UiThemePart part, SKImage image, float density)
    {
        var size = new Vector2(image.Width / density, image.Height / density);

        if ((size.X > MAX_SIZE) || (size.Y > MAX_SIZE))
            return Unusable(role, $"is {size.X} by {size.Y} logical px; the largest cursor is {MAX_SIZE} by {MAX_SIZE}");

        if (!TryScanImage(image, out var found))
            return Unusable(role, "does not decode");

        if (found is not { } scanned)
            return Unusable(role, "has no visible pixel");

        var hotspot = part.Hotspot is { } given
            ? new SKPointI(Math.Clamp(given.X, 0, image.Width - 1), Math.Clamp(given.Y, 0, image.Height - 1))
            : scanned;

        return (size, new Vector2(hotspot.X / density, hotspot.Y / density));
    }

    /// <summary>
    ///     The logical size and hotspot of the cursor for <paramref name="role" />: the theme part when the active theme has
    ///     a usable one (<paramref name="fromTheme" />), else the built-in image. False when there is neither. Internal for
    ///     the tests.
    /// </summary>
    internal static bool TryGetLayout(string role, out Vector2 size, out Vector2 hotspot, out bool fromTheme)
    {
        if (GetPartLayout(role) is { } layout)
        {
            (size, hotspot) = layout;
            fromTheme = true;

            return true;
        }

        fromTheme = false;

        return TryGetBuiltInLayout(role, out size, out hotspot);
    }

    private static bool TryGetBuiltInLayout(string role, out Vector2 size, out Vector2 hotspot)
    {
        size = new Vector2(BUILT_IN_SIZE);

        if (BuiltInArt.Has(role) && BuiltInHotspots.TryGetValue(role, out hotspot))
            return true;

        hotspot = default;

        return false;
    }

    private static bool TryDrawAt(
        SpriteBatch spriteBatch,
        string role,
        bool fromTheme,
        Vector2 pointer,
        Vector2 size,
        Vector2 hotspot,
        float scaleX,
        float scaleY)
    {
        var native = NativeBounds(pointer, size, hotspot, scaleX, scaleY);

        if ((native.Width <= 0) || (native.Height <= 0))
            return false;

        //the texture has one scale on both axes, as NativeBounds gives it
        var scale = MathF.Min(scaleX, scaleY);

        var texture = fromTheme
            ? ThemeArt.GetPartTexture(role, native.Width, native.Height, scale, scale)
            : BuiltInArt.GetTexture(role, native.Width, native.Height);

        if (texture is null)
            return false;

        spriteBatch.Draw(
            texture,
            new Vector2(native.X / scaleX, native.Y / scaleY),
            null,
            Color.White,
            0f,
            Vector2.Zero,
            new Vector2(1f / scaleX, 1f / scaleY),
            SpriteEffects.None,
            0f);

        return true;
    }

    private static (Vector2 Size, Vector2 Hotspot)? GetPartLayout(string role)
    {
        var pack = AssetPackRegistry.GetUiThemePack();

        if (pack is null)
            return null;

        if (!ReferenceEquals(pack, PartLayoutPack))
        {
            PartLayouts.Clear();
            PartLayoutPack = pack;
        }

        if (PartLayouts.TryGetValue(role, out var layout))
            return layout;

        layout = ThemeArt.TryGetPartSource(role, out var part, out var image, out var density) ? PartLayout(role, part, image, density) : null;
        PartLayouts[role] = layout;

        return layout;
    }

    private static (Vector2 Size, Vector2 Hotspot)? Unusable(string role, string problem)
    {
        DataDiagnostics.Log?.Invoke($"[asset-pack] ui_theme cursor part '{role}' {problem}; Brigid's own cursor shows");

        return null;
    }

    //the ScanHotspot of the image's alpha; false when the pixels do not decode
    private static bool TryScanImage(SKImage image, out SKPointI? hotspot)
    {
        hotspot = null;
        var info = new SKImageInfo(image.Width, image.Height, SKColorType.Alpha8, SKAlphaType.Premul);

        using var bitmap = new SKBitmap(info);
        using var pixmap = bitmap.PeekPixels();

        if (!image.ReadPixels(pixmap, 0, 0))
            return false;

        hotspot = ScanHotspot(bitmap.GetPixelSpan(), image.Width);

        return true;
    }

    private static int RoundHalfUp(float value) => (int)MathF.Floor(value + 0.5f);
}
