#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Data.AssetPacks;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The text and the icons on a button (BRIG-251): the order of the theme colours, the look with none of them, and the
///     flat look of a disabled button.
/// </summary>
[Collection("FontEngine")]
public sealed class ButtonLookTests : IDisposable
{
    private const string ALL =
        """
        { "colors": {
            "text": "#010101", "text.disabled": "#020202", "button.text": "#030303", "button.text.edge": "#80040404",
            "button.text.pressed": "#050505", "button.text.disabled": "#060606", "button.icon": "#070707",
            "button.icon.fill": "#080808", "button.icon.fill.hover": "#090909", "button.icon.fill.pressed": "#0A0A0A",
            "button.icon.edge": "#0B0B0B", "icon": "#0C0C0C", "icon.window.mail": "#0D0D0D", "icon.hud.gold": "#0E0E0E",
            "text.edge": "#0F0F0F" } }
        """;

    private UiThemePack? Theme;

    public ButtonLookTests() => FontEngine.Initialize(0);

    public void Dispose()
    {
        FontEngine.Instance.SetButtonFont(null);
        AssetPackRegistry.SetUiThemeForTests(null);
        Theme?.Dispose();
    }

    [Theory]
    [InlineData(ButtonFaceState.Normal, 3)]
    [InlineData(ButtonFaceState.Hover, 3)]
    [InlineData(ButtonFaceState.Pressed, 5)]
    public void ATextOnAButton_TakesTheColourOfItsState_AndTheEdge(ButtonFaceState state, int colour)
    {
        Install(ALL);
        var label = Label(ThemeRoles.Text, state);

        Assert.Equal(Grey(colour), label.DrawnForegroundColor);
        Assert.Equal(Color.FromNonPremultiplied(4, 4, 4, 0x80), label.DrawnEdgeColor);
        Assert.Equal(state == ButtonFaceState.Pressed ? 1 : 0, ButtonLook.PressOffset(label, state));
    }

    [Fact]
    public void ADisabledText_IsFlat()
    {
        Install(ALL);
        var label = Label(ThemeRoles.TextDisabled, ButtonFaceState.Disabled);

        Assert.Equal(Grey(6), label.DrawnForegroundColor);
        Assert.Null(label.DrawnEdgeColor);

        //a dim text on an enabled button, as G of Inspect, has no edge too
        Assert.Null(Label(ThemeRoles.TextDisabled, ButtonFaceState.Normal).DrawnEdgeColor);
    }

    //the disabled colour of the text is for the faded face, so a disabled tab and a dimmed button have that face too
    [Theory]
    [InlineData(ALL, ThemeRoles.ButtonDisabled, ButtonFaceState.Disabled)]
    [InlineData("{}", ThemeRoles.TabNormal, ButtonFaceState.Normal)]
    public void ADisabledTabAndADimmedButton_HaveTheFadedFace(string theme, string tabFace, ButtonFaceState buttonFace)
    {
        Install(theme);
        var tab = new SelectableTab("Conquest", 60, ButtonTier.Normal);
        var button = new TextButton("G", 14, ButtonTier.Small);
        var host = Host();
        host.AddChild(tab);
        host.AddChild(button);
        Assert.Equal(ThemeRoles.TabNormal, tab.FaceRole);

        tab.SetEnabled(false);
        button.SetDimmed(true);

        Assert.Equal(tabFace, tab.FaceRole);
        Assert.Equal(buttonFace, button.State);
    }

    [Fact]
    public void ATextThatIsNotOnAButton_KeepsItsColour()
    {
        Install(ALL);
        var label = Label(ThemeRoles.Text, null);

        Assert.Equal(Grey(1), label.DrawnForegroundColor);
        Assert.Equal(Grey(15), label.DrawnEdgeColor);
    }

    [Theory]
    [InlineData(ButtonFaceState.Normal)]
    [InlineData(ButtonFaceState.Pressed)]
    public void AThemeWithNoButtonColours_DrawsAsBefore(ButtonFaceState state)
    {
        Install("""{ "colors": { "text": "#010101" } }""");
        var label = Label(ThemeRoles.Text, state);

        Assert.Equal(Grey(1), label.DrawnForegroundColor);
        Assert.Null(label.DrawnEdgeColor);
        Assert.Equal(0, ButtonLook.PressOffset(label, state));
        Assert.Equal(new IconPaint(null), ButtonLook.PaintOf(label, ThemeRoles.IconWindowMail, state));
    }

    [Theory]
    [InlineData(ButtonFaceState.Normal, 8)]
    [InlineData(ButtonFaceState.Hover, 9)]
    [InlineData(ButtonFaceState.Pressed, 10)]
    public void AnIconOnAButton_HasLinesAFillAndAnEdge(ButtonFaceState state, int fill)
    {
        Install(ALL);

        Assert.Equal(new IconPaint(Grey(7), Grey(fill), Grey(11)), ButtonLook.PaintOf(Host(), ThemeRoles.IconWindowMap, state));
    }

    //the colour of the icon, then button.icon on a button, then icon, then the white of the image
    [Fact]
    public void TheColourOfAnIcon_HasOneOrder()
    {
        Install(ALL);
        Assert.Equal(Grey(13), ButtonLook.PaintOf(Host(), ThemeRoles.IconWindowMail, ButtonFaceState.Normal).Lines);
        Assert.Equal(Grey(13), IconArt.ColourOf(ThemeRoles.IconWindowMail));
        Assert.Equal(Grey(12), IconArt.ColourOf(ThemeRoles.IconWindowMap));

        Install("""{ "colors": { "icon": "#0C0C0C" } }""");
        Assert.Equal(Grey(12), ButtonLook.PaintOf(Host(), ThemeRoles.IconWindowMap, ButtonFaceState.Normal).Lines);

        Install("{}");
        Assert.Null(IconArt.ColourOf(ThemeRoles.IconWindowMap));
    }

    [Fact]
    public void AnIconWithItsOwnColours_TakesOnlyTheColourOfItsRole()
    {
        Install(ALL);

        Assert.Equal(new IconPaint(Grey(14)), ButtonLook.PaintOf(Host(), ThemeRoles.IconHudGold, ButtonFaceState.Normal));
        Assert.Null(IconArt.ColourOf(ThemeRoles.IconTradeAccepted));
        Assert.Null(IconArt.ColourOf(ThemeRoles.IconInventoryGoldBag));
    }

    [Fact]
    public void AnUnthemedButton_TakesNoButtonColours()
    {
        Install(ALL);
        var button = new TextButton("OK", 40, ButtonTier.Normal);

        Assert.Equal(ThemeRoles.Text, ButtonLook.TextRole(button, ButtonFaceState.Pressed, ThemeRoles.Text));
        Assert.Null(ButtonLook.TextEdge(button, ButtonFaceState.Normal, ThemeRoles.Text));
    }

    [Fact]
    public void AClosedIconHasAFill_AndAnArrowHasNone()
    {
        Assert.NotNull(BuiltInArt.FillOf(ThemeRoles.IconWindowMail));
        Assert.NotNull(BuiltInArt.FillOf(ThemeRoles.IconWindowDetails));
        Assert.Null(BuiltInArt.FillOf(ThemeRoles.IconPanelSwapSides));
        Assert.Null(BuiltInArt.FillOf(ThemeRoles.IconChatAdd));
    }

    [Fact]
    public void ATextTooWideForItsButton_DrawsSmaller()
    {
        var engine = FontEngine.Instance;
        var button = new TextButton("Reconnect", 40, ButtonTier.Normal);
        var label = button.Children.OfType<UILabel>().Single();
        label.FitToWidth();
        var (width, size) = label.FittedLine;

        Assert.True(width <= label.Width, $"{width} in {label.Width}");
        Assert.True(size < engine.SizeOf(TextSize.Normal, FontStyle.Button));

        button.SetText("OK");
        Assert.Equal(engine.SizeOf(TextSize.Normal, FontStyle.Button), label.FittedLine.Size);
    }

    [Fact]
    public void ASymbol_DrawsInTheActiveFace()
    {
        var button = new TextButton("\u21BA", 14, ButtonTier.Small);
        var label = button.Children.OfType<UILabel>().Single();
        Assert.Equal(FontStyle.Regular, label.FontStyle);

        button.SetText("R");
        Assert.Equal(FontStyle.Button, label.FontStyle);
    }

    [Fact]
    public void TheButtonFont_IsThePlayersChoice_ElseTheDefault()
    {
        var engine = FontEngine.Instance;
        Assert.Equal(FontEngine.DEFAULT_BUTTON_FONT, engine.ButtonFontName);

        var generation = engine.Generation;
        engine.SetButtonFont("salsa");
        Assert.Equal("Salsa", engine.ButtonFontName);
        Assert.NotEqual(generation, engine.Generation);

        engine.SetButtonFont("a font of a later version");
        Assert.Equal(FontEngine.DEFAULT_BUTTON_FONT, engine.ButtonFontName);
    }

    [Fact]
    public void ThePicker_GivesTheNameOfTheFont_AndNullForTheThemesFont()
    {
        var picker = new ButtonFontPicker(320, "LAILA BOLD");
        var chosen = new List<string?>();
        picker.FontChosen += chosen.Add;
        Assert.Equal("Laila Bold", picker.Choice.SelectedText);

        picker.Choose(0);
        picker.Choose(1);
        Assert.Equal([null, FontEngine.ButtonFontNames[0]], chosen);

        picker.ShowStored("no such font");
        Assert.Equal(ButtonFontPicker.THEME_DEFAULT, picker.Choice.SelectedText);
        Assert.Equal(2, chosen.Count);
    }

    [Fact]
    public void ATextOnAPanel_HasTheEdgeOfTheTheme_ButNotADisabledOrAShadowedText()
    {
        Install(ALL);
        Assert.Equal(Grey(15), Label(ThemeRoles.Text, null).DrawnEdgeColor);
        Assert.Null(Label(ThemeRoles.TextDisabled, null).DrawnEdgeColor);

        var shadowed = Label(ThemeRoles.Text, null);
        shadowed.ShadowStyle = ShadowStyle.BottomRight;
        shadowed.ApplyForegroundRole();
        Assert.Null(shadowed.DrawnEdgeColor);

        Install("{}");
        Assert.Null(Label(ThemeRoles.Text, null).DrawnEdgeColor);
    }

    //the title of a window has the button font, and a title that is too wide draws smaller, not cut
    [Fact]
    public void AWindowTitle_HasTheButtonFont_AndFitsItsRow()
    {
        var label = new UILabel { Text = "Mail", Width = 60, Height = 14 };
        ThemedText.AsWindowTitle(label);
        label.FitToWidth();
        var full = label.FittedLine.Size;

        Assert.Equal(FontStyle.Button, label.FontStyle);
        Assert.Equal(FontEngine.Instance!.SizeOf(TextSize.Normal, FontStyle.Button), full);

        label.Text = "Group Recruitment";
        label.FitToWidth();
        Assert.True(label.FittedLine.Size < full);
    }

    private static Color Grey(int value) => new(value, value, value);

    private static UIPanel Host() => new() { UseTheme = true };

    private static UILabel Label(string role, ButtonFaceState? state)
    {
        var label = new UILabel { Text = "OK", OnButton = state };
        Host().AddChild(label);
        label.SetForegroundRole(role);
        label.ApplyForegroundRole();

        return label;
    }

    private void Install(string json)
    {
        Theme?.Dispose();
        var (archive, _) = TestPacks.Archive(new() { [UiThemePack.THEME_ENTRY_NAME] = System.Text.Encoding.UTF8.GetBytes(json) });
        Theme = new UiThemePack(archive, TestPacks.Manifest("ui_theme", "button-look"));
        AssetPackRegistry.SetUiThemeForTests(Theme);
    }
}
