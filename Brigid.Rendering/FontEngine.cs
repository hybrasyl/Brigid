#region
using System.Diagnostics;
using Brigid.Data;
using FontStashSharp;
using FontStashSharp.Interfaces;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Rendering;

/// <summary>
///     Text rendering backend built on FontStashSharp. Loads real TTFs and rasterizes glyphs on demand into a dynamic
///     atlas (anti-aliased, full Unicode coverage), replacing the legacy Dark Ages <c>.fnt</c> bitmap fonts.
///     <para>
///         Several selectable faces are loaded up front; the active one is chosen by <see cref="CycleFont" /> /
///         <see cref="SetActiveFont" /> and persisted by the client. Each face carries its own glyph cache and a
///         vertical offset that centers its line box in the legacy 12px layout band. Faces may ship optional
///         bold/italic variant files, selected per call via <see cref="FontStyle" /> (missing variants fall back to
///         the regular file); the styled draw/measure overloads also take an explicit pixel size, which is what
///         markdown rendering uses for headers and code spans.
///     </para>
///     <para>
///         The render pixel size is decoupled from the UI layout cell height (<see cref="TextRenderer.CHAR_HEIGHT" />):
///         layout positions lines on the 12px grid while glyphs rasterize at <see cref="RENDER_SIZE" /> (or native size
///         during the native pass). Optional CJK fallback faces are added to every face's <see cref="FontSystem" /> so
///         codepoints the primary lacks resolve automatically — what retires the legacy EUC-KR Korean path.
///     </para>
/// </summary>
public sealed class FontEngine : ITextMeasurer
{
    /// <summary>Pixel size faces are rasterized at for virtual-space layout. Visual glyph size; not the line grid.</summary>
    public const int RENDER_SIZE = 15;

    /// <summary>Floor for <see cref="LargestSizeFitting" />. Below this, text is legible only in principle.</summary>
    public const int MIN_AUTOFIT_SIZE = 8;

    /// <summary>
    ///     Default letter-spacing (tracking) in virtual px of a face, applied to all its text in both measurement and draw
    ///     so layout stays consistent. Negative tightens. A face can set its own (<see cref="FaceDef.Tracking" />).
    ///     Per-call <c>characterSpacing</c> (e.g. shrink-to-fit) stacks on top.
    /// </summary>
    public const float DEFAULT_TRACKING = -1f;

    private const string FONTS_DIR = "Content/Fonts";

    //the display face for titles, selected by FontStyle.Display. Not in FaceDefs: it is never a selectable UI face.
    internal const string DISPLAY_FONT_FILE = "UncialAntiqua-Regular.ttf";

    //representative glyphs spanning the real ink extent (tall caps/ascenders + deep descenders), measured once
    //per face to center its ink in the layout band. Content-independent; only the vertical extent is used.
    private const string VERTICAL_METRIC_PROBE = "AXhkbdfgjpqy";

    //selectable UI faces, cycled in order. The first is the default/required; later entries load only if present.
    //Bold/Italic/BoldItalic are optional style-variant files resolved via FontStyle; a missing variant falls back to
    //the regular file. IsMono marks the face FontStyle.Mono resolves to, independent of the active face.
    private static readonly FaceDef[] FaceDefs =
    [
        new("Noto Sans Mono", "NotoSansMono-Regular.ttf", Bold: "NotoSansMono-Bold.ttf", IsMono: true),
        new(
            "Anonymous Mono",
            "AnonymousPro-Regular.ttf",
            Bold: "AnonymousPro-Bold.ttf",
            Italic: "AnonymousPro-Italic.ttf",
            BoldItalic: "AnonymousPro-BoldItalic.ttf"),
        //IsIcon marks the face FontStyle.Icon resolves to. Keep Iosevka here: it carries the UI symbol glyphs the
        //other faces lack (e.g. the ↺ keybind-reset glyph), so FontStyle.Icon draws them with this face's own metrics.
        //The other faces get the same glyphs from it as a fallback (FallbackFonts).
        new("Iosevka Mono", "IosevkaCharonMono-Regular.ttf", IsIcon: true),
        new("Comic Shanns Mono", "ComicShannsMono-Regular.ttf"),
        //a pixel font: sharp at 15 px, its UiSize, where one font pixel is one screen pixel. Each glyph keeps one font
        //pixel of gap in its advance, and the default tracking takes that pixel away, so the letters would touch.
        new("Pixelzone", "Pixelzone-Regular.ttf", Tracking: 0f),
        new(
            "Ubuntu Mono",
            "UbuntuMono-Regular.ttf",
            Bold: "UbuntuMono-Bold.ttf",
            Italic: "UbuntuMono-Italic.ttf",
            BoldItalic: "UbuntuMono-BoldItalic.ttf"),
        //a narrow face whose letters keep about 0.7 px of side gap at its UiSize, so the default tracking made them
        //touch. It has no bold file.
        new("Xanh Mono", "XanhMono-Regular.ttf", Italic: "XanhMono-Italic.ttf", Tracking: 0f)
    ];

    //the regular file FontStyle.Icon resolves to, or null when no face is marked IsIcon. Exposed so the glyph-coverage
    //test follows the same selection the engine does, instead of hard-coding a filename that could drift out from
    //under IsIcon.
    internal static string? IconFaceFile => FaceDefs.FirstOrDefault(static d => d.IsIcon)?.File;

    /// <summary>The index of the selectable face named <paramref name="name" />, or -1.</summary>
    internal int IndexOfFont(string name) => Array.FindIndex(Faces, face => face.Name == name);

    //every file of every selectable face, the style variants too, for the glyph-coverage test
    internal static IEnumerable<string> FaceFiles =>
        FaceDefs.SelectMany(static d => new[] { d.File, d.Bold, d.Italic, d.BoldItalic }).OfType<string>();

    //fallback faces for codepoints the primaries lack, added to every face in this order. Loaded if present. Noto Sans
    //Mono and Iosevka ship, and come first: a face can lack a symbol of the client's own text (Comic Shanns has no ·,
    //and only Iosevka has ✓ and ↺). NotoEmoji is the MONOCHROME variable font (glyf outlines, default instance) —
    //FontStashSharp's rasterizer cannot read color tables (CBDT/COLR), so emoji render as line art tinted with the
    //text color.
    internal static readonly string[] FallbackFonts =
    [
        "NotoSansMono-Regular.ttf",
        "IosevkaCharonMono-Regular.ttf",
        "NotoSansCJK-Regular.ttf",
        "NotoSansKR-Regular.ttf",
        "NotoEmoji-Regular.ttf"
    ];

    private readonly Face[] Faces;
    private readonly ClippingFontRenderer Renderer = new();

    //index of the FontStyle.Mono face in Faces, or -1 when not loaded (Mono then falls back to the active face)
    private readonly int MonoIndex;

    //index of the FontStyle.Icon face in Faces, or -1 when not loaded (Icon then falls back to the active face)
    private readonly int IconIndex;

    private readonly FontSystemSettings Settings;
    private readonly byte[][] FallbackBytes;

    //the shipped display face, and the one in use: the shipped face, or a theme's replacement. Null when the shipped
    //file is absent and no theme supplies one; FontStyle.Display then falls back to the active face.
    private readonly Face? ShippedDisplayFace;
    private Face? DisplayFace;

    //the font system of the theme's display face, and of the one it replaced; see RetireThemeDisplay
    private FontSystem? ThemeDisplaySystem;
    private FontSystem? RetiredThemeDisplay;
    private int ActiveIndex;

    //virtual→native scale of the active draw pass. When both are 1 (the default), text is drawn into the 640×480
    //render target exactly as laid out. When the UI renders directly to the backbuffer under a Scale(sx,sy) transform,
    //these are set so glyphs rasterize at native pixel size and the per-glyph quad scale cancels the pass transform —
    //crisp text instead of a point-upscaled bitmap. Layout/measurement always stays in virtual (RENDER_SIZE) space.
    private float NativeScaleX = 1f;
    private float NativeScaleY = 1f;

    //persistent virtual→native scale used by measurement (unlike NativeScale, which is toggled only during the native
    //draw pass). UI text is always drawn at native size, so MeasureWidth must measure at that size — otherwise the
    //size-15 measured width diverges from the size-(15·scale) drawn width by a per-glyph amount that accumulates and
    //shows up as a right-edge buffer on right-aligned multi-glyph values. Set once per frame from the window ratio.
    private float LayoutScaleX = 1f;
    private float LayoutScaleY = 1f;

    public static FontEngine Instance { get; private set; } = null!;

    /// <summary>Number of selectable faces.</summary>
    public int FontCount => Faces.Length;

    /// <summary>Index of the active face (persisted by the client).</summary>
    public int ActiveFontIndex => ActiveIndex;

    /// <summary>Display name of the active face.</summary>
    public string ActiveFontName => Faces[ActiveIndex].Name;

    /// <summary>
    ///     Bumped whenever the active face or the layout scale changes, so cached text measurements/wraps can
    ///     invalidate.
    /// </summary>
    public int Generation { get; private set; }

    /// <summary>
    ///     Pixel size ordinary UI text draws at: the largest size at or below <see cref="RENDER_SIZE" /> whose glyph ink
    ///     fits the <see cref="TextRenderer.CHAR_HEIGHT" /> cell the Dark Ages layouts are built on (every prefab text
    ///     rect — stat fields, the zone name, the system-message bar — is exactly that tall).
    ///     <para>
    ///         This has to be per-face: at <see cref="RENDER_SIZE" /> Noto and Iosevka ink exactly 12px, but Anonymous
    ///         Pro inks 13 and Comic Shanns 16, so a single constant clipped their glyphs and let descenders (commas,
    ///         'p', 'g') escape onto the surrounding art.
    ///     </para>
    /// </summary>
    public int UiSize => Faces[ActiveIndex].UiSize;

    /// <summary>Glyph ink height (ascender to descender) of the active face at <paramref name="size" />.</summary>
    public int InkHeight(int size) => Faces[ActiveIndex].InkHeightFor(size);

    /// <summary>The active face's line height in pixels at <see cref="RENDER_SIZE" /> (virtual space).</summary>
    public int LineHeight => (int)MathF.Round(GetFont(RENDER_SIZE).LineHeight);

    private FontEngine(int initialIndex)
    {
        var dir = Path.Combine(AppContext.BaseDirectory, FONTS_DIR);

        var sources = new SharedFontSources();

        var settings = new FontSystemSettings
        {
            //match the premultiplied-alpha SpriteBatch pipeline the UI pass uses
            GlyphRenderResult = GlyphRenderResult.Premultiplied,
            FontLoader = sources
        };

        //read and parse each fallback once; every face's FontSystem gets the same source
        var fallbacks = new List<(string File, byte[] Bytes)>();

        foreach (var fallback in FallbackFonts)
        {
            var path = Path.Combine(dir, fallback);

            if (!File.Exists(path))
                continue;

            var bytes = File.ReadAllBytes(path);
            sources.Share(bytes);
            fallbacks.Add((fallback, bytes));
        }

        var faces = new List<Face>();
        var monoIndex = -1;
        var iconIndex = -1;

        foreach (var def in FaceDefs)
        {
            var path = Path.Combine(dir, def.File);

            if (!File.Exists(path))
                continue;

            var face = new Face(def.Name, LoadSystem(path), def.Tracking);

            //optional style variants — a missing file leaves the slot null and GetFont falls back to regular
            face.SetVariant(FontStyle.Bold, TryLoadSystem(def.Bold));
            face.SetVariant(FontStyle.Italic, TryLoadSystem(def.Italic));
            face.SetVariant(FontStyle.BoldItalic, TryLoadSystem(def.BoldItalic));

            //warm the band offset at the size this face will actually draw at, so the first draw doesn't pay the probe.
            //Not RENDER_SIZE: faces that ink taller than the layout cell (Anonymous Pro, Comic Shanns) draw smaller.
            face.VerticalOffsetFor(face.UiSize);

            if (def.IsMono && (monoIndex < 0))
                monoIndex = faces.Count;

            if (def.IsIcon && (iconIndex < 0))
                iconIndex = faces.Count;

            faces.Add(face);
        }

        FontSystem LoadSystem(string fontPath)
        {
            var system = new FontSystem(settings);
            system.AddFont(File.ReadAllBytes(fontPath));

            //a face is not its own fallback: a glyph that it lacks is not in the same file either
            foreach (var (file, bytes) in fallbacks)
                if (!file.Equals(Path.GetFileName(fontPath), StringComparison.OrdinalIgnoreCase))
                    system.AddFont(bytes);

            return system;
        }

        FontSystem? TryLoadSystem(string? file)
        {
            if (file is null)
                return null;

            var fontPath = Path.Combine(dir, file);

            return File.Exists(fontPath) ? LoadSystem(fontPath) : null;
        }

        if (faces.Count == 0)
            throw new FileNotFoundException($"No UI fonts found in {dir}");

        Faces = [.. faces];
        MonoIndex = monoIndex;
        IconIndex = iconIndex;
        ActiveIndex = Math.Clamp(initialIndex, 0, Faces.Length - 1);
        Settings = settings;
        FallbackBytes = [.. fallbacks.Select(static fallback => fallback.Bytes)];

        var displayPath = Path.Combine(dir, DISPLAY_FONT_FILE);
        ShippedDisplayFace = File.Exists(displayPath) ? new Face("Display", LoadSystem(displayPath), DEFAULT_TRACKING) : null;
        DisplayFace = ShippedDisplayFace;
    }

    /// <summary>
    ///     Replaces the display face (<see cref="FontStyle.Display" />) with a font from a theme pack, or restores the
    ///     shipped face when <paramref name="fontBytes" /> is null. Returns false, and keeps the current face, when the
    ///     bytes are not a font that can draw. Bumps <see cref="Generation" /> when the face changes.
    /// </summary>
    public bool SetDisplayFont(byte[]? fontBytes)
    {
        if (fontBytes is null)
        {
            if (ReferenceEquals(DisplayFace, ShippedDisplayFace))
                return true;

            DisplayFace = ShippedDisplayFace;
            RetireThemeDisplay(null);
            Generation++;

            return true;
        }

        if (!HasFontSignature(fontBytes))
        {
            DataDiagnostics.Log?.Invoke("[font] theme display font refused: the file has no TrueType or OpenType signature");

            return false;
        }

        //the parser reads the table directory through unsafe pointers, so a damaged file could read past the buffer and end
        //the process; the managed check refuses it first
        if (!FontFileCheck.TryValidate(fontBytes, out var problem))
        {
            DataDiagnostics.Log?.Invoke($"[font] theme display font refused: {problem}");

            return false;
        }

        var system = new FontSystem(Settings);

        //the bytes come from a pack, not from the client. The parser reports a damaged table only as a plain
        //Exception ("stbtt_InitFont failed"), so that is what is caught, around the parse alone.
        try
        {
            system.AddFont(fontBytes);
        } catch (Exception ex)
        {
            system.Dispose();
            DataDiagnostics.Log?.Invoke($"[font] theme display font refused: {ex.Message}");

            return false;
        }

        //measured before the fallback faces are added, so the probe uses the theme font's own glyphs
        if (system.GetFont(RENDER_SIZE).MeasureString("Hy").X <= 0)
        {
            system.Dispose();
            DataDiagnostics.Log?.Invoke("[font] theme display font refused: it has no width for Latin text");

            return false;
        }

        foreach (var bytes in FallbackBytes)
            system.AddFont(bytes);

        DisplayFace = new Face("Theme display", system, DEFAULT_TRACKING);
        RetireThemeDisplay(system);
        Generation++;

        return true;
    }

    //a replaced theme face keeps its glyph atlas until the next replacement, because a deferred sprite batch in this
    //frame can still draw from it. Themes change rarely, so at most one old face waits.
    private void RetireThemeDisplay(FontSystem? current)
    {
        RetiredThemeDisplay?.Dispose();
        RetiredThemeDisplay = ThemeDisplaySystem;
        ThemeDisplaySystem = current;
    }

    /// <summary>
    ///     True when <paramref name="bytes" /> start with a TrueType, OpenType or font-collection signature. A cheap check
    ///     before the parser, so a pack entry that is plainly not a font is refused without an exception.
    /// </summary>
    internal static bool HasFontSignature(ReadOnlySpan<byte> bytes)
        => (bytes.Length >= 4)
           && (bytes[..4].SequenceEqual((ReadOnlySpan<byte>)[0x00, 0x01, 0x00, 0x00])
               || bytes[..4].SequenceEqual("true"u8)
               || bytes[..4].SequenceEqual("OTTO"u8)
               || bytes[..4].SequenceEqual("ttcf"u8));

    public static void Initialize(int initialFontIndex = 0) => Instance = new FontEngine(initialFontIndex);

    /// <summary>Advances to the next face (wrapping) and returns its index. Bumps <see cref="Generation" />.</summary>
    public int CycleFont()
    {
        ActiveIndex = (ActiveIndex + 1) % Faces.Length;
        Generation++;

        return ActiveIndex;
    }

    /// <summary>
    ///     Selects a face by index (clamped to the valid range). Bumps <see cref="Generation" /> when the active face
    ///     actually changes so cached text measurements invalidate. Used to apply the persisted face at startup.
    /// </summary>
    public void SetActiveFont(int index)
    {
        var clamped = Math.Clamp(index, 0, Faces.Length - 1);

        if (clamped == ActiveIndex)
            return;

        ActiveIndex = clamped;
        Generation++;
    }

    /// <summary>
    ///     Sets the persistent virtual→native scale used by <see cref="MeasureWidth" /> so measured widths match what the
    ///     native text pass actually draws. Call once per frame with the window/virtual ratio (constant unless resized).
    ///     Bumps <see cref="Generation" /> when the scale actually changes — measured widths depend on it, so cached
    ///     measurements/wraps must invalidate on resize.
    /// </summary>
    public void SetLayoutScale(float scaleX, float scaleY)
    {
        if ((LayoutScaleX == scaleX) && (LayoutScaleY == scaleY))
            return;

        LayoutScaleX = scaleX;
        LayoutScaleY = scaleY;
        Generation++;
    }

    /// <summary>
    ///     The largest pixel size, at or below <see cref="UiSize" />, at which <paramref name="charCount" />
    ///     characters of the active face fit within <paramref name="availableWidth" />. Returns
    ///     <see cref="MIN_AUTOFIT_SIZE" /> when even that overflows, so a caller always gets a usable size.
    ///     <para>
    ///         The size ladder is coarse — several adjacent sizes routinely share one advance width, and there is no
    ///         size between the steps. Callers wanting slack should widen <paramref name="availableWidth" /> rather than
    ///         expect a fractional size.
    ///     </para>
    ///     <para>
    ///         Probes with 'M' so a proportional face (Pixelzone) is measured at its widest glyph and therefore under-
    ///         rather than over-estimates the fit. Measures through <see cref="MeasureWidth(string,
    ///         int, FontStyle)" /> so the answer is in the same space, tracking and layout scale included, that the
    ///         wrap and draw paths use — a fit computed any other way can disagree with where text actually breaks.
    ///     </para>
    /// </summary>
    public int LargestSizeFitting(int charCount, int availableWidth, float extraSpacing = 0f)
    {
        if ((charCount <= 0) || (availableWidth <= 0))
            return MIN_AUTOFIT_SIZE;

        var probe = new string('M', charCount);

        //start at UiSize, never above it — a wider box is no licence to clip glyphs out of the line cell
        for (var size = UiSize; size > MIN_AUTOFIT_SIZE; size--)
            if (MeasureWidth(probe, size, FontStyle.Regular, extraSpacing) <= availableWidth)
                return size;

        return MIN_AUTOFIT_SIZE;
    }

    /// <summary>Pixel width of <paramref name="text" /> as laid out by the font (single line, no color codes).</summary>
    public int MeasureWidth(string text) => MeasureWidth(text, UiSize, FontStyle.Regular);

    /// <summary>
    ///     Pixel width of <paramref name="text" /> at an explicit pixel size and style (single line, no color codes).
    /// </summary>
    public int MeasureWidth(string text, int size, FontStyle style = FontStyle.Regular)
        => MeasureWidth(text, size, style, 0f);

    /// <summary>
    ///     As <see cref="MeasureWidth(string, int, FontStyle)" />, with <paramref name="extraSpacing" /> stacked on top
    ///     of the face's tracking (<see cref="TrackingOf" />). Pass <c>-DEFAULT_TRACKING</c> to measure at the natural
    ///     advances of the faces with the default tracking — what autofit needs, since the default tracking is what
    ///     pushes glyph ink into collision.
    /// </summary>
    public int MeasureWidth(string text, int size, FontStyle style, float extraSpacing)
        => (int)MathF.Round(MeasureWidthExact(text, size, style, extraSpacing));

    /// <summary>
    ///     As <see cref="MeasureWidth(string, int, FontStyle, float)" />, unrounded. A sum of per-glyph widths must add
    ///     these: off 1x the native advances divide to half pixels, and rounding each one (to even) loses up to half a
    ///     pixel per glyph, so a summed line came out narrower than the same line measured whole and drawn.
    /// </summary>
    public float MeasureWidthExact(string text, int size, FontStyle style, float extraSpacing)
    {
        if (string.IsNullOrEmpty(text))
            return 0;

        size = Math.Max(1, size);
        var sanitized = SanitizeSurrogates(text);
        var (face, faceStyle) = Resolve(style);

        if ((LayoutScaleX == 1f) && (LayoutScaleY == 1f))
            return face.GetFont(faceStyle, size)
                       .MeasureString(sanitized, characterSpacing: face.Tracking + extraSpacing)
                       .X;

        //mirror the native draw: measure at the native pixel size with native-scaled tracking, then divide back into
        //virtual space. This is what makes the measured width equal the drawn width glyph-for-glyph.
        var nativeSize = Math.Max(1, (int)MathF.Round(size * LayoutScaleY));
        var nativeWidth = face.GetFont(faceStyle, nativeSize)
                              .MeasureString(sanitized, characterSpacing: (face.Tracking + extraSpacing) * LayoutScaleX)
                              .X;

        return nativeWidth / LayoutScaleX;
    }

    /// <summary>
    ///     The tracking in virtual px that <paramref name="style" /> draws with: the tracking of the face that it resolves
    ///     to. A sum of single-glyph widths adds it between the glyphs.
    /// </summary>
    public float TrackingOf(FontStyle style = FontStyle.Regular) => Resolve(style).Face.Tracking;

    /// <summary>The line height in virtual px of <paramref name="style" /> at pixel size <paramref name="size" />.</summary>
    public int GetLineHeight(int size, FontStyle style = FontStyle.Regular)
    {
        size = Math.Max(1, size);
        var (face, faceStyle) = Resolve(style);

        return (int)MathF.Round(face.GetFont(faceStyle, size).LineHeight);
    }

    /// <summary>
    ///     Sets the virtual→native scale for subsequent <see cref="DrawLine" /> calls. Pass <c>(1, 1)</c> to draw at
    ///     virtual resolution (into the render target); pass the window's backbuffer/virtual ratio to draw crisply at
    ///     native resolution under a matching <c>Scale(sx, sy)</c> SpriteBatch transform.
    /// </summary>
    public void SetNativeScale(float scaleX, float scaleY)
    {
        NativeScaleX = scaleX;
        NativeScaleY = scaleY;
    }

    /// <summary>The virtual→native scale of the active draw pass. <see cref="ThemeArt" /> draws art at this scale.</summary>
    internal (float X, float Y) NativeScale => (NativeScaleX, NativeScaleY);

    /// <summary>
    ///     Draws one line of text. <paramref name="clip" /> (when non-null) clips each glyph against the rectangle,
    ///     preserving the legacy per-glyph clipping used by scrolling labels and text-box selection.
    /// </summary>
    public void DrawLine(
        SpriteBatch spriteBatch,
        string text,
        Vector2 position,
        Color color,
        Rectangle? clip,
        float characterSpacing = 0f,
        FontStyle style = FontStyle.Regular,
        int? size = null)
    {
        if (string.IsNullOrEmpty(text))
            return;

        //legacy path: active face, line box centered in the 12px layout band. A style (e.g. bold) resolves to the
        //active face's variant while keeping that band centering, so styled and regular runs on the same baseline
        //align vertically. style defaults to Regular and size to RENDER_SIZE, so untyped callers are unchanged.
        var (face, faceStyle) = Resolve(style);
        var px = size ?? UiSize;
        var pos = new Vector2(position.X, position.Y + face.VerticalOffsetFor(px));

        DrawLineCore(spriteBatch, SanitizeSurrogates(text), pos, color, clip, face, faceStyle, px, characterSpacing);
    }

    /// <summary>
    ///     Draws one line of text at an explicit pixel size and style. Unlike the legacy overload, no line-band
    ///     vertical offset is applied — the caller owns line layout (positions are the top of the line box, spaced by
    ///     <see cref="GetLineHeight" />).
    /// </summary>
    public void DrawLine(
        SpriteBatch spriteBatch,
        string text,
        Vector2 position,
        Color color,
        Rectangle? clip,
        int size,
        FontStyle style,
        float characterSpacing = 0f)
    {
        if (string.IsNullOrEmpty(text))
            return;

        var (face, faceStyle) = Resolve(style);

        DrawLineCore(spriteBatch, SanitizeSurrogates(text), position, color, clip, face, faceStyle, Math.Max(1, size), characterSpacing);
    }

    /// <summary>
    ///     Whether a text draw with these scales is landing in the upscaled virtual target rather than the native pass.
    ///     <para>
    ///         <see cref="SetLayoutScale" /> is set once per frame from the window ratio and is therefore non-1 whenever
    ///         the window is not exactly the virtual resolution. <see cref="SetNativeScale" /> is set <em>only</em> for
    ///         the duration of the native pass. So "native is 1 while layout is not" means text is being rasterized at
    ///         640x480 and then point-upscaled — blurry beside the crisp UI. Both being 1 is the legitimate 1:1 window.
    ///     </para>
    ///     Pure and separate from the draw path so it can be tested without a graphics device.
    /// </summary>
    internal static bool IsUpscaledTextDraw(float nativeScaleX, float nativeScaleY, float layoutScaleX, float layoutScaleY)
        => (nativeScaleX == 1f) && (nativeScaleY == 1f) && ((layoutScaleX != 1f) || (layoutScaleY != 1f));

    private void DrawLineCore(
        SpriteBatch spriteBatch,
        string sanitized,
        Vector2 position,
        Color color,
        Rectangle? clip,
        Face face,
        FontStyle style,
        int size,
        float characterSpacing)
    {
        //catches a text draw that has slipped back into the virtual render target. The stats readout sat there for a
        //long time unnoticed because blurriness is easy to stop seeing; this makes it fail loudly in dev instead.
        Debug.Assert(
            !IsUpscaledTextDraw(NativeScaleX, NativeScaleY, LayoutScaleX, LayoutScaleY),
            "text drawn outside the native pass — it will be point-upscaled with the world and render blurry. "
            + "Draw it from IScreen.DrawNative (or ChaosGame's native layer) instead.");

        Renderer.SpriteBatch = spriteBatch;
        Renderer.Clip = clip;

        if (NativeScaleX == 1f && NativeScaleY == 1f)
        {
            face.GetFont(style, size)
                .DrawText(Renderer, sanitized, position, color, 0f, Vector2.Zero, null, 0f, characterSpacing + face.Tracking);

            return;
        }

        //native-resolution pass: rasterize glyphs at native pixel size, then scale the quads by the inverse of the pass
        //transform so they land at the right virtual-space size — crisp at native res. characterSpacing is in virtual
        //px, so scale it into the native font's horizontal space.
        var nativeSize = Math.Max(1, (int)MathF.Round(size * NativeScaleY));

        face.GetFont(style, nativeSize)
            .DrawText(
                Renderer,
                sanitized,
                position,
                color,
                0f,
                Vector2.Zero,
                new Vector2(1f / NativeScaleX, 1f / NativeScaleY),
                0f,
                (characterSpacing + face.Tracking) * NativeScaleX);
    }

    /// <summary>
    ///     Resolves a style to the face and face-local style to render with: <see cref="FontStyle.Icon" /> selects the
    ///     dedicated symbol face and <see cref="FontStyle.Mono" /> the dedicated monospace face (each falling back to the
    ///     active face when its face isn't loaded; Icon wins when both are set); everything else selects the active face.
    ///     The Mono/Icon flags are masked off the returned style, so <see cref="Face" /> only ever sees
    ///     Regular/Bold/Italic/BoldItalic — missing variants there fall back to the face's regular file.
    /// </summary>
    private (Face Face, FontStyle Style) Resolve(FontStyle style)
    {
        Face face;

        if (((style & FontStyle.Display) != 0) && DisplayFace is not null)
            face = DisplayFace;
        else if (((style & FontStyle.Icon) != 0) && (IconIndex >= 0))
            face = Faces[IconIndex];
        else if (((style & FontStyle.Mono) != 0) && (MonoIndex >= 0))
            face = Faces[MonoIndex];
        else
            face = Faces[ActiveIndex];

        return (face, style & ~(FontStyle.Mono | FontStyle.Icon | FontStyle.Display));
    }

    /// <summary>
    ///     Replaces unpaired UTF-16 surrogates with the replacement character so FontStashSharp's codepoint decoder
    ///     never sees malformed UTF-16. This happens routinely while typing astral characters (emoji): text input is
    ///     delivered one <see cref="char" /> at a time, so the buffer transiently holds a lone surrogate, and
    ///     <see cref="char.ConvertToUtf32(string, int)" /> throws on it. Returns the original string unchanged (no
    ///     allocation) when it is already well-formed, which is the overwhelmingly common case.
    /// </summary>
    private static string SanitizeSurrogates(string text)
    {
        var needsFix = false;

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];

            if (char.IsHighSurrogate(c))
            {
                if ((i + 1 < text.Length) && char.IsLowSurrogate(text[i + 1]))
                {
                    i++;                       // valid pair — skip the low half

                    continue;
                }

                needsFix = true;               // lone high surrogate

                break;
            }

            if (char.IsLowSurrogate(c))
            {
                needsFix = true;               // lone low surrogate

                break;
            }
        }

        if (!needsFix)
            return text;

        var chars = text.ToCharArray();

        for (var i = 0; i < chars.Length; i++)
        {
            var c = chars[i];

            if (char.IsHighSurrogate(c))
            {
                if ((i + 1 < chars.Length) && char.IsLowSurrogate(chars[i + 1]))
                {
                    i++;

                    continue;
                }

                chars[i] = '�';
            } else if (char.IsLowSurrogate(c))
            {
                chars[i] = '�';
            }
        }

        return new string(chars);
    }

    private DynamicSpriteFont GetFont(int size) => Faces[ActiveIndex].GetFont(FontStyle.Regular, size);

    /// <summary>A face definition: display name, regular file, optional style-variant files, and its tracking.</summary>
    private sealed record FaceDef(
        string Name,
        string File,
        string? Bold = null,
        string? Italic = null,
        string? BoldItalic = null,
        bool IsMono = false,
        bool IsIcon = false,
        float Tracking = DEFAULT_TRACKING);

    /// <summary>
    ///     A selectable UI face: a FontSystem per loaded style variant, a per-(style, size) glyph cache, and a
    ///     line-band centering offset. Styles with no variant file resolve to the regular FontSystem.
    /// </summary>
    private sealed class Face
    {
        private readonly Dictionary<(FontStyle Style, int Size), DynamicSpriteFont> Cache = [];

        //indexed by FontStyle value, which Resolve masks to Regular..BoldItalic (0..3) before any Face call —
        //the Mono flag never reaches here. The Regular slot is always populated (set in the constructor).
        private readonly FontSystem?[] Variants = new FontSystem?[4];

        //band-centering offset per pixel size. Sizes other than RENDER_SIZE arrive when a caller autofits text down
        //to fit a fixed-width area, and a smaller glyph needs a larger offset to sit on the same visual band.
        private readonly Dictionary<int, int> VerticalOffsets = [];
        public readonly string Name;

        //the letter-spacing in virtual px of every draw and measurement of this face, under the per-call spacing
        public readonly float Tracking;

        private readonly Dictionary<int, int> InkHeights = [];

        //the one place the ink convention lives: extents of the probe string at a size, in pen-relative coordinates.
        //InkHeightFor rounds it up (a cell must contain the ink); VerticalOffsetFor needs the unrounded height and
        //ink.Y, so both read this rather than each running TextBounds with its own rounding.
        private (float Top, float Height) InkExtents(int size)
        {
            var ink = GetFont(FontStyle.Regular, size)
                .TextBounds(VERTICAL_METRIC_PROBE, Vector2.Zero);

            return (ink.Y, ink.Y2 - ink.Y);
        }

        public int InkHeightFor(int size)
            => InkHeights.GetOrAdd(size, px => (int)MathF.Ceiling(InkExtents(px).Height));

        //largest size at or below RENDER_SIZE whose ink fits the CHAR_HEIGHT layout cell. Ink extents depend only on
        //the face and the pixel size — not on the layout scale — so this is computed once and never invalidated.
        private int? CachedUiSize;

        public int UiSize
        {
            get
            {
                if (CachedUiSize is { } cached)
                    return cached;

                var size = RENDER_SIZE;

                while ((size > MIN_AUTOFIT_SIZE) && (InkHeightFor(size) > TextRenderer.CHAR_HEIGHT))
                    size--;

                CachedUiSize = size;

                return size;
            }
        }

        public int VerticalOffsetFor(int size)
            => VerticalOffsets.GetOrAdd(
                size,
                px =>
                {
                    //center the actual glyph *ink* in the layout band, not the declared line box. FontStashSharp's
                    //LineHeight bakes in per-face internal leading that varies wildly (Comic Shanns reports a tall box
                    //with dead space below the glyphs), so box-centering makes such faces sit high with a gap beneath.
                    (var top, var height) = InkExtents(px);

                    //offset so the ink midpoint lands at the band midpoint; top is the ink top relative to the pen, so
                    //subtracting it cancels the face's ascent. Fall back to line-box centering if there is no ink.
                    return height > 0f
                        ? (int)MathF.Round(((TextRenderer.CHAR_HEIGHT - height) / 2f) - top)
                        : (int)MathF.Round((TextRenderer.CHAR_HEIGHT - GetFont(FontStyle.Regular, px).LineHeight) / 2f);
                });

        public Face(string name, FontSystem regular, float tracking)
        {
            Name = name;
            Tracking = tracking;
            Variants[(int)FontStyle.Regular] = regular;
        }

        public DynamicSpriteFont GetFont(FontStyle style, int size)
        {
            //normalize missing variants to Regular so fallback hits the same cache entry
            var effective = Variants[(int)style] is null ? FontStyle.Regular : style;

            if (!Cache.TryGetValue((effective, size), out var font))
            {
                font = Variants[(int)effective]!.GetFont(size);
                Cache[(effective, size)] = font;
            }

            return font;
        }

        public void SetVariant(FontStyle style, FontSystem? system) => Variants[(int)style] = system;
    }

    /// <summary>
    ///     FontStashSharp renderer that draws each glyph quad through a <see cref="SpriteBatch" />, applying an optional
    ///     per-glyph clip rectangle (mirrors the old <c>TextRenderer.ClipGlyph</c>). UI text always draws at scale 1 with
    ///     no rotation, so clipping operates directly in destination pixels.
    /// </summary>
    private sealed class ClippingFontRenderer : IFontStashRenderer
    {
        public Rectangle? Clip;
        public SpriteBatch SpriteBatch = null!;

        public GraphicsDevice GraphicsDevice => SpriteBatch.GraphicsDevice;

        public void Draw(
            Texture2D texture,
            Vector2 pos,
            Rectangle? src,
            Color color,
            float rotation,
            Vector2 scale,
            float depth)
        {
            if (src is null)
                return;

            var rect = src.Value;

            if (Clip is { } clip && !ClipGlyph(ref pos, ref rect, scale, in clip))
                return;

            SpriteBatch.Draw(
                texture,
                pos,
                rect,
                color,
                rotation,
                Vector2.Zero,
                scale,
                SpriteEffects.None,
                depth);
        }

        private static bool ClipGlyph(
            ref Vector2 position,
            ref Rectangle sourceRect,
            Vector2 scale,
            in Rectangle clipRect)
        {
            var destX = position.X;
            var destY = position.Y;
            var destW = sourceRect.Width * scale.X;
            var destH = sourceRect.Height * scale.Y;
            var destRight = destX + destW;
            var destBottom = destY + destH;

            if ((destX >= clipRect.Right) || (destRight <= clipRect.X) ||
                (destY >= clipRect.Bottom) || (destBottom <= clipRect.Y))
                return false;

            if ((destX >= clipRect.X) && (destRight <= clipRect.Right) &&
                (destY >= clipRect.Y) && (destBottom <= clipRect.Bottom))
                return true;

            var leftClip = MathF.Max(0, clipRect.X - destX);
            var topClip = MathF.Max(0, clipRect.Y - destY);
            var rightClip = MathF.Max(0, destRight - clipRect.Right);
            var bottomClip = MathF.Max(0, destBottom - clipRect.Bottom);

            sourceRect = new Rectangle(
                sourceRect.X + (int)(leftClip / scale.X),
                sourceRect.Y + (int)(topClip / scale.Y),
                sourceRect.Width - (int)((leftClip + rightClip) / scale.X),
                sourceRect.Height - (int)((topClip + bottomClip) / scale.Y));

            position = new Vector2(destX + leftClip, destY + topClip);

            return (sourceRect.Width > 0) && (sourceRect.Height > 0);
        }
    }
}
