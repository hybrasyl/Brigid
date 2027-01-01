#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Data.AssetPacks;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Systems;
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

    //the batch takes premultiplied colours, so each theme colour is premultiplied where it is read
    [Fact]
    public void ATranslucentThemeColour_IsPremultiplied()
    {
        Install("""{ "colors": { "text": "#80FF8040", "button.icon": "#80FF8040", "icon": "#80FF8040" } }""");
        var expected = Color.FromNonPremultiplied(0xFF, 0x80, 0x40, 0x80);

        Assert.Equal(expected, Label(ThemeRoles.Text, null).DrawnForegroundColor);
        Assert.Equal(expected, IconArt.ColourOf(ThemeRoles.IconWindowMap));
        Assert.Equal(expected, ButtonLook.PaintOf(Host(), ThemeRoles.IconWindowMap, ButtonFaceState.Normal).Lines);
    }

    //a line in a place outside its clip gives the batch nothing, so the draw runs with no batch
    [Fact]
    public void TheDrawOfALabel_FitsItsText()
    {
        var label = new UILabel
        {
            Text = "Reconnect",
            Width = 40,
            Height = 14,
            PaddingTop = 500,
            VerticalAlignment = VerticalAlignment.Top,
            FontStyle = FontStyle.Button,
            FitMargin = 0
        };
        var full = label.FittedLine.Size;

        label.Draw(null!);

        Assert.True(label.FittedLine.Size < full);
    }

    [Theory]
    [InlineData(true, ButtonFaceState.Normal)]
    [InlineData(false, ButtonFaceState.Disabled)]
    public void TheDrawOfAnIconButton_GivesTheIconItsState(bool enabled, ButtonFaceState state)
    {
        var button = new IconButton(ThemeRoles.IconWindowMap, new Rectangle(0, 0, 16, 16)) { Enabled = enabled };
        new UIPanel().AddChild(button);

        button.Draw(null!);

        Assert.Equal(state, button.Children.OfType<RoleIcon>().Single().OnButton);
    }

    //a pressed icon moves out of its own bounds, and its art moves whole
    [Theory]
    [InlineData(ButtonFaceState.Normal, 0)]
    [InlineData(ButtonFaceState.Pressed, 1)]
    public void APressedIcon_KeepsItsSize(ButtonFaceState state, int move)
    {
        Install(ALL);

        Assert.Equal(new Rectangle(2 + move, 2 + move, 12, 12), ButtonLook.IconBounds(Host(), new Rectangle(2, 2, 12, 12), state));
    }

    //an option of the Dialogue window is a label in a button box: its long text draws smaller too
    [Fact]
    public void AnOptionTooWideForItsBox_DrawsSmaller()
    {
        var option = new BorderedLabel(ButtonTier.Normal) { Text = "A long answer to the question", Width = 90 };
        option.FitToWidth();

        Assert.True(option.FittedLine.Size < FontEngine.Instance.SizeOf(TextSize.Normal, FontStyle.Button));
    }

    //the link of the lobby draws as each other label: with the edge of the theme
    [Fact]
    public void ALink_HasTheEdgeOfTheTheme()
    {
        Install(ALL);
        var link = new LinkLabel { Text = "Update", FontStyle = FontStyle.Bold, ForegroundColor = Color.Red };
        Host().AddChild(link);

        link.ApplyForegroundRole();

        Assert.Equal(Grey(15), link.DrawnEdgeColor);
        Assert.Equal(TextRenderer.MeasureWidth("Update", null, 0f, true, FontStyle.Bold), link.MeasureTextWidth());
    }

    //the text and its edge draw the same runs: a code has no width and starts a run
    [Fact]
    public void TheRunsOfAText_AreTheTextBetweenItsCodes()
    {
        const string TEXT = "{=cab{=ade";
        var size = FontEngine.Instance.SizeOf(TextSize.Normal, FontStyle.Regular);

        var runs = TextRenderer.RunsOf(TEXT, true, size, 0f, FontStyle.Regular);

        Assert.Equal(["ab", "de"], runs.Select(run => TEXT.Substring(run.Start, run.Length)));
        Assert.Equal(0f, runs[0].X);
        Assert.InRange(runs[1].X, 1f, TextRenderer.MeasureWidth("ab", size) + 1f);
        Assert.Equal([(0, TEXT.Length, 0f)], TextRenderer.RunsOf(TEXT, false, size, 0f, FontStyle.Regular));
    }

    //a number keeps no space for a descender, so it goes lower in a low box
    [Fact]
    public void ANumber_IsLowerInALowBox()
    {
        float Y(bool noDescenders)
            => new UILabel { Text = "120", Width = 40, Height = 12, VerticalAlignment = VerticalAlignment.Center, CentersCapitals = true, NoDescenders = noDescenders }
                .SingleLineY(0, 12);

        Assert.True(Y(true) > Y(false));
    }

    [Fact]
    public void TheChoiceOfTheButtonFont_ShowsAndIsSaved()
    {
        var folder = Directory.CreateTempSubdirectory("brigid-button-font-").FullName;
        var snapshot = Path.Combine(folder, "brigid.cfg");
        ClientSettings.Save(snapshot);

        try
        {
            ClientSettings.Load();
            ClientChoices.SetButtonFont("Salsa");
            Assert.Equal("Salsa", FontEngine.Instance.ButtonFontName);

            ClientSettings.ButtonFont = null;
            ClientSettings.Load();
            Assert.Equal("Salsa", ClientSettings.ButtonFont);

            ClientChoices.SetButtonFont(null);
            ClientSettings.ButtonFont = "Salsa";
            ClientSettings.Load();
            Assert.Null(ClientSettings.ButtonFont);
        } finally
        {
            ClientSettings.Load(snapshot);
            ClientSettings.Save();
            Directory.Delete(folder, true);
        }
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
