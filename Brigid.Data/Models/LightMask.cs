namespace Brigid.Data.Models;

public sealed class LightMask
{
    public required int Height { get; init; }
    public required byte[] Pixels { get; init; }
    public required int Width { get; init; }

    /// <summary>The empty mask, which lights no pixel and no tile.</summary>
    public static LightMask None { get; } = new() { Pixels = [], Width = 0, Height = 0 };

    /// <summary>False for the empty mask of a frame that cannot be read, which lights no pixel and no tile.</summary>
    public bool Lights => (Width > 0) && (Height > 0);
}