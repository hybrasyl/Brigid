#region
using Brigid.Rendering;
using Chaos.DarkAges.Definitions;
#endregion

namespace Brigid.Tests;

/// <summary>Icons with no texture, for the tests of the controls that show item icons.</summary>
internal static class TestIcons
{
    /// <summary>An icon whose offset holds the sprite and the colour, so a test can tell which item it shows.</summary>
    internal static IconTexture? FakeIcon(ushort sprite, DisplayColor color) => new IconTexture(null!, sprite, (int)color);
}
