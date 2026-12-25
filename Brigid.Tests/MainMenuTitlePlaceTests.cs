#region
using System.IO.Compression;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.LobbyLogin;
using Brigid.Data.AssetPacks;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>The area that a theme gives the title of the main menu (<c>menu_title</c>).</summary>
[Collection("AssetPackRegistry")]
public sealed class MainMenuTitlePlaceTests : IDisposable
{
    public MainMenuTitlePlaceTests()
    {
        FontEngine.Initialize(0);
        AssetPackRegistry.ResetForTest();
    }

    public void Dispose() => AssetPackRegistry.ResetForTest();

    private static void InstallTheme(string themeJson)
    {
        var stream = new MemoryStream();

        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
        using (var writer = new StreamWriter(archive.CreateEntry(UiThemePack.THEME_ENTRY_NAME).Open()))
            writer.Write(themeJson);

        Assert.True(
            AssetPackRegistry.RegisterForTest(
                new ZipArchive(stream, ZipArchiveMode.Read),
                new AssetPackManifest { SchemaVersion = 1, PackId = "title-test", ContentType = "ui_theme" }));

        Assert.NotNull(AssetPackRegistry.GetUiThemePack());
    }

    private static Rectangle BoundsOf(UIElement element) => new(element.X, element.Y, element.Width, element.Height);

    private static Rectangle TitleOf(MainMenuControl menu) => BoundsOf(menu.FindChild<DisplayTitle>("title")!);

    [Fact]
    public void WithNoThemeTheTitleIsAtTheTop()
        => Assert.Equal(new Rectangle(100, 40, 440, 90), TitleOf(new MainMenuControl()));

    [Fact]
    public void AThemeThatGivesNoPlaceKeepsTheTitleAtTheTop()
    {
        InstallTheme("{ }");

        Assert.Equal(new Rectangle(100, 40, 440, 90), TitleOf(new MainMenuControl()));
    }

    [Fact]
    public void AThemeCanCentreTheTitleClearOfTheButtons()
    {
        InstallTheme("""{ "menu_title": { "place": "center" } }""");

        var menu = new MainMenuControl();
        var title = TitleOf(menu);

        Assert.Equal(menu.Width, title.Left + title.Right);
        Assert.Equal(menu.Height, title.Top + title.Bottom);
        Assert.False(title.Intersects(BoundsOf(menu.FindChild<UIPanel>("buttons")!)));
    }

    [Fact]
    public void AThemeGivesTheSizeOfACentredTitle()
    {
        InstallTheme("""{ "menu_title": { "place": "center", "size": [300, 200] } }""");

        Assert.Equal(new Rectangle(170, 140, 300, 200), TitleOf(new MainMenuControl()));
    }

    [Theory]
    [InlineData(-8, 16, 162, 156)]
    [InlineData(640, 480, 340, 280)]
    [InlineData(-640, -480, 0, 0)]
    public void AnOffsetMovesACentredTitleInsideTheScreen(int x, int y, int left, int top)
    {
        InstallTheme($$"""{ "menu_title": { "place": "center", "size": [300, 200], "offset": [{{x}}, {{y}}] } }""");

        Assert.Equal(new Rectangle(left, top, 300, 200), TitleOf(new MainMenuControl()));
    }

    [Fact]
    public void ATitleAtTheTopUsesNoSizeAndNoOffset()
    {
        InstallTheme("""{ "menu_title": { "place": "top", "size": [300, 200], "offset": [9, 9] } }""");

        Assert.Equal(new Rectangle(100, 40, 440, 90), TitleOf(new MainMenuControl()));
    }
}
