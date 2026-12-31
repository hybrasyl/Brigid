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

    /// <summary>Floor of <see cref="UiSize" />. Below this, text is legible only in principle.</summary>
    public const int MIN_UI_SIZE = 8;

    /// <summary>The tallest glyph ink, in px, of <see cref="SmallSize" />.</summary>
    public const int SMALL_INK_HEIGHT = 10;

    /// <summary>The tallest glyph ink, in px, of <see cref="TextSize.Tiny" />.</summary>
    public const int TINY_INK_HEIGHT = 8;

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

    //flat capitals: a round letter goes past the line of the capitals
    private const string CAPITAL_PROBE = "HX";

    /// <summary>The least space in virtual px between a descender and the bottom of its box, for the rim of a theme.</summary>
    public const float DESCENDER_CLEARANCE = 1.5f;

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
        //Iosevka has the UI symbols that the other faces lack (↺, ✓); every face takes them from it (FallbackFonts)
        new("Iosevka Mono", "IosevkaCharonMono-Regular.ttf"),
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

    //the choices of the button font (FontStyle.Button), by name: the player's setting holds the name (BRIG-251). Noto is a
    //mono face and keeps the default tracking; the others are proportional and draw at their own advances.
    private static readonly FaceDef[] ButtonFaceDefs =
    [
        new("Noto Bold", "NotoSansMono-Bold.ttf"),
        new(DEFAULT_BUTTON_FONT, "Overlock-Black.ttf", Tracking: 0f),
        new("Laila Bold", "Laila-Bold.ttf", Tracking: 0f),
        new("Salsa", "Salsa-Regular.ttf", Tracking: 0f),
        new("Uncial Antiqua", DISPLAY_FONT_FILE, Tracking: 0f),
        new("Almendra Bold", "Almendra-Bold.ttf", Tracking: 0f)
    ];

    /// <summary>The names of the button fonts that a player can choose, in the order of the setting.</summary>
    public static IReadOnlyList<string> ButtonFontNames { get; } = [.. ButtonFaceDefs.Select(static def => def.Name)];

    /// <summary>The button font when neither the player nor the theme gives one.</summary>
    public const string DEFAULT_BUTTON_FONT = "Overlock Black";

    //the largest size of a button face. A proportional face has more space in its line box than a mono face, so its ink
    //fills the line cell only at a size over RENDER_SIZE
    private const int MAX_BUTTON_SIZE = 22;

    /// <summary>The index of the selectable face named <paramref name="name" />, or -1.</summary>
    internal int IndexOfFont(string name) => Array.FindIndex(Faces, face => face.Name == name);

    //every file of every selectable face, the style variants too, for the glyph-coverage test
    internal static IEnumerable<string> FaceFiles =>
        FaceDefs.SelectMany(static d => new[] { d.File, d.Bold, d.Italic, d.BoldItalic })
                .Concat(ButtonFaceDefs.Select(static d => d.File))
                .OfType<string>()
                .Distinct();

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

    private readonly FontSystemSettings Settings;
    private readonly SharedFontSources Sources;
    private readonly byte[][] FallbackBytes;

    //the display face and the button face of the theme, each empty when the theme has none
    private readonly ThemeFace ThemeDisplay = new("display", DEFAULT_TRACKING, RENDER_SIZE);
    private readonly ThemeFace ThemeButton = new("button", 0f, MAX_BUTTON_SIZE);

    //the shipped display face, and the one in use: a theme's replacement, else the shipped face. Null when the shipped
    //file is absent and no theme supplies one; FontStyle.Display then falls back to the active face.
    private readonly Face? ShippedDisplayFace;
    private Face? DisplayFace => ThemeDisplay.Face ?? ShippedDisplayFace;

    //the button faces that were asked for, by name: each loads at its first use. Null for a file that is absent.
    private readonly Dictionary<string, Face?> ButtonFaces = [];
    private readonly Func<string, FontChain?> LoadShipped;

    //the player's choice of the button font (null: the theme's font, else the default)
    private string? ChosenButtonFont;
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

    /// <summary>
    ///     Pixel size of the text in a small button or tab: the largest size at or below <see cref="RENDER_SIZE" /> whose
    ///     glyph ink is at most <see cref="SMALL_INK_HEIGHT" /> tall.
    /// </summary>
    public int SmallSize => Faces[ActiveIndex].SmallSize;

    /// <summary>
    ///     The pixel size of <paramref name="size" />: in the button face for <see cref="FontStyle.Button" />, else in the
    ///     active face.
    /// </summary>
    public int SizeOf(TextSize size, FontStyle style = FontStyle.Regular) => SizingFace(style).SizeOf(size);

    /// <summary>Glyph ink height (ascender to descender) of the face that gives the size at <paramref name="size" />.</summary>
    public int InkHeight(int size, FontStyle style = FontStyle.Regular) => SizingFace(style).InkHeightFor(size);

    //the face whose ink gives the size and the place of a line. A bold, mono or display run keeps the size of the active
    //face; a button has a box of its own, so its face gives them.
    private Face SizingFace(FontStyle style) => (style & FontStyle.Button) != 0 ? ButtonFace : Faces[ActiveIndex];

    /// <summary>
    ///     The name of the button font that shows: the player's choice, else "Theme button" for the theme's font, else
    ///     <see cref="DEFAULT_BUTTON_FONT" />.
    /// </summary>
    public string ButtonFontName => ButtonFace.Name;

    private Face ButtonFace
        => (ChosenButtonFont is { } chosen ? ShippedButtonFace(chosen) : ThemeButton.Face)
           ?? ShippedButtonFace(DEFAULT_BUTTON_FONT)
           ?? Faces[ActiveIndex];

    private Face? ShippedButtonFace(string name)
    {
        if (ButtonFaces.TryGetValue(name, out var face))
            return face;

        var def = Array.Find(ButtonFaceDefs, def => def.Name == name);
        face = (def is not null) && LoadShipped(def.File) is { } chain ? new Face(name, chain, def.Tracking, MAX_BUTTON_SIZE) : null;

        return ButtonFaces[name] = face;
    }

    /// <summary>The place of a stored name in <see cref="ButtonFontNames" />, in any case, or -1 when it is not a choice.</summary>
    public static int IndexOfButtonFont(string? name)
    {
        for (var i = 0; i < ButtonFontNames.Count; i++)
            if (ButtonFontNames[i].Equals(name, StringComparison.OrdinalIgnoreCase))
                return i;

        return -1;
    }

    /// <summary>
    ///     Sets the player's choice of the button font (<see cref="ButtonFontNames" />). Null, or a name that is not a
    ///     choice, gives the theme's button font, else <see cref="DEFAULT_BUTTON_FONT" />. Bumps <see cref="Generation" />
    ///     when the choice changes.
    /// </summary>
    public void SetButtonFont(string? name)
    {
        var index = IndexOfButtonFont(name);
        var chosen = index < 0 ? null : ButtonFontNames[index];

        if (chosen == ChosenButtonFont)
            return;

        ChosenButtonFont = chosen;
        Generation++;
    }

    /// <summary>
    ///     Sets the theme's button font, or none when <paramref name="fontBytes" /> is null. Returns false, and keeps the
    ///     current font, when the bytes are not a font that can draw. Bumps <see cref="Generation" /> when the font changes.
    /// </summary>
    public bool SetThemeButtonFont(byte[]? fontBytes) => SetThemeFont(ThemeButton, fontBytes);

    private bool SetThemeFont(ThemeFace target, byte[]? fontBytes)
    {
        if (fontBytes is null)
        {
            if (target.Face is null)
                return true;

            target.Replace(null);
        } else
        {
            if (LoadThemeFont(fontBytes, target.Use) is not { } chain)
                return false;

            target.Replace(chain);
        }

        Generation++;

        return true;
    }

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

        foreach (var def in FaceDefs)
        {
            if (!File.Exists(Path.Combine(dir, def.File)))
                continue;

            var face = new Face(def.Name, LoadSystem(def.File), def.Tracking);

            //optional style variants — a missing file leaves the slot null and GetFont falls back to regular
            face.SetVariant(FontStyle.Bold, TryLoadSystem(def.Bold));
            face.SetVariant(FontStyle.Italic, TryLoadSystem(def.Italic));
            face.SetVariant(FontStyle.BoldItalic, TryLoadSystem(def.BoldItalic));

            if (def.IsMono && (monoIndex < 0))
                monoIndex = faces.Count;

            faces.Add(face);
        }

        //a face whose file is also a fallback takes the bytes that the fallback read, so the file is parsed once
        FontChain LoadSystem(string file)
        {
            var chain = new FontChain(settings, sources);
            var own = fallbacks.FirstOrDefault(fallback => fallback.File == file).Bytes;
            chain.AddFont(own ?? File.ReadAllBytes(Path.Combine(dir, file)));

            //a face is not its own fallback: a glyph that it lacks is not in the same file either
            foreach (var (fallbackFile, bytes) in fallbacks)
                if (fallbackFile != file)
                    chain.AddFont(bytes);

            return chain;
        }

        FontChain? TryLoadSystem(string? file)
            => (file is not null) && File.Exists(Path.Combine(dir, file)) ? LoadSystem(file) : null;

        if (faces.Count == 0)
            throw new FileNotFoundException($"No UI fonts found in {dir}");

        Faces = [.. faces];
        MonoIndex = monoIndex;
        ActiveIndex = Math.Clamp(initialIndex, 0, Faces.Length - 1);
        Settings = settings;
        Sources = sources;
        FallbackBytes = [.. fallbacks.Select(static fallback => fallback.Bytes)];

        LoadShipped = TryLoadSystem;
        ShippedDisplayFace = TryLoadSystem(DISPLAY_FONT_FILE) is { } display ? new Face("Display", display) : null;
    }

    /// <summary>
    ///     Replaces the display face (<see cref="FontStyle.Display" />) with a font from a theme pack, or restores the
    ///     shipped face when <paramref name="fontBytes" /> is null. Returns false, and keeps the current face, when the
    ///     bytes are not a font that can draw. Bumps <see cref="Generation" /> when the face changes.
    /// </summary>
    public bool SetDisplayFont(byte[]? fontBytes) => SetThemeFont(ThemeDisplay, fontBytes);

    //a font of a theme pack with the fallback fonts after it, or null when the bytes are not a font that can draw; use
    //names the font in the log
    private FontChain? LoadThemeFont(byte[] fontBytes, string use)
    {
        if (!HasFontSignature(fontBytes))
        {
            DataDiagnostics.Log?.Invoke($"[font] theme {use} font refused: the file has no TrueType or OpenType signature");

            return null;
        }

        //the parser reads the table directory through unsafe pointers, so a damaged file could read past the buffer and end
        //the process; the managed check refuses it first
        if (!FontFileCheck.TryValidate(fontBytes, out var problem))
        {
            DataDiagnostics.Log?.Invoke($"[font] theme {use} font refused: {problem}");

            return null;
        }

        var chain = new FontChain(Settings, Sources);
        var system = chain.System;

        //the bytes come from a pack, not from the client. The parser reports a damaged table only as a plain
        //Exception ("stbtt_InitFont failed"), so that is what is caught, around the parse alone.
        try
        {
            chain.AddFont(fontBytes);
        } catch (Exception ex)
        {
            system.Dispose();
            DataDiagnostics.Log?.Invoke($"[font] theme {use} font refused: {ex.Message}");

            return null;
        }

        //measured before the fallback faces are added, so the probe uses the theme font's own glyphs
        if (system.GetFont(RENDER_SIZE).MeasureString("Hy").X <= 0)
        {
            system.Dispose();
            DataDiagnostics.Log?.Invoke($"[font] theme {use} font refused: it has no width for Latin text");

            return null;
        }

        foreach (var bytes in FallbackBytes)
            chain.AddFont(bytes);

        return chain;
    }

    //one face of the theme and its font system. A replaced system keeps its glyph atlas until the next replacement, because a
    //deferred sprite batch in this frame can still draw from it. Themes change rarely, so at most one old system waits.
    private sealed class ThemeFace(string use, float tracking, int maxSize)
    {
        private FontSystem? Current;
        private FontSystem? Retired;

        /// <summary>What the face is for, as the log and its name say it.</summary>
        public string Use => use;

        public Face? Face { get; private set; }

        public void Replace(FontChain? chain)
        {
            Retired?.Dispose();
            Retired = Current;
            Current = chain?.System;
            Face = chain is null ? null : new Face($"Theme {use}", chain, tracking, maxSize);
        }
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

    /// <summary>Pixel width of <paramref name="text" /> as laid out by the font (single line, no color codes).</summary>
    public int MeasureWidth(string text) => MeasureWidth(text, UiSize, FontStyle.Regular);

    /// <summary>
    ///     Pixel width of <paramref name="text" /> at an explicit pixel size and style (single line, no color codes).
    /// </summary>
    public int MeasureWidth(string text, int size, FontStyle style = FontStyle.Regular)
        => MeasureWidth(text, size, style, 0f);

    /// <summary>
    ///     As <see cref="MeasureWidth(string, int, FontStyle)" />, with <paramref name="extraSpacing" /> stacked on top
    ///     of the face's tracking (<see cref="TrackingOf" />). Pass <c>-TrackingOf()</c> to
    ///     measure at the face's natural advances.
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
        var nativeSize = NativeSizeOf(size, LayoutScaleY);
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
        var px = size ?? SizeOf(TextSize.Normal, style);
        var pos = new Vector2(position.X, position.Y + CellOffsetOf(face, px, NativeScaleY));

        DrawLineCore(spriteBatch, SanitizeSurrogates(text), pos, color, clip, face, faceStyle, px, characterSpacing);
    }

    /// <summary>
    ///     Draws one line of text one time for each of <paramref name="passes" />, with one layout of the text: each glyph
    ///     draws all its passes, then the next glyph. The passes must have one colour in different opacities, because the
    ///     order of the draws then does not change the result.
    /// </summary>
    internal void DrawLinePasses(
        SpriteBatch spriteBatch,
        string text,
        Vector2 position,
        ReadOnlySpan<GlyphPass> passes,
        Rectangle? clip,
        float characterSpacing,
        FontStyle style,
        int size)
    {
        Renderer.SetPasses(passes);
        DrawLine(spriteBatch, text, position, Color.White, clip, characterSpacing, style, size);
        Renderer.SetPasses([]);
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

        LineOf(face, style, size, sanitized, position, characterSpacing, NativeScaleX, NativeScaleY).Draw(Renderer, color);
    }

    //the size in native px of text of a virtual size in a pass that scales by scaleY
    private static int NativeSizeOf(int size, float scaleY) => Math.Max(1, (int)MathF.Round(size * scaleY));

    //the offset of a line of a virtual size from the top of its line cell, in a pass that scales by scaleY
    private static float CellOffsetOf(Face face, int size, float scaleY)
        => face.VerticalOffsetFor(NativeSizeOf(size, scaleY), scaleY);

    //a line as a pass of this scale draws it: the glyphs rasterize at native pixel size, and the quads scale by the
    //inverse of the pass, so they are crisp at the right virtual size. The pen is the position, moved onto the face's
    //baseline when the first glyph comes from a fallback. characterSpacing is in virtual px.
    private static PlacedLine LineOf(
        Face face,
        FontStyle style,
        int size,
        string text,
        Vector2 position,
        float characterSpacing,
        float scaleX,
        float scaleY)
    {
        var nativeSize = NativeSizeOf(size, scaleY);

        return new PlacedLine(
            face.GetFont(style, nativeSize),
            text,
            new Vector2(position.X, position.Y + (face.BaselineShift(style, nativeSize, text) / scaleY)),
            new Vector2(1f / scaleX, 1f / scaleY),
            (characterSpacing + face.Tracking) * scaleX);
    }

    //the top and the bottom of the ink of text in the active face, or the button face, at size, in virtual px from the
    //top of its line cell, as the draw at a pass scale places it; for the tests
    internal (float Top, float Bottom) InkAsDrawn(string text, int size, float scale, FontStyle style = FontStyle.Regular)
    {
        var face = SizingFace(style);

        return LineOf(face, FontStyle.Regular, size, text, new Vector2(0, CellOffsetOf(face, size, scale)), 0f, scale, scale).Ink;
    }

    //the draw and the test's ink read the same placement, so a test sees where the draw puts a line
    private readonly record struct PlacedLine(DynamicSpriteFont Font, string Text, Vector2 Pen, Vector2 Scale, float Spacing)
    {
        //TextBounds scales the position that it takes, and DrawText does not
        public (float Top, float Bottom) Ink
        {
            get
            {
                var ink = Font.TextBounds(Text, Vector2.Zero, Scale, Spacing);

                return (Pen.Y + ink.Y, Pen.Y + ink.Y2);
            }
        }

        public void Draw(IFontStashRenderer renderer, Color color)
            => Font.DrawText(renderer, Text, Pen, color, 0f, Vector2.Zero, Scale, 0f, Spacing);
    }

    /// <summary>
    ///     The distance in virtual px that a line moves down to put its capitals in the middle of a box. The line cell
    ///     centres the full ink, so a word with no descender is high in its box. The distance comes from the face, not from
    ///     the word, so the texts of one row keep one baseline. The descenders keep <see cref="DESCENDER_CLEARANCE" /> to
    ///     the bottom of the box: a box with less room moves its text less, or not at all.
    /// </summary>
    /// <param name="size">The virtual size of the text.</param>
    /// <param name="cellTop">The top of the line cell in the box.</param>
    /// <param name="boxHeight">The height of the box.</param>
    /// <param name="style">The style of the text.</param>
    /// <param name="hasDescenders">False for a text of digits only, which goes to the middle of a box with less room too.</param>
    public float CapitalShift(int size, int cellTop, int boxHeight, FontStyle style = FontStyle.Regular, bool hasDescenders = true)
        => CapitalShift(size, cellTop, boxHeight, NativeScaleY, style, hasDescenders);

    internal float CapitalShift(int size, int cellTop, int boxHeight, float scale, FontStyle style = FontStyle.Regular, bool hasDescenders = true)
        => SizingFace(style).CapitalShiftFor(NativeSizeOf(size, scale), cellTop, boxHeight, scale, hasDescenders);

    /// <summary>
    ///     Resolves a style to the face and face-local style to render with: <see cref="FontStyle.Display" /> selects the
    ///     display face and <see cref="FontStyle.Mono" /> the dedicated monospace face (each falling back to the active
    ///     face when its face isn't loaded); <see cref="FontStyle.Button" /> selects the button face; everything else
    ///     selects the active face. The Mono/Display/Button flags are masked
    ///     off the returned style, so <see cref="Face" /> only ever sees Regular/Bold/Italic/BoldItalic — missing
    ///     variants there fall back to the face's regular file.
    /// </summary>
    private (Face Face, FontStyle Style) Resolve(FontStyle style)
    {
        Face face;

        if (((style & FontStyle.Display) != 0) && DisplayFace is not null)
            face = DisplayFace;
        else if ((style & FontStyle.Button) != 0)
            face = ButtonFace;
        else if (((style & FontStyle.Mono) != 0) && (MonoIndex >= 0))
            face = Faces[MonoIndex];
        else
            face = Faces[ActiveIndex];

        return (face, style & ~(FontStyle.Mono | FontStyle.Display | FontStyle.Button));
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
        private readonly FontChain?[] Variants = new FontChain?[4];

        public readonly string Name;

        //the letter-spacing in virtual px of every draw and measurement of this face, under the per-call spacing
        public readonly float Tracking;

        //the largest size that UiSize and SmallSize can give
        private readonly int MaxSize;

        private readonly Dictionary<int, (float Top, float Height)> InkExtents = [];
        private readonly Dictionary<int, (float Top, float Height)> CapitalExtents = [];

        //the extents of a probe string at a size, in pen-relative coordinates and not rounded: each reader rounds in its
        //own way
        private (float Top, float Height) InkExtentsFor(int size) => ExtentsOf(InkExtents, VERTICAL_METRIC_PROBE, size);

        //each draw of a line reads this, so a hit makes no delegate
        private (float Top, float Height) ExtentsOf(Dictionary<int, (float Top, float Height)> cache, string probe, int size)
        {
            if (cache.TryGetValue(size, out var known))
                return known;

            var ink = GetFont(FontStyle.Regular, size)
                .TextBounds(probe, Vector2.Zero);

            return cache[size] = (ink.Y, ink.Y2 - ink.Y);
        }

        public int InkHeightFor(int size) => (int)MathF.Ceiling(InkExtentsFor(size).Height);

        //Ink extents depend only on the face and the pixel size, not on the layout scale, so each size is computed once
        //and never invalidated.
        private int? CachedUiSize;
        private int? CachedSmallSize;
        private int? CachedTinySize;

        public int UiSize => CachedUiSize ??= LargestSizeInking(TextRenderer.CHAR_HEIGHT);

        public int SmallSize => CachedSmallSize ??= LargestSizeInking(SMALL_INK_HEIGHT);

        private int TinySize => CachedTinySize ??= LargestSizeInking(TINY_INK_HEIGHT);

        public int SizeOf(TextSize size)
            => size switch
            {
                TextSize.Small => SmallSize,
                TextSize.Tiny  => TinySize,
                _              => UiSize
            };

        //the largest size at or below the largest size of the face whose ink is at most height tall
        private int LargestSizeInking(int height)
        {
            var size = MaxSize;

            while ((size > MIN_UI_SIZE) && (InkHeightFor(size) > height))
                size--;

            return size;
        }

        /// <summary>
        ///     The offset in virtual px that centres the ink of a line in the layout band. It comes from the glyphs at
        ///     <paramref name="fontSize" />, the size that the pass draws, and is a whole number of native px.
        /// </summary>
        public float VerticalOffsetFor(int fontSize, float scaleY)
        {
            var band = TextRenderer.CHAR_HEIGHT * scaleY;

            //center the actual glyph *ink* in the layout band, not the declared line box. FontStashSharp's
            //LineHeight bakes in per-face internal leading that varies wildly (Comic Shanns reports a tall box
            //with dead space below the glyphs), so box-centering makes such faces sit high with a gap beneath.
            var (top, height) = InkExtentsFor(fontSize);

            //offset so the ink midpoint lands at the band midpoint; top is the ink top relative to the pen, so
            //subtracting it cancels the face's ascent. Fall back to line-box centering if there is no ink.
            var offset = height > 0f
                ? ((band - height) / 2f) - top
                : (band - GetFont(FontStyle.Regular, fontSize).LineHeight) / 2f;

            return MathF.Round(offset) / scaleY;
        }

        /// <summary>The shift of <see cref="FontEngine.CapitalShift(int, int, int)" />, a whole number of native px.</summary>
        public float CapitalShiftFor(int fontSize, int cellTop, int boxHeight, float scaleY, bool hasDescenders)
        {
            var pen = (cellTop + VerticalOffsetFor(fontSize, scaleY)) * scaleY;
            var ink = InkExtentsFor(fontSize);
            var capitals = ExtentsOf(CapitalExtents, CAPITAL_PROBE, fontSize);

            var toMiddle = MathF.Round((boxHeight * scaleY / 2f) - (pen + capitals.Top + (capitals.Height / 2f)));

            if (!hasDescenders)
                return MathF.Max(0f, toMiddle) / scaleY;

            var room = MathF.Floor(((boxHeight - DESCENDER_CLEARANCE) * scaleY) - (pen + ink.Top + ink.Height));

            return MathF.Max(0f, MathF.Min(toMiddle, room)) / scaleY;
        }

        public Face(string name, FontChain regular, float tracking = DEFAULT_TRACKING, int maxSize = RENDER_SIZE)
        {
            Name = name;
            MaxSize = maxSize;
            Tracking = tracking;
            Variants[(int)FontStyle.Regular] = regular;
        }

        //normalize missing variants to Regular so fallback hits the same cache entry
        private FontStyle Effective(FontStyle style) => Variants[(int)style] is null ? FontStyle.Regular : style;

        public DynamicSpriteFont GetFont(FontStyle style, int size)
        {
            var effective = Effective(style);

            if (!Cache.TryGetValue((effective, size), out var font))
            {
                font = Variants[(int)effective]!.System.GetFont(size);
                Cache[(effective, size)] = font;
            }

            return font;
        }

        /// <inheritdoc cref="FontChain.BaselineShift" />
        public int BaselineShift(FontStyle style, int size, string text)
            => Variants[(int)Effective(style)]!.BaselineShift(text, size);

        public void SetVariant(FontStyle style, FontChain? chain) => Variants[(int)style] = chain;
    }

    /// <summary>
    ///     A <see cref="FontSystem" /> and its font sources, in the order that it asks them for a glyph: the face's own
    ///     file first, then the fallbacks.
    /// </summary>
    private sealed class FontChain(FontSystemSettings settings, SharedFontSources loader)
    {
        //add a font through AddFont only, so the sources stay in the order of the system
        public readonly FontSystem System = new(settings);
        private readonly List<IFontSource> Sources = [];

        public void AddFont(byte[] bytes)
        {
            System.AddFont(bytes);
            Sources.Add(loader.LastLoaded!);
        }

        /// <summary>
        ///     FontStashSharp gives a line the ascent of the font that supplies its first glyph, so a line that starts with
        ///     a glyph of a fallback (an emoji, ✓) moved by the difference of the two ascents. This is the move, in px at
        ///     <paramref name="size" />, that puts the line back on the baseline of the face's own font.
        /// </summary>
        public int BaselineShift(string text, int size)
        {
            foreach (var rune in text.EnumerateRunes())
            {
                //as FontStashSharp does: a codepoint that no font has draws the default character
                var source = SourceOf(rune.Value);

                if ((source < 0) && System.DefaultCharacter is { } fallback)
                    source = SourceOf(fallback);

                if (source < 0)
                    continue;

                return source == 0 ? 0 : AscentOf(0, size) - AscentOf(source, size);
            }

            return 0;
        }

        private int SourceOf(int codepoint)
        {
            for (var i = 0; i < Sources.Count; i++)
                if (Sources[i].GetGlyphId(codepoint) is not null)
                    return i;

            return -1;
        }

        private int AscentOf(int source, int size)
        {
            Sources[source].GetMetricsForSize(size, out var ascent, out _, out _);

            return ascent;
        }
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

        //the passes of each glyph, in place of the colour of the line; none for a plain line
        private GlyphPass[] Passes = [];
        private int PassCount;

        public void SetPasses(ReadOnlySpan<GlyphPass> passes)
        {
            if (Passes.Length < passes.Length)
                Passes = new GlyphPass[passes.Length];

            passes.CopyTo(Passes);
            PassCount = passes.Length;
        }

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
            if (src is not { } rect)
                return;

            if (PassCount == 0)
                DrawGlyph(texture, pos, rect, color, rotation, scale, depth);

            foreach (var pass in Passes.AsSpan(0, PassCount))
                DrawGlyph(texture, pos + pass.Offset, rect, pass.Color, rotation, scale, depth);
        }

        private void DrawGlyph(Texture2D texture, Vector2 pos, Rectangle rect, Color color, float rotation, Vector2 scale, float depth)
        {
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

/// <summary>One draw of each glyph of a line: its distance from the place of the glyph, in virtual px, and its colour.</summary>
internal readonly record struct GlyphPass(Vector2 Offset, Color Color);
