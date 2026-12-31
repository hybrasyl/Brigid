#region
using System.IO.Compression;
using System.Text;
using Brigid.Data.AssetPacks;
using Brigid.Definitions;
using Brigid.Networking.Definitions;
using Brigid.Rendering;
using Brigid.Screens;
using Brigid.Systems;
using Microsoft.Xna.Framework.Input;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-218: a theme choice applies in the lobby at once. Each lobby applies the saved theme, and a change makes the
///     lobby again; the active theme changes nothing. The rebuild keeps the connection only when the lobby is ready, and a
///     change waits while the lobby connects or a form or a message is open. The debug key steps to the next look.
/// </summary>
[Collection("AssetPackRegistry")]
public sealed class UiThemeChoicesTests : IDisposable
{
    public UiThemeChoicesTests() => AssetPackRegistry.ResetForTest();

    public void Dispose() => AssetPackRegistry.ResetForTest();

    private static void RegisterTheme(string packId, int priority)
    {
        var stream = new MemoryStream();

        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
        using (var entry = zip.CreateEntry(UiThemePack.THEME_ENTRY_NAME).Open())
            entry.Write(Encoding.UTF8.GetBytes("{}"));

        stream.Position = 0;

        Assert.True(AssetPackRegistry.RegisterForTest(
            new ZipArchive(stream, ZipArchiveMode.Read),
            new AssetPackManifest { SchemaVersion = 1, PackId = packId, ContentType = "ui_theme", Priority = priority }));
    }

    [Fact]
    public void ApplyChangesTheActiveThemeOnlyWhenItDiffers()
    {
        RegisterTheme("wood", 100);
        RegisterTheme("stone", 200);

        Assert.Equal("stone", AssetPackRegistry.GetUiThemePack()!.Manifest.PackId);
        Assert.False(UiThemeChoices.Apply(null));
        Assert.False(UiThemeChoices.Apply("STONE"));

        Assert.True(UiThemeChoices.Apply("wood"));
        Assert.Equal("wood", AssetPackRegistry.GetUiThemePack()!.Manifest.PackId);
        Assert.False(UiThemeChoices.Apply("wood"));

        Assert.True(UiThemeChoices.Apply(AssetPackRegistry.NO_UI_THEME));
        Assert.Null(AssetPackRegistry.GetUiThemePack());
        Assert.True(UiThemeChoices.IsActive(AssetPackRegistry.NO_UI_THEME));
    }

    //the world's Options saves the choice and applies it in one call
    [Fact]
    public void ChooseAlsoAppliesTheTheme()
    {
        RegisterTheme("wood", 100);
        RegisterTheme("stone", 200);
        var before = ClientSettings.UiTheme;

        try
        {
            UiThemeChoices.Choose("wood");

            Assert.Equal("wood", ClientSettings.UiTheme);
            Assert.Equal("wood", AssetPackRegistry.GetUiThemePack()!.Manifest.PackId);

            //the title face is set already, in the same frame
            ThemeArt.EnsureThemeFonts(_ => throw new InvalidOperationException("the choice did not set the title face"));
        } finally
        {
            UiThemeChoices.Save(before);
        }
    }

    //Automatic and the first theme are the same look, so a step from either goes to the second theme, then to None, then
    //back to Automatic
    [Fact]
    public void TheNextThemeIsTheNextEntryThatChangesTheLook()
    {
        RegisterTheme("wood", 100);
        RegisterTheme("stone", 200);
        var entries = UiThemeChoices.Installed();

        Assert.Equal("wood", UiThemeChoices.NextAfter(entries, null));
        Assert.Equal("wood", UiThemeChoices.NextAfter(entries, "stone"));

        UiThemeChoices.Apply("wood");
        Assert.Equal(AssetPackRegistry.NO_UI_THEME, UiThemeChoices.NextAfter(entries, "wood"));

        UiThemeChoices.Apply(AssetPackRegistry.NO_UI_THEME);
        Assert.Null(UiThemeChoices.NextAfter(entries, AssetPackRegistry.NO_UI_THEME));
    }

    [Fact]
    public void WithNoThemeInstalled_TheNextThemeIsTheStoredOne()
        => Assert.Equal("goth", UiThemeChoices.NextAfter(UiThemeChoices.Installed(), "goth"));

    [Theory]
    [InlineData(true, ConnectionState.Login, LobbyStart.KeepConnection)]
    [InlineData(false, ConnectionState.Login, LobbyStart.Fresh)]
    [InlineData(true, ConnectionState.Disconnected, LobbyStart.Offline)]
    [InlineData(false, ConnectionState.Disconnected, LobbyStart.Offline)]
    public void TheRebuildKeepsTheConnectionOnlyWhenTheLobbyIsReady_AndAnOfflineLobbyStaysOffline(bool ready, ConnectionState state, LobbyStart expected)
        => Assert.Equal(expected, LobbyLoginScreen.RebuildStart(ready, state));

    //Enter behind the open Config panel pressed the last menu button (Homepage, Story), and a held Enter pressed it at
    //each key repeat
    [Fact]
    public void EnterRepeatsTheLastButtonOnlyWithNothingOpenAndOncePerPress()
    {
        var enter = new KeyDownEvent { Key = Keys.Enter };

        Assert.True(LobbyLoginScreen.RepeatsLastButton(enter, 0, false, false));
        Assert.False(LobbyLoginScreen.RepeatsLastButton(enter, 0, false, configOpen: true));
        Assert.False(LobbyLoginScreen.RepeatsLastButton(new KeyDownEvent { Key = Keys.Enter, IsRepeat = true }, 0, false, false));
        Assert.False(LobbyLoginScreen.RepeatsLastButton(enter, 1, false, false));
        Assert.False(LobbyLoginScreen.RepeatsLastButton(new KeyDownEvent { Key = Keys.Enter, Modifiers = KeyModifiers.Ctrl }, 0, false, false));
        Assert.False(LobbyLoginScreen.RepeatsLastButton(enter, 0, true, false));
    }

    [Theory]
    [InlineData(true, ConnectionState.Login, false, false, false)]
    [InlineData(true, ConnectionState.Login, true, false, true)]
    [InlineData(false, ConnectionState.Connecting, false, true, true)]
    [InlineData(false, ConnectionState.Lobby, false, true, true)]
    [InlineData(false, ConnectionState.Login, false, true, true)]
    [InlineData(false, ConnectionState.Disconnected, false, true, false)]
    //the greeting wait ended with no greeting: the change does not wait for a greeting that does not come
    [InlineData(false, ConnectionState.Connecting, false, false, false)]
    [InlineData(false, ConnectionState.Login, false, false, false)]
    [InlineData(false, ConnectionState.Login, true, false, true)]
    public void AThemeChangeWaitsWhileTheLobbyWaitsForItsGreetingOrIsBusy(
        bool ready,
        ConnectionState state,
        bool busy,
        bool waitingForGreeting,
        bool waits)
        => Assert.Equal(waits, LobbyLoginScreen.ThemeChangeWaits(ready, state, busy, waitingForGreeting));

    //a live change gives the theme art the new pack, so a part of the old pack does not stay in its caches
    [Fact]
    public void TheThemeArtFollowsALiveChangeOfTheme()
    {
        using var framed = UiThemeTests.BuildPack(
            """{ "parts": { "frame.panel": { "file": "frame.png" } } }""",
            ("frame.png", UiThemeTests.Png(6, 6)));
        using var bare = UiThemeTests.BuildPack("{}");

        try
        {
            AssetPackRegistry.SetUiThemeForTests(framed);
            Assert.True(ThemeArt.HasPart(ThemeRoles.FramePanel));

            AssetPackRegistry.SetUiThemeForTests(bare);
            Assert.False(ThemeArt.HasPart(ThemeRoles.FramePanel));

            AssetPackRegistry.SetUiThemeForTests(framed);
            Assert.True(ThemeArt.HasPart(ThemeRoles.FramePanel));
        }
        finally
        {
            AssetPackRegistry.SetUiThemeForTests(null);
        }
    }
}
