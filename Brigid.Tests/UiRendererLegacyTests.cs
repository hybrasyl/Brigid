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

    //with no data loaded each legacy read throws, as a damaged file does, so this sees a read outside of LoadLegacy
    [Fact]
    public void EachLegacyReadOfTheRenderer_TakesADamagedFile()
    {
        Assert.Null(DataContext.UserControls);
        var original = DataDiagnostics.Log;
        var lines = 0;
        DataDiagnostics.Log = _ => lines++;

        try
        {
            using var renderer = new UiRenderer(null!);

            Assert.Null(renderer.GetNationBadge(200));
            Assert.Null(renderer.GetLegendMarkIcon(200));
            Assert.Equal(0, renderer.GetEpfFrameCount("legends.epf"));
        } finally
        {
            DataDiagnostics.Log = original;
        }

        Assert.Equal(2, lines);
    }

    [Fact]
    public void AnImageThatLoads_ComesBack() => Assert.Equal("7", UiRenderer.LoadLegacy(7, static key => key.ToString()));
}
