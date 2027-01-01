#region
using System.Text.Json;
using SkiaSharp;
#endregion

namespace Brigid.Data.AssetPacks;

/// <summary>How a theme part fills the rectangle it is drawn into.</summary>
public enum UiThemeFit
{
    /// <summary>Scale to the rectangle on both axes. Nine-slice parts always use this.</summary>
    Stretch,

    /// <summary>Scale to cover the rectangle, keep the aspect ratio, and crop the overflow equally on both sides.</summary>
    Cover,

    /// <summary>Scale to fit inside the rectangle, keep the aspect ratio, and centre the result.</summary>
    Contain
}

/// <summary>How a theme part is sampled where it is enlarged.</summary>
public enum UiThemeFilter
{
    /// <summary>Smooth. Correct for high-resolution art, which is mostly reduced.</summary>
    Linear,

    /// <summary>Hard pixel edges. Correct for pixel art drawn at 1× density and enlarged.</summary>
    Nearest
}

/// <summary>Where the main menu shows its title, the text or the art.</summary>
public enum UiThemeTitlePlace
{
    /// <summary>The wide band at the top of the menu.</summary>
    Top,

    /// <summary>The centre of the screen, in an area whose size the theme can give.</summary>
    Center
}

/// <summary>
///     The area of the main menu title (<c>menu_title</c>). <see cref="Size" /> is the size of a centred area in logical
///     pixels, or null for the default size. <see cref="Offset" /> moves a centred area from the centre of the screen, right
///     and down. The band at the top uses neither.
/// </summary>
public sealed record UiThemeMenuTitle(UiThemeTitlePlace Place, SKSizeI? Size = null, SKPointI Offset = default)
{
    /// <summary>The largest area is the logical screen.</summary>
    public const int MAX_WIDTH = 640;

    public const int MAX_HEIGHT = 480;

    /// <summary>The band at the top.</summary>
    public static UiThemeMenuTitle Default { get; } = new(UiThemeTitlePlace.Top);
}

/// <summary>
///     One art part of a theme: the archive entry that holds the image and how to fit it. <see cref="Slice" /> is the
///     nine-slice inset in art pixels (left, top, right, bottom), or null for a part that scales as one image. When
///     <see cref="Tile" /> is true, the edges and the centre of a nine-slice part repeat instead of stretching.
///     <see cref="Filter" /> is null when the part uses the theme's filter. <see cref="Hotspot" /> is the point of a cursor
///     part that is on the pointer position, in art pixels from the top left of the image (BRIG-217), or null for a part
///     that does not give it.
/// </summary>
public sealed record UiThemePart(string File, SKRectI? Slice, UiThemeFit Fit, bool Tile, UiThemeFilter? Filter = null, SKPointI? Hotspot = null);

/// <summary>
///     The parsed <c>theme.json</c> of a <c>ui_theme</c> pack. Parts, colours and fonts are keyed by role (for example
///     <c>button.normal</c> or <c>text.disabled</c>), not by panel, so every themed primitive with the same role gets the
///     same look. Role lookup ignores case.
/// </summary>
public sealed class UiTheme
{
    /// <summary>The default number of art pixels for each logical (640×480) pixel.</summary>
    public const float DEFAULT_DENSITY = 1f;

    /// <summary>The lowest and highest density that a theme can declare.</summary>
    public const float MIN_DENSITY = 0.25f;

    public const float MAX_DENSITY = 16f;

    /// <summary>The largest nine-slice inset, in art pixels. Larger values are not real art and would overflow the maths.</summary>
    public const int MAX_SLICE = 16384;

    /// <summary>A theme with no parts, colours or fonts. Every role falls back to the flat look.</summary>
    public static UiTheme Empty { get; } = new(DEFAULT_DENSITY, UiThemeFilter.Linear, UiThemeMenuTitle.Default, new(), new(), new(), []);

    /// <summary>Art pixels for each logical pixel. A part drawn at 4× density has 4 art pixels for each logical pixel.</summary>
    public float Density { get; }

    /// <summary>The filter for a part that does not set its own.</summary>
    public UiThemeFilter Filter { get; }

    /// <summary>The area of the main menu title.</summary>
    public UiThemeMenuTitle MenuTitle { get; }

    public IReadOnlyDictionary<string, UiThemePart> Parts { get; }

    public IReadOnlyDictionary<string, SKColor> Colors { get; }

    /// <summary>Font archive entries by role, for example <c>title</c>.</summary>
    public IReadOnlyDictionary<string, string> Fonts { get; }

    /// <summary>Each part, colour and font that the parse skipped, with the reason. An install refuses such a theme.</summary>
    public IReadOnlyList<string> Skipped { get; }

    private UiTheme(
        float density,
        UiThemeFilter filter,
        UiThemeMenuTitle menuTitle,
        Dictionary<string, UiThemePart> parts,
        Dictionary<string, SKColor> colors,
        Dictionary<string, string> fonts,
        List<string> skipped)
    {
        Density = density;
        Filter = filter;
        MenuTitle = menuTitle;
        Parts = parts;
        Colors = colors;
        Fonts = fonts;
        Skipped = skipped;
    }

    /// <summary>
    ///     Parses <c>theme.json</c>. Returns null when the text is not a JSON object. A part, colour or font entry that is
    ///     not valid is skipped and reported through <paramref name="warn" />, so one bad entry does not disable the
    ///     theme. A key that the client does not know is ignored, so a newer theme still loads.
    /// </summary>
    public static UiTheme? Parse(string json, Action<string>? warn = null)
    {
        try
        {
            using var document = JsonDocument.Parse(json);

            return Parse(document.RootElement, warn);
        } catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            //the parse takes an escape of half a surrogate pair; the read of that string or name throws the second type
            warn?.Invoke($"theme.json is not valid JSON: {ex.Message}");

            return null;
        }
    }

    private static UiTheme? Parse(JsonElement root, Action<string>? warn)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            warn?.Invoke("theme.json is not a JSON object");

            return null;
        }

        var density = DEFAULT_DENSITY;

        if (root.TryGetProperty("density", out var densityElement))
        {
            if ((densityElement.ValueKind == JsonValueKind.Number)
                && densityElement.TryGetSingle(out var value)
                && float.IsFinite(value)
                && (value >= MIN_DENSITY)
                && (value <= MAX_DENSITY))
                density = value;
            else
                warn?.Invoke($"density must be a number from {MIN_DENSITY} to {MAX_DENSITY}; using {DEFAULT_DENSITY}");
        }

        var filter = UiThemeFilter.Linear;

        if (root.TryGetProperty("filter", out var filterElement))
        {
            if (TryParseFilter(filterElement, out var parsed))
                filter = parsed;
            else
                warn?.Invoke("filter must be linear or nearest; using linear");
        }

        var skipped = new List<string>();

        return new UiTheme(
            density,
            filter,
            ParseMenuTitle(root, warn, Skip),
            ParseParts(root, warn, Skip),
            ParseColors(root, Skip),
            ParseFonts(root, Skip),
            skipped);

        void Skip(string entry, string problem)
        {
            skipped.Add($"{entry}: {problem}");
            warn?.Invoke($"{entry} skipped: {problem}");
        }
    }

    private static Dictionary<string, UiThemePart> ParseParts(JsonElement root, Action<string>? warn, Action<string, string> skip)
    {
        var parts = new Dictionary<string, UiThemePart>(StringComparer.OrdinalIgnoreCase);

        if (!TryGetObject(root, "parts", skip, out var partsElement))
            return parts;

        foreach (var property in partsElement.EnumerateObject())
            if (TryParsePart(property.Name, property.Value, warn, out var part, out var problem))
                parts[property.Name] = part;
            else
                skip($"part '{property.Name}'", problem);

        return parts;
    }

    private static bool TryParsePart(string role, JsonElement element, Action<string>? warn, out UiThemePart part, out string problem)
    {
        part = null!;

        if (element.ValueKind != JsonValueKind.Object)
        {
            problem = "not an object";

            return false;
        }

        if (!element.TryGetProperty("file", out var fileElement)
            || (fileElement.ValueKind != JsonValueKind.String)
            || string.IsNullOrWhiteSpace(fileElement.GetString()))
        {
            problem = "no file";

            return false;
        }

        SKRectI? slice = null;

        if (element.TryGetProperty("slice", out var sliceElement))
        {
            if (!TryParseSlice(sliceElement, out var parsed))
            {
                problem = $"slice must be four whole numbers from 0 to {MAX_SLICE}: [left, top, right, bottom]";

                return false;
            }

            slice = parsed;
        }

        //an unknown fit or filter keeps the part with the default, so a newer value still shows art
        var fit = UiThemeFit.Stretch;

        if (element.TryGetProperty("fit", out var fitElement) && !TryParseFit(fitElement, out fit))
        {
            fit = UiThemeFit.Stretch;
            warn?.Invoke($"part '{role}': fit must be stretch, cover or contain; using stretch");
        }

        UiThemeFilter? filter = null;

        if (element.TryGetProperty("filter", out var filterElement))
        {
            if (TryParseFilter(filterElement, out var parsedFilter))
                filter = parsedFilter;
            else
                warn?.Invoke($"part '{role}': filter must be linear or nearest; using the theme filter");
        }

        var tile = element.TryGetProperty("tile", out var tileElement) && (tileElement.ValueKind == JsonValueKind.True);

        //a hotspot that is not valid keeps the part, and the cursor finds the point from the image
        SKPointI? hotspot = null;

        if (element.TryGetProperty("hotspot", out var hotspotElement))
        {
            if (TryParseHotspot(hotspotElement, out var parsedHotspot))
                hotspot = parsedHotspot;
            else
                warn?.Invoke($"part '{role}': hotspot must be two whole numbers from 0 to {MAX_SLICE}: [x, y]; the cursor finds the point from the image");
        }

        part = new UiThemePart(fileElement.GetString()!, slice, fit, tile, filter, hotspot);
        problem = string.Empty;

        return true;
    }

    private static UiThemeMenuTitle ParseMenuTitle(JsonElement root, Action<string>? warn, Action<string, string> skip)
    {
        if (!TryGetObject(root, "menu_title", skip, out var element))
            return UiThemeMenuTitle.Default;

        var place = UiThemeTitlePlace.Top;

        if (element.TryGetProperty("place", out var placeElement))
        {
            var text = placeElement.ValueKind == JsonValueKind.String ? placeElement.GetString() : null;

            if (string.Equals(text, "center", StringComparison.OrdinalIgnoreCase))
                place = UiThemeTitlePlace.Center;
            else if (!string.Equals(text, "top", StringComparison.OrdinalIgnoreCase))
                warn?.Invoke("menu_title.place must be top or center; using top");
        }

        Span<int> pair = stackalloc int[2];
        SKSizeI? size = null;

        if (element.TryGetProperty("size", out var sizeElement))
        {
            if (TryParseWholeNumbers(sizeElement, pair)
                && (pair[0] is >= 1 and <= UiThemeMenuTitle.MAX_WIDTH)
                && (pair[1] is >= 1 and <= UiThemeMenuTitle.MAX_HEIGHT))
                size = new SKSizeI(pair[0], pair[1]);
            else
                warn?.Invoke(
                    $"menu_title.size must be two whole numbers, [width, height], from 1 to {UiThemeMenuTitle.MAX_WIDTH} and {UiThemeMenuTitle.MAX_HEIGHT}; using the default size");
        }

        var offset = SKPointI.Empty;

        if (element.TryGetProperty("offset", out var offsetElement))
        {
            if (TryParseWholeNumbers(offsetElement, pair)
                && (pair[0] is >= -UiThemeMenuTitle.MAX_WIDTH and <= UiThemeMenuTitle.MAX_WIDTH)
                && (pair[1] is >= -UiThemeMenuTitle.MAX_HEIGHT and <= UiThemeMenuTitle.MAX_HEIGHT))
                offset = new SKPointI(pair[0], pair[1]);
            else
                warn?.Invoke("menu_title.offset must be two whole numbers, [x, y], no larger than the screen; using no offset");
        }

        return new UiThemeMenuTitle(place, size, offset);
    }

    private static bool TryParseFit(JsonElement element, out UiThemeFit fit)
    {
        fit = UiThemeFit.Stretch;
        var text = element.ValueKind == JsonValueKind.String ? element.GetString() : null;

        return text is not null && Enum.TryParse(text, true, out fit) && Enum.IsDefined(fit) && !int.TryParse(text, out _);
    }

    private static bool TryParseFilter(JsonElement element, out UiThemeFilter filter)
    {
        filter = UiThemeFilter.Linear;
        var text = element.ValueKind == JsonValueKind.String ? element.GetString() : null;

        return text is not null && Enum.TryParse(text, true, out filter) && Enum.IsDefined(filter) && !int.TryParse(text, out _);
    }

    //a hotspot is a point in art pixels, so it has the limit of a slice inset
    private static bool TryParseHotspot(JsonElement element, out SKPointI hotspot)
    {
        Span<int> values = stackalloc int[2];
        var parsed = TryParseInsets(element, values);
        hotspot = parsed ? new SKPointI(values[0], values[1]) : default;

        return parsed;
    }

    private static bool TryParseSlice(JsonElement element, out SKRectI slice)
    {
        Span<int> values = stackalloc int[4];
        var parsed = TryParseInsets(element, values);
        slice = parsed ? new SKRectI(values[0], values[1], values[2], values[3]) : default;

        return parsed;
    }

    //an array of exactly values.Length whole numbers, each from 0 to MAX_SLICE art pixels
    private static bool TryParseInsets(JsonElement element, Span<int> values)
        => TryParseWholeNumbers(element, values) && !values.ContainsAnyExceptInRange(0, MAX_SLICE);

    //an array of exactly values.Length whole numbers
    private static bool TryParseWholeNumbers(JsonElement element, Span<int> values)
    {
        if ((element.ValueKind != JsonValueKind.Array) || (element.GetArrayLength() != values.Length))
            return false;

        var i = 0;

        foreach (var item in element.EnumerateArray())
            if ((item.ValueKind != JsonValueKind.Number) || !item.TryGetInt32(out values[i++]))
                return false;

        return true;
    }

    private static Dictionary<string, SKColor> ParseColors(JsonElement root, Action<string, string> skip)
    {
        var colors = new Dictionary<string, SKColor>(StringComparer.OrdinalIgnoreCase);

        if (!TryGetObject(root, "colors", skip, out var colorsElement))
            return colors;

        foreach (var property in colorsElement.EnumerateObject())
        {
            var text = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : null;

            //only the two long forms: SKColor.TryParse also takes #RGB and #ARGB, which the format does not define
            if (text is { Length: 7 or 9 } && text.StartsWith('#') && SKColor.TryParse(text, out var color))
                colors[property.Name] = color;
            else
                skip($"color '{property.Name}'", "use #RRGGBB or #AARRGGBB");
        }

        return colors;
    }

    private static Dictionary<string, string> ParseFonts(JsonElement root, Action<string, string> skip)
    {
        var fonts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (!TryGetObject(root, "fonts", skip, out var fontsElement))
            return fonts;

        foreach (var property in fontsElement.EnumerateObject())
        {
            var file = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : null;

            if (!string.IsNullOrWhiteSpace(file))
                fonts[property.Name] = file;
            else
                skip($"font '{property.Name}'", "no file");
        }

        return fonts;
    }

    private static bool TryGetObject(JsonElement root, string name, Action<string, string> skip, out JsonElement element)
    {
        if (!root.TryGetProperty(name, out element))
            return false;

        if (element.ValueKind == JsonValueKind.Object)
            return true;

        skip(name, "must be an object");

        return false;
    }
}
