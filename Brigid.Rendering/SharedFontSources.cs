#region
using System.Runtime.CompilerServices;
using FontStashSharp;
using FontStashSharp.Interfaces;
using FontStashSharp.Rasterizers.StbTrueTypeSharp;
#endregion

namespace Brigid.Rendering;

/// <summary>
///     The font loader of every <see cref="FontSystem" /> of one <see cref="FontEngine" />. A FontSystem parses each font
///     that it adds into an unmanaged copy of the file, so each fallback face, added to every FontSystem, was copied
///     once for each face and style. This loader parses each array given to <see cref="Share" /> one time and gives the
///     same source to every FontSystem; any other array gets a source of its own.
/// </summary>
internal sealed class SharedFontSources : IFontLoader
{
    private readonly StbTrueTypeSharpLoader Loader = new(new StbTrueTypeSharpSettings());
    private readonly Dictionary<byte[], IFontSource> Shared = new(ReferenceEqualityComparer.Instance);

    /// <summary>The source of the last <see cref="Load" />, so the engine knows the sources of each FontSystem in order.</summary>
    public IFontSource? LastLoaded { get; private set; }

    public IFontSource Load(byte[] data)
        => LastLoaded = Shared.TryGetValue(data, out var source) ? source : Loader.Load(data);

    /// <summary>Parses <paramref name="data" /> now, so each later <see cref="Load" /> of this array gets one source.</summary>
    public void Share(byte[] data) => Shared.TryAdd(data, new KeptSource(Loader.Load(data)));

    /// <summary>
    ///     A shared source. <see cref="FontSystem.Dispose" /> disposes its sources, and the engine disposes a theme
    ///     display face that it retires, so a dispose from one FontSystem must not free the source of the others. The
    ///     source lives as long as the loader; its finalizer frees the unmanaged copy.
    /// </summary>
    private sealed class KeptSource(IFontSource source) : IFontSource
    {
        public void Dispose() { }

        public int? GetGlyphId(int codepoint) => source.GetGlyphId(codepoint);

        public int GetGlyphKernAdvance(int previousGlyphId, int glyphId, float fontSize)
            => source.GetGlyphKernAdvance(previousGlyphId, glyphId, fontSize);

        public void GetGlyphMetrics(int glyphId, float fontSize, out int advance, out int x0, out int y0, out int x1, out int y1)
            => source.GetGlyphMetrics(glyphId, fontSize, out advance, out x0, out y0, out x1, out y1);

        public void GetMetricsForSize(float fontSize, out int ascent, out int descent, out int lineHeight)
            => source.GetMetricsForSize(fontSize, out ascent, out descent, out lineHeight);

        public void RasterizeGlyphBitmap(int glyphId, float fontSize, byte[] buffer, int startIndex, int outWidth, int outHeight, int outStride)
            => source.RasterizeGlyphBitmap(glyphId, fontSize, buffer, startIndex, outWidth, outHeight, outStride);

        public float CalculateScaleForTextShaper(float fontSize) => source.CalculateScaleForTextShaper(fontSize);
    }
}
