#region
using System.Diagnostics;
using Brigid.Data;
using Brigid.Data.AssetPacks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SkiaSharp;
#endregion

namespace Brigid.Rendering;

/// <summary>
///     Draws the art parts of the active <c>ui_theme</c> pack at native resolution, the same way <see cref="FontEngine" />
///     draws glyphs. The UI pass scales the 640×480 layout to the window with point sampling, so a high-resolution image
///     drawn in a logical rectangle is point-sampled down and looks jagged. Instead, a part is composited with SkiaSharp
///     at the native pixel size of its rectangle, and drawn with the inverse of the pass scale, so one texel lands on one
///     screen pixel.
///     <para>
///         Every draw method returns false when no theme pack is installed or the pack has no usable part for the role.
///         The caller then draws its flat look. Call only from the UI thread.
///     </para>
/// </summary>
public static class ThemeArt
{
    //each role, native size and pass scale is one entry; the bound covers a busy themed screen at two pass scales
    private const int MAX_CACHED_TEXTURES = 256;

    //the live textures stay below this; a full-window part at 3840×2160 is about 33 MB. During a resize, the sizes that
    //the cache evicts wait for dispose too, and EndFrame lets them go when they are over this
    private const long MAX_CACHED_BYTES = 256L * 1024 * 1024;

    private static Func<long> Now = static () => Environment.TickCount64;

    //the part and image of each role of CachedPack, or null for a role with no usable part. A read that could not reach
    //the pack is tried again after its retry time (BRIG-227), and a part that then reads drops the textures of its role
    private static readonly PackArtCache<string, SourcePart> Sources = new(
        ReadSource,
        static _ => null,
        static source => source.Image.Dispose(),
        static () => Now(),
        OnSourceReplaced,
        StringComparer.OrdinalIgnoreCase);

    //the title font of a pack whose read could not reach it, tried again after its retry time
    private static readonly MissedKeys<string> FontMisses = new(static () => Now());

    private static readonly ThemeTextureCache<(string Role, int Width, int Height, float ScaleX, float ScaleY), Texture2D> Textures =
        new(MAX_CACHED_TEXTURES,
            MAX_CACHED_BYTES,
            static texture => (long)texture.Width * texture.Height * 4,
            static () => Environment.TickCount64,
            static texture => texture.Dispose());

    private static UiThemePack? CachedPack;

    //the pack whose fonts EnsureThemeFonts applied, or NoPack when it applied "no pack"; null until the first call
    private static readonly object NoPack = new();
    private static object? FontsAppliedFor;

    /// <summary>
    ///     Steps when the parts of the theme change: at a change of theme, and when a part that could not be read reads
    ///     (BRIG-227). A cache of what a caller made from a part (the layout of a cursor) is made again when it changes.
    /// </summary>
    public static int Generation { get; private set; }

    /// <summary>The number of textures in the cache, null ones too. Internal for the tests.</summary>
    internal static int CachedTextureCount => Textures.Count;

    /// <summary>The clock of the retry times. Null restores the real clock. Internal for the tests.</summary>
    internal static void SetClockForTests(Func<long>? clock) => Now = clock ?? (static () => Environment.TickCount64);

    /// <summary>
    ///     Gets the theme colour for <paramref name="role" />, for example <c>text</c>. It is premultiplied, as the batch takes
    ///     its colours, so a translucent colour is not too bright.
    /// </summary>
    public static bool TryGetColor(string role, out Color color)
    {
        color = default;

        if (AssetPackRegistry.GetUiThemePack()?.Theme.Colors.TryGetValue(role, out var skColor) != true)
            return false;

        color = Color.FromNonPremultiplied(skColor.Red, skColor.Green, skColor.Blue, skColor.Alpha);

        return true;
    }

    /// <summary>
    ///     Gets the widest nine-slice inset of a part in logical pixels, as <see cref="ThemeLayout.LayoutSliceBorder" />
    ///     gives it: clamped to the image, and at most <see cref="ThemeLayout.MAX_SLICE_BORDER" />. A frame's border art
    ///     is that wide, so content inside the frame keeps clear of it. False with no theme, for a part with no slice, and
    ///     for a part whose image is absent or does not decode, because that part draws the flat look.
    /// </summary>
    public static bool TryGetSliceBorder(string role, out int border)
    {
        var sliced = TryGetSliceInsets(role, out var insets);
        border = sliced ? ThemeLayout.Widest(insets) : 0;

        return sliced;
    }

    /// <summary>
    ///     Gets the four logical insets of the border art of a sliced part (<see cref="ThemeLayout.LayoutSliceInsets" />).
    ///     False when the active theme has no part for <paramref name="role" />, or does not slice it.
    /// </summary>
    public static bool TryGetSliceInsets(string role, out SKRectI insets)
    {
        insets = SKRectI.Empty;

        if (ActivePack() is not { } pack || GetSource(role) is not { Part.Slice: { } slice } source)
            return false;

        insets = ThemeLayout.LayoutSliceInsets(slice, source.Image.Width, source.Image.Height, pack.Theme.Density);

        return true;
    }

    /// <summary>
    ///     True when the installed theme has a part for <paramref name="role" /> whose image entry is present and
    ///     decodes. A part that could not be read is read again here
    ///     after its retry time (BRIG-227).
    /// </summary>
    public static bool HasPart(string role) => (ActivePack() is not null) && (GetSource(role) is not null);

    /// <summary>
    ///     Call once at the end of each frame, after the last sprite batch ends. A texture that the cache evicted before
    ///     then is no longer in a batch, so when the textures that wait for dispose are over the memory budget, they go
    ///     at once.
    /// </summary>
    public static void EndFrame() => Textures.EndFrame();

    /// <summary>
    ///     Draws the part for <paramref name="role" /> into a logical rectangle, clipped to <paramref name="clip" />. When
    ///     the theme has no usable part for the role, it draws <paramref name="fallbackRole" /> instead (for example
    ///     <c>button.normal</c> for a missing <c>button.hover</c>). Call from the native UI pass, where the batch transform
    ///     scales logical space to the window. Returns false, and draws nothing, when neither role is usable.
    /// </summary>
    public static bool TryDraw(
        SpriteBatch spriteBatch,
        string role,
        Rectangle bounds,
        Rectangle clip,
        string? fallbackRole = null,
        Color? tint = null)
    {
        var (scaleX, scaleY) = FontEngine.Instance.NativeScale;
        var native = ThemeLayout.ToNative(bounds, scaleX, scaleY);

        if ((native.Width <= 0) || (native.Height <= 0))
            return false;

        var texture = GetPartTexture(role, native.Width, native.Height, scaleX, scaleY);

        if (texture is null && fallbackRole is not null)
            texture = GetPartTexture(fallbackRole, native.Width, native.Height, scaleX, scaleY);

        if (texture is null)
            return false;

        DrawNative(spriteBatch, texture, native, clip, scaleX, scaleY, tint);

        return true;
    }

    /// <summary>
    ///     Draws a texture that was composited at the native size of <paramref name="native" />, clipped to the logical
    ///     <paramref name="clip" />, with the inverse of the pass scale, so one texel lands on one screen pixel.
    /// </summary>
    internal static void DrawNative(
        SpriteBatch spriteBatch,
        Texture2D texture,
        Rectangle native,
        Rectangle clip,
        float scaleX,
        float scaleY,
        Color? tint = null)
    {
        var visible = Rectangle.Intersect(native, ThemeLayout.ToNative(clip, scaleX, scaleY));

        if ((visible.Width <= 0) || (visible.Height <= 0))
            return;

        var source = new Rectangle(visible.X - native.X, visible.Y - native.Y, visible.Width, visible.Height);

        spriteBatch.Draw(
            texture,
            new Vector2(visible.X / scaleX, visible.Y / scaleY),
            source,
            tint ?? Color.White,
            0f,
            Vector2.Zero,
            new Vector2(1f / scaleX, 1f / scaleY),
            SpriteEffects.None,
            0f);
    }

    /// <summary>
    ///     Gives <see cref="FontEngine" /> the theme's <c>button</c> font for the texts of the buttons and the tabs (none
    ///     when the theme has none), and its <c>title</c> font as the display face, or restores the shipped face when the
    ///     theme has none or its font does not load. Runs once for each theme pack; later calls return at once,
    ///     except when the read of the font could not reach the pack: the shipped face then shows, and the font is read
    ///     again after its retry time (BRIG-227). Call it from an update, not from a draw: a new face bumps
    ///     <see cref="FontEngine.Generation" />.
    /// </summary>
    public static void EnsureThemeFonts()
        => EnsureThemeFonts(
            static bytes => FontEngine.Instance.SetDisplayFont(bytes),
            static bytes => FontEngine.Instance.SetThemeButtonFont(bytes));

    /// <summary>
    ///     <see cref="EnsureThemeFonts()" /> with the setters of the display face and the button face, which give false for a font
    ///     that does not load. Internal for the tests.
    /// </summary>
    internal static void EnsureThemeFonts(Func<byte[]?, bool> setDisplayFont, Func<byte[]?, bool>? setButtonFont = null)
    {
        var pack = AssetPackRegistry.GetUiThemePack();
        var applied = (object?)pack ?? NoPack;
        var samePack = ReferenceEquals(FontsAppliedFor, applied);

        if (!samePack)
            FontMisses.Clear();

        EnsureThemeFont(pack, samePack, ThemeRoles.TitleFont, setDisplayFont);

        if (setButtonFont is not null)
            EnsureThemeFont(pack, samePack, ThemeRoles.ButtonFont, setButtonFont);

        FontsAppliedFor = applied;
    }

    private static void EnsureThemeFont(UiThemePack? pack, bool samePack, string role, Func<byte[]?, bool> setFont)
    {
        if (samePack && !FontMisses.IsDue(role))
            return;

        byte[]? bytes = null;
        var read = pack?.ReadFontBytes(role, out bytes) ?? PackRead.Missing;

        FontMisses.Note(role, read);

        if (read == PackRead.Unreadable)
            DataDiagnostics.Log?.Invoke($"[asset-pack] ui_theme '{pack!.Manifest.PackId}': font '{role}' cannot be read now; using the shipped face");

        if ((read == PackRead.Found) && bytes is not null)
        {
            if (!setFont(bytes))
            {
                DataDiagnostics.Log?.Invoke($"[asset-pack] ui_theme '{pack!.Manifest.PackId}': font '{role}' does not load; using the shipped face");
                setFont(null);
            }
        }
        //on the same pack, a read again that gives no font sets no face: the first read set the shipped face, and a new
        //face bumps the font generation
        else if (!samePack)
            setFont(null);
    }

    /// <summary>
    ///     Gets the part for <paramref name="role" /> of the active theme, its decoded image and the theme's density, for a
    ///     caller that sizes the part from its image (the cursor). False when the theme has no usable part. A part that
    ///     could not be read is read again here after its retry time, and <see cref="Generation" /> then steps. Do not
    ///     dispose the image: the cache holds it until the theme changes.
    /// </summary>
    internal static bool TryGetPartSource(string role, out UiThemePart part, out SKImage image, out float density)
    {
        part = null!;
        image = null!;
        density = UiTheme.DEFAULT_DENSITY;

        if (ActivePack() is not { } pack || GetSource(role) is not { } source)
            return false;

        (part, image, density) = (source.Part, source.Image, pack.Theme.Density);

        return true;
    }

    /// <summary>
    ///     The part for <paramref name="role" /> composited at a native size for the pass scale, from the cache, or null when
    ///     the active theme has no usable part. The texture belongs to the cache; draw it in this frame only.
    /// </summary>
    /// <remarks>
    ///     The part of a role that has Brigid's own art (<see cref="BuiltInArt" />: a cursor, an icon) is null too when its
    ///     visible pixels are lost at that size, so that art draws in its place (BRIG-217). A part whose image has no visible
    ///     pixel is drawn, so a theme can hide an icon.
    /// </remarks>
    internal static Texture2D? GetPartTexture(string role, int width, int height, float scaleX, float scaleY)
    {
        var pack = ActivePack();

        if (pack is null)
            return null;

        //a part that could not be read is read again here after its retry time, before the texture lookup: the cache can
        //hold the null texture of that read, and a part that reads drops the textures of its role
        if (Sources.HasWaiting)
            GetSource(role);

        //a static make: a draw that finds its texture in the cache makes no closure
        return Textures.GetOrCreate(
            (role, width, height, scaleX, scaleY),
            pack,
            static (key, themePack) => MakeTexture(themePack, key.Role, key.Width, key.Height, key.ScaleX, key.ScaleY));
    }

    private static Texture2D? MakeTexture(UiThemePack pack, string role, int width, int height, float scaleX, float scaleY)
    {
        using var composite = CompositePart(pack, role, width, height, scaleX, scaleY);

        return composite is null ? null : TextureConverter.ToTexture2D(composite);
    }

    /// <summary>
    ///     The part for <paramref name="role" /> of the active theme composited at a native size, as the texture cache
    ///     uploads it, or null when it cannot be drawn (see <see cref="GetPartTexture" />). Internal for the tests.
    /// </summary>
    internal static SKImage? CompositeActivePart(string role, int width, int height, float scaleX, float scaleY)
        => ActivePack() is { } pack ? CompositePart(pack, role, width, height, scaleX, scaleY) : null;

    //the part composited at a native size, or null
    private static SKImage? CompositePart(UiThemePack pack, string role, int width, int height, float scaleX, float scaleY)
    {
        var source = GetSource(role);

        if (source is null)
            return null;

        var theme = pack.Theme;

        var composite = Composite(
            source.Part,
            source.Image,
            width,
            height,
            scaleX / theme.Density,
            scaleY / theme.Density,
            source.Part.Filter ?? theme.Filter);

        if (composite is null)
        {
            DataDiagnostics.Log?.Invoke($"[asset-pack] ui_theme '{pack.Manifest.PackId}': part '{role}' cannot be drawn at {width}x{height}");

            return null;
        }

        //a role that has Brigid's own art (a cursor, an icon) shows that art when the art of its part is lost at this size.
        //A part with no visible pixel in its image hides the art on purpose, and stays
        if (BuiltInArt.Has(role) && !HasVisiblePixel(composite) && HasVisiblePixel(source.Image))
        {
            DataDiagnostics.Log?.Invoke($"[asset-pack] ui_theme '{pack.Manifest.PackId}': part '{role}' has no visible pixel at {width}x{height}");
            composite.Dispose();

            return null;
        }

        return composite;
    }

    //the active theme pack, or null. A change of theme empties the caches first, also a change to no theme, so the art of
    //the old theme does not stay in memory. A theme.json that reads after a read that could not reach the pack is a new
    //theme too, and its fonts are applied again at the next update
    private static UiThemePack? ActivePack()
    {
        var pack = AssetPackRegistry.GetUiThemePack();

        var readAgain = pack?.ReadThemeAgainIfDue() == true;

        if (readAgain || !ReferenceEquals(pack, CachedPack))
            ResetForPack(pack);

        if (readAgain)
            FontsAppliedFor = null;

        return pack;
    }

    //the source of a role of the active pack; call after ActivePack, which sets CachedPack
    private static SourcePart? GetSource(string role) => Sources.Get(role);

    private static PackRead ReadSource(string role, out SourcePart? source)
    {
        source = null;
        Debug.Assert(ReferenceEquals(CachedPack, AssetPackRegistry.GetUiThemePack()), "a source is read after ActivePack");

        if (CachedPack is not { } pack)
            return PackRead.Missing;

        var read = pack.ReadPartImage(role, out var part, out var image);

        if (read == PackRead.Found)
            source = new SourcePart(part!, image!);

        return read;
    }

    //a part that reads after a read that could not reach the pack: the next get makes the textures of its role again, the
    //null ones too, and a layout that checks the generation is made again
    private static void OnSourceReplaced(string role, SourcePart? _)
    {
        Textures.RemoveWhere(key => string.Equals(key.Role, role, StringComparison.OrdinalIgnoreCase));
        Generation++;
    }

    //a source is read only while a texture or a cursor layout is made, and the layout keeps only the size and the hotspot,
    //so the sources can go at once; textures wait out the delay
    private static void ResetForPack(UiThemePack? pack)
    {
        Textures.Clear();
        Sources.Clear();
        CachedPack = pack;
        Generation++;
    }

    /// <summary>
    ///     Composites one part at the output size. <paramref name="artScaleX" /> and <paramref name="artScaleY" /> are
    ///     output pixels for each art pixel; they size the nine-slice insets. Null when SkiaSharp cannot make a surface of
    ///     that size.
    /// </summary>
    internal static SKImage? Composite(
        UiThemePart part,
        SKImage image,
        int width,
        int height,
        float artScaleX,
        float artScaleY,
        UiThemeFilter filter = UiThemeFilter.Linear)
    {
        var info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);

        if (surface is null)
            return null;

        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        if (part.Slice is { } insets)
            DrawNineSlice(canvas, image, insets, part.Tile, width, height, artScaleX, artScaleY, filter);
        else
            DrawFitted(canvas, image, part.Fit, width, height, filter);

        return surface.Snapshot();
    }

    private static void DrawNineSlice(
        SKCanvas canvas,
        SKImage image,
        SKRectI insets,
        bool tile,
        int width,
        int height,
        float artScaleX,
        float artScaleY,
        UiThemeFilter filter)
    {
        //the layout clamps the insets in the same way (ThemeLayout.LayoutSliceBorder), so the border that it keeps clear
        //is the border that the draw makes
        insets = ThemeLayout.ClampInsets(insets, image.Width, image.Height);

        var destinationInsets = ThemeLayout.ScaleInsets(insets, artScaleX, artScaleY);

        var patches = ThemeLayout.NineSlice(image.Width, image.Height, insets, width, height, destinationInsets);
        using var paint = new SKPaint();
        paint.IsAntialias = false;

        foreach (var patch in patches)
        {
            //each piece is cut from the art before any reduction, and is reduced on its own: a linear sample across a slice
            //line, at the reduction or at the draw, would blend in the neighbouring piece and show a seam, and the rounded
            //insets of a reduced image can take all of a middle that is narrower than the density
            var piece = image.Subset(SKRectI.Round(patch.Source));

            if (piece is null)
                continue;

            //the subset of the whole image is the image itself, which the source cache holds (a slice of 0 on each side)
            using var ownedPiece = ReferenceEquals(piece, image) ? null : piece;

            var drawScaleX = patch.Destination.Width / patch.Source.Width;
            var drawScaleY = patch.Destination.Height / patch.Source.Height;

            //an edge or the centre can shrink when the part enlarges, so each piece takes the filter of its own scale
            if (!tile || patch.IsCorner)
            {
                //reduce the piece first when it shrinks a lot, so it is filtered, not sampled
                using var reducedPiece = Reduce(piece, drawScaleX, drawScaleY, out _, out _);
                var drawn = reducedPiece ?? piece;

                DrawScaled(
                    canvas,
                    drawn,
                    new SKRect(0, 0, drawn.Width, drawn.Height),
                    patch.Destination,
                    filter,
                    drawScaleX,
                    drawScaleY,
                    paint);

                continue;
            }

            //an edge or the centre of a tiled part repeats its piece at the art scale along each axis that it repeats on,
            //starting at the piece's top left. Across its width an edge scales to its rounded inset, as its corners do, and
            //clamps, and it samples as they do: at the art scale a fractional inset showed a part of the next tile there, and a
            //seam at the corner. In a window that is not 4:3 the scale can shrink on one axis and enlarge on the other: the
            //piece then shrinks on its axis first and repeats 1:1 on it, so the nearest sampler repeats no column (the period
            //is in whole pixels)
            var axisScaleX = patch.RepeatsX ? artScaleX : drawScaleX;
            var axisScaleY = patch.RepeatsY ? artScaleY : drawScaleY;
            using var reducedTile = Reduce(piece, axisScaleX, axisScaleY, out var reducedScaleX, out var reducedScaleY);
            var tilePiece = reducedTile ?? piece;
            var tileScaleX = axisScaleX / reducedScaleX;
            var tileScaleY = axisScaleY / reducedScaleY;
            using var shrunk = ShrinkOneAxis(tilePiece, filter, axisScaleX, axisScaleY, tileScaleX, tileScaleY);
            var tileImage = shrunk ?? tilePiece;

            //the axis that shrank repeats 1:1, also when its size rounded to the same number: a second scale loses a line
            var matrix = SKMatrix.CreateScale(
                                     shrunk is not null && (axisScaleX < 1f) ? 1f : tileScaleX,
                                     shrunk is not null && (axisScaleY < 1f) ? 1f : tileScaleY)
                                 .PostConcat(SKMatrix.CreateTranslation(patch.Destination.Left, patch.Destination.Top));

            using var shader = tileImage.ToShader(
                patch.RepeatsX ? SKShaderTileMode.Repeat : SKShaderTileMode.Clamp,
                patch.RepeatsY ? SKShaderTileMode.Repeat : SKShaderTileMode.Clamp,
                shrunk is null ? SamplingFor(filter, axisScaleX, axisScaleY) : NearestSampling,
                matrix);
            using var tilePaint = new SKPaint();
            tilePaint.Shader = shader;
            canvas.DrawRect(patch.Destination, tilePaint);
        }
    }

    private static readonly SKSamplingOptions NearestSampling = new(SKFilterMode.Nearest, SKMipmapMode.None);

    /// <summary>
    ///     Draws <paramref name="source" /> of <paramref name="image" /> into <paramref name="destination" />, with the sampling
    ///     of a draw at <paramref name="scaleX" /> by <paramref name="scaleY" /> (<see cref="SamplingFor" />). One sampler serves
    ///     both axes, so a nearest draw of a whole image that shrinks on one axis and enlarges on the other (a stretched part,
    ///     or an edge of a control narrower than its art) would be blurred across the axis that enlarges. Such an image first
    ///     shrinks on its axis (<see cref="ShrinkOneAxis" />), and the nearest draw then only enlarges it.
    /// </summary>
    private static void DrawScaled(
        SKCanvas canvas,
        SKImage image,
        SKRect source,
        SKRect destination,
        UiThemeFilter filter,
        float scaleX,
        float scaleY,
        SKPaint paint)
    {
        if ((source == new SKRect(0, 0, image.Width, image.Height))
            && ShrinkOneAxis(image, filter, scaleX, scaleY, destination.Width / source.Width, destination.Height / source.Height) is { } shrunk)
        {
            using (shrunk)
                canvas.DrawImage(shrunk, new SKRect(0, 0, shrunk.Width, shrunk.Height), destination, NearestSampling, paint);

            return;
        }

        canvas.DrawImage(image, source, destination, SamplingFor(filter, scaleX, scaleY), paint);
    }

    /// <summary>
    ///     For a nearest draw at <paramref name="scaleX" /> by <paramref name="scaleY" /> that shrinks on one axis and enlarges
    ///     on the other: <paramref name="image" /> shrunk on that axis by its draw scale (<paramref name="drawScaleX" /> or
    ///     <paramref name="drawScaleY" />), with the filtered steps of <see cref="Scale" />. Null for every other draw, when the
    ///     draw does not shrink the image on that axis (a piece of reduced art that stretches), or when SkiaSharp cannot make
    ///     the image.
    /// </summary>
    private static SKImage? ShrinkOneAxis(SKImage image, UiThemeFilter filter, float scaleX, float scaleY, float drawScaleX, float drawScaleY)
    {
        if ((filter != UiThemeFilter.Nearest) || ((scaleX < 1f) == (scaleY < 1f)) || ((scaleX < 1f ? drawScaleX : drawScaleY) >= 1f))
            return null;

        return scaleX < 1f
            ? Scale(image, Math.Max(1, (int)MathF.Round(image.Width * drawScaleX)), image.Height)
            : Scale(image, image.Width, Math.Max(1, (int)MathF.Round(image.Height * drawScaleY)));
    }

    private static void DrawFitted(SKCanvas canvas, SKImage image, UiThemeFit fit, int width, int height, UiThemeFilter filter)
    {
        var source = fit == UiThemeFit.Cover
            ? ThemeLayout.CoverSource(image.Width, image.Height, width, height)
            : new SKRect(0, 0, image.Width, image.Height);

        var destination = fit == UiThemeFit.Contain
            ? ThemeLayout.ContainDestination(image.Width, image.Height, width, height)
            : new SKRect(0, 0, width, height);

        using var reduced = Reduce(
            image,
            destination.Width / source.Width,
            destination.Height / source.Height,
            out var reducedScaleX,
            out var reducedScaleY);

        //a fit that is not a cover draws all of the image: its source is the whole reduced image, exactly, so DrawScaled
        //finds a whole image (a scaled float can be an ulp off)
        if (reduced is not null)
            source = fit == UiThemeFit.Cover
                ? new SKRect(source.Left * reducedScaleX, source.Top * reducedScaleY, source.Right * reducedScaleX, source.Bottom * reducedScaleY)
                : new SKRect(0, 0, reduced.Width, reduced.Height);

        using var paint = new SKPaint();
        DrawScaled(canvas, reduced ?? image, source, destination, filter, destination.Width / source.Width, destination.Height / source.Height, paint);
    }

    /// <summary>
    ///     Scales all of <paramref name="image" /> to <paramref name="width" /> × <paramref name="height" />, as a part with the
    ///     stretch fit: the halving steps of <see cref="Reduce" />, then one linear draw. The town map of the Map window uses it
    ///     (BRIG-202). Null when SkiaSharp cannot make a surface of that size.
    /// </summary>
    internal static SKImage? Scale(SKImage image, int width, int height)
    {
        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));

        if (surface is null)
            return null;

        surface.Canvas.Clear(SKColors.Transparent);
        DrawFitted(surface.Canvas, image, UiThemeFit.Stretch, width, height, UiThemeFilter.Linear);

        return surface.Snapshot();
    }

    /// <summary>
    ///     The sampling of the last draw of a part, at <paramref name="scaleX" /> by <paramref name="scaleY" /> output pixels
    ///     for each pixel that it draws from. <see cref="UiThemeFilter.Nearest" /> keeps the pixels of art that the draw
    ///     enlarges; a draw that shrinks the art filters, because a nearest sample skips source pixels, and a thin line can
    ///     then go away (BRIG-217). The halving steps of <see cref="Reduce" /> always filter. Internal for the tests.
    /// </summary>
    internal static SKSamplingOptions SamplingFor(UiThemeFilter filter, float scaleX, float scaleY)
        => new(
            (filter == UiThemeFilter.Nearest) && (scaleX >= 1f) && (scaleY >= 1f) ? SKFilterMode.Nearest : SKFilterMode.Linear,
            SKMipmapMode.None);

    /// <summary>The alpha of each pixel of <paramref name="image" />, row by row; null when its pixels do not decode.</summary>
    internal static byte[]? ReadAlpha(SKImage image)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(image.Width, image.Height, SKColorType.Alpha8, SKAlphaType.Premul));
        using var pixmap = bitmap.PeekPixels();

        return image.ReadPixels(pixmap, 0, 0) ? bitmap.GetPixelSpan().ToArray() : null;
    }

    /// <summary>True when <paramref name="image" /> has a pixel that is not fully transparent.</summary>
    internal static bool HasVisiblePixel(SKImage image) => ReadAlpha(image) is { } alpha && alpha.AsSpan().IndexOfAnyExcept((byte)0) >= 0;

    /// <summary>
    ///     Halves the image until the remaining scale on each axis is 0.5 or more. A bilinear sample at exactly half size
    ///     averages each 2×2 block, so the steps filter the image like a box filter, and the last draw does not skip
    ///     source pixels. Returns null when no step is necessary. The out values are the scale of the result relative to
    ///     the input.
    /// </summary>
    internal static SKImage? Reduce(SKImage image, float scaleX, float scaleY, out float reducedScaleX, out float reducedScaleY)
    {
        reducedScaleX = 1f;
        reducedScaleY = 1f;

        var (width, height) = ReducedSize(image.Width, image.Height, scaleX, scaleY);

        if ((width == image.Width) && (height == image.Height))
            return null;

        var current = image;
        SKImage? owned = null;

        while ((current.Width > width) || (current.Height > height))
        {
            var nextWidth = Math.Max(width, (current.Width + 1) / 2);
            var nextHeight = Math.Max(height, (current.Height + 1) / 2);

            var info = new SKImageInfo(nextWidth, nextHeight, SKColorType.Rgba8888, SKAlphaType.Premul);
            using var surface = SKSurface.Create(info);
            using var paint = new SKPaint();
            surface.Canvas.Clear(SKColors.Transparent);
            surface.Canvas.DrawImage(
                current,
                new SKRect(0, 0, current.Width, current.Height),
                new SKRect(0, 0, nextWidth, nextHeight),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None),
                paint);

            owned?.Dispose();
            owned = surface.Snapshot();
            current = owned;
        }

        reducedScaleX = (float)current.Width / image.Width;
        reducedScaleY = (float)current.Height / image.Height;

        return owned;
    }

    /// <summary>
    ///     The size that <see cref="Reduce" /> stops at: halve each axis while its remaining scale is below 0.5. Pure, so
    ///     it can be tested without SkiaSharp surfaces.
    /// </summary>
    internal static (int Width, int Height) ReducedSize(int width, int height, float scaleX, float scaleY)
    {
        while ((scaleX < 0.5f) && (width > 1))
        {
            var next = (width + 1) / 2;
            scaleX *= (float)width / next;
            width = next;
        }

        while ((scaleY < 0.5f) && (height > 1))
        {
            var next = (height + 1) / 2;
            scaleY *= (float)height / next;
            height = next;
        }

        return (width, height);
    }

    private sealed record SourcePart(UiThemePart Part, SKImage Image);
}
