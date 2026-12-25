#region
using Brigid.Rendering;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>The key of a frame of a file ignores the case of the file name, as the archives do (BRIG-227).</summary>
public sealed class FileFrameComparerTests
{
    [Fact]
    public void TwoCasesOfAName_AreOneKey()
    {
        var comparer = FileFrameComparer.Instance;

        Assert.True(comparer.Equals(("_nui_nat.spf", 2), ("_NUI_Nat.SPF", 2)));
        Assert.Equal(comparer.GetHashCode(("_nui_nat.spf", 2)), comparer.GetHashCode(("_NUI_Nat.SPF", 2)));
    }

    [Fact]
    public void AnotherFrameOrName_IsAnotherKey()
    {
        var comparer = FileFrameComparer.Instance;

        Assert.False(comparer.Equals(("a.epf", 1), ("a.epf", 2)));
        Assert.False(comparer.Equals(("a.epf", 1), ("b.epf", 1)));
    }
}
