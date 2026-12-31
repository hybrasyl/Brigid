using Brigid.Data;
using Brigid.Rendering;
using Xunit;

namespace Brigid.Tests;

/// <summary>A damaged legacy file must not stop the client when a window asks for its image.</summary>
[Collection("DataDiagnostics")]
public sealed class UiRendererLegacyTests
{
    [Fact]
    public void AnImageThatDoesNotLoad_GivesNoImageAndOneLogLine()
    {
        var lines = new List<string>();
        var original = DataDiagnostics.Log;
        DataDiagnostics.Log = lines.Add;

        try
        {
            Assert.Null(UiRenderer.LoadLegacy<int, string>(7, static _ => throw new InvalidDataException("cut short")));
        } finally
        {
            DataDiagnostics.Log = original;
        }

        Assert.Equal("[ui] the legacy image 7 did not load: InvalidDataException: cut short", Assert.Single(lines));
    }

    [Fact]
    public void AnImageThatLoads_ComesBack() => Assert.Equal("7", UiRenderer.LoadLegacy(7, static key => key.ToString()));
}
