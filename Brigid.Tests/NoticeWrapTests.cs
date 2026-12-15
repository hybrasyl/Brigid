#region
using Brigid.Rendering;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The launcher's notices wrap to the width of its panel: a long notice ended at "Repair it, or choose ano...".
/// </summary>
public sealed class NoticeWrapTests
{
    //one virtual px for each character
    private static float Width(string text) => text.Length;

    [Fact]
    public void ANoticeBreaksAtSpacesToFitTheWidth()
        => Assert.Equal(["aa bb", "cc"], SystemTextPainter.WrapWords("aa bb cc", 5, Width));

    //a word wider than the panel ran past its edge
    [Fact]
    public void AWordWiderThanTheLineBreaksAtTheLastCharacterThatFits()
        => Assert.Equal(["a", "longw", "ord b"], SystemTextPainter.WrapWords("a longword b", 5, Width));

    [Fact]
    public void AWordDoesNotBreakInASurrogatePair()
        => Assert.Equal(["ab", "\U0001F600c"], SystemTextPainter.WrapWords("ab\U0001F600c", 3, Width));

    [Fact]
    public void ExtraSpacesMakeNoEmptyLines()
        => Assert.Equal(["a b"], SystemTextPainter.WrapWords("  a   b  ", 5, Width));
}
