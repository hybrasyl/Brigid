#region
using Brigid.Data;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Rendering;

/// <summary>
///     The player's marker on a town map: the animated <c>tmuser.epf</c> of <c>national.dat</c>. Its point is
///     <see cref="POINT_X" /> px right of and <see cref="POINT_Y" /> px below its top left; a projection gives that pixel.
///     The town map of the retail layouts and the Map window of the new HUD (BRIG-202) use it. BRIG-205 replaces the legacy art.
/// </summary>
public static class TownMapMarker
{
    public const string FILE = "tmuser.epf";

    /// <summary>The time of one frame, in seconds.</summary>
    public const float FRAME_SECONDS = 0.083f;

    public const int POINT_X = 6;
    public const int POINT_Y = 19;

    /// <summary>
    ///     The frames of the marker, cached textures of <see cref="UiRenderer" /> that the caller must not dispose. Empty when
    ///     the file is absent; null with no renderer.
    /// </summary>
    public static Texture2D[]? LoadFrames()
    {
        if (UiRenderer.Instance is not { } renderer)
            return null;

        var frames = new Texture2D[UiRenderer.LoadLegacy(FILE, static file => DataContext.UserControls.GetNationalEpfFrameCount(file))];

        for (var i = 0; i < frames.Length; i++)
            frames[i] = renderer.GetNationalEpfTexture(FILE, i);

        return frames;
    }
}
