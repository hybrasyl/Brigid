#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Systems;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.LobbyLogin;

/// <summary>
///     The Config panel of the main menu (BRIG-218): the client's own settings, in a framed panel at the left of the menu.
///     The sections are Look (the theme, the font of the buttons, the font with its preview, the toasts), Sound (three volumes), Window (the window size) and Start
///     (whether the launcher shows at each start). The data folder is only on the launcher, and the server-backed settings
///     stay in the world's Options, as they need a world connection.
///     <para>
///         The panel changes no setting itself. It raises an event for each change, and the lobby screen makes the change
///         through <see cref="ClientChoices" /> (or <see cref="UiThemeChoices" /> for the theme), as the world's Options and
///         pause menu do, then gives the result back through the <c>Set</c> methods. It is not modal and not on the control
///         stack: the menu buttons stay usable beside it. The gear, the X, Escape or a press on the menu background closes
///         it. The panel has one size with or without a theme, and every child has a lowercase name.
///     </para>
/// </summary>
public sealed class ConfigPanelControl : FramePanel
{
    private const int PADDING = TitleRowSizes.PADDING;
    private const int TITLE_HEIGHT = TitleRowSizes.HEIGHT;
    private const int CLOSE_SIZE = TitleRowSizes.BUTTON;

    private const int ROW_H = ButtonTiers.NORMAL;
    private const int ROW_GAP = 4;
    private const int HEADER_H = 14;
    private const int SECTION_GAP = 8;

    private const int SLIDER_STRIDE = 20;
    private const int FONT_W = 160;
    private const int TOAST_GAP = 12;
    private const int CHECK_LABEL_GAP = 6;
    private const int STEPPER_W = 140;

    private readonly TextButton FontButton;
    private readonly VolumeSliders Volumes;
    private readonly Stepper WindowSize;

    public event Action<string?>? ThemeChosen;
    public event Action<string?>? ButtonFontChosen;
    public event Action? FontRequested;
    public event Action<bool>? ShowToastsChanged;
    public event Action<int>? SoundVolumeChanged;
    public event Action<int>? MusicVolumeChanged;
    public event Action<int>? AmbienceVolumeChanged;

    /// <summary>Raised with -1 or 1 when the player steps the window size down or up.</summary>
    public event Action<int>? WindowSizeStepped;

    public event Action<bool>? ShowLauncherAtStartChanged;

    /// <summary>The theme row. Internal for the tests.</summary>
    internal ThemePicker Theme { get; }

    /// <summary>The row of the button font. Internal for the tests.</summary>
    internal ButtonFontPicker ButtonFont { get; }

    internal LabeledCheckBox ShowToasts { get; }
    internal LabeledCheckBox ShowLauncherAtStart { get; }
    internal TextButton CloseButton { get; }

    /// <summary>The text of the font button. Internal for the tests.</summary>
    internal string FontText => FontButton.Text;

    /// <summary>The volumes that the sliders show. Internal for the tests.</summary>
    internal (int Sound, int Music, int Ambience) VolumesShown => (Volumes.Sound, Volumes.Music, Volumes.Ambience);

    /// <summary>The window size stepper. Internal for the tests.</summary>
    internal Stepper WindowSizeStepper => WindowSize;

    /// <param name="bounds">The place of the panel in the menu.</param>
    /// <param name="themes">The entries of the theme row (<see cref="UiThemeChoices.Installed" />).</param>
    public ConfigPanelControl(Rectangle bounds, IReadOnlyList<UiThemeChoices.Entry> themes)
    {
        Name = "config";
        Visible = false;
        UseTheme = true;
        base.SetBounds(bounds);

        var width = Width - 2 * PADDING;
        var x = PADDING;
        var y = PADDING;

        //the title keeps the place of two buttons clear at each end, as the title row of the new HUD does
        var title = ThemedText.Label("title", ThemeRoles.TextTitle, HorizontalAlignment.Center);
        ThemedText.AsWindowTitle(title);
        title.Text = "Config";
        title.SetBounds(new Rectangle(x + TitleRowSizes.CLEAR, y, width - 2 * TitleRowSizes.CLEAR, TITLE_HEIGHT));
        AddChild(title);

        CloseButton = new TextButton("X", CLOSE_SIZE, ButtonTier.Small)
        {
            Name = "close",
            TooltipLines = ButtonTooltip.Text("Close"),
            X = Width - PADDING - CLOSE_SIZE,
            Y = y + (TITLE_HEIGHT - CLOSE_SIZE) / 2
        };

        CloseButton.Clicked += Close;
        AddChild(CloseButton);
        y += TITLE_HEIGHT + ROW_GAP;

        //look: the theme row is first in the section, so that its open list covers the rows below it
        AddHeader("look_header", "Look", x, ref y, width);

        //the open list stays inside the panel with any number of themes
        Theme = new ThemePicker(width, ROW_H, themes, null)
        {
            Name = "theme",
            X = x,
            Y = y,
            ZIndex = 2,
            MaxListRows = (Height - PADDING - y) / ROW_H - 1
        };

        Theme.ThemeChosen += value => ThemeChosen?.Invoke(value);
        AddChild(Theme);
        y += ROW_H + ROW_GAP;

        ButtonFont = new ButtonFontPicker(width, null)
        {
            Name = "button_font",
            X = x,
            Y = y,
            ZIndex = 1
        };

        ButtonFont.FontChosen += name => ButtonFontChosen?.Invoke(name);
        AddChild(ButtonFont);
        y += ROW_H + ROW_GAP;

        FontButton = new TextButton(ClientChoices.FontLabel(string.Empty), FONT_W, ButtonTier.Normal) { Name = "font", X = x, Y = y };
        FontButton.Clicked += () => FontRequested?.Invoke();
        AddChild(FontButton);

        ShowToasts = AddCheck("show_toasts", "Show toasts", x + FONT_W + TOAST_GAP, y, x + width);
        ShowToasts.CheckedChanged += show => ShowToastsChanged?.Invoke(show);
        y += ROW_H + ROW_GAP;

        var preview = FontPreview.Label(width);
        preview.X = x;
        preview.Y = y;
        AddChild(preview);
        y += preview.Height + SECTION_GAP;

        //sound: applied at once, as in the pause menu
        AddHeader("sound_header", "Sound", x, ref y, width);
        Volumes = new VolumeSliders(SLIDER_STRIDE) { X = x, Y = y };
        Volumes.SoundChanged += volume => SoundVolumeChanged?.Invoke(volume);
        Volumes.MusicChanged += volume => MusicVolumeChanged?.Invoke(volume);
        Volumes.AmbienceChanged += volume => AmbienceVolumeChanged?.Invoke(volume);
        AddChild(Volumes);
        y += Volumes.Height + SECTION_GAP;

        //window: applied at once, as Alt+Enter does
        AddHeader("window_header", "Window", x, ref y, width);
        WindowSize = new Stepper(STEPPER_W, ButtonTier.Normal) { Name = "window_size", X = x, Y = y };
        WindowSize.Previous += () => WindowSizeStepped?.Invoke(-1);
        WindowSize.Next += () => WindowSizeStepped?.Invoke(1);
        AddChild(WindowSize);
        y += ROW_H + SECTION_GAP;

        //start: the data folder is only on the launcher, which this box shows at each start
        AddHeader("start_header", "Start", x, ref y, width);
        ShowLauncherAtStart = AddCheck("show_launcher", ClientChoices.SHOW_LAUNCHER_AT_START, x, y, x + width);
        ShowLauncherAtStart.CheckedChanged += show => ShowLauncherAtStartChanged?.Invoke(show);
        ContentBottom = y + ROW_H + PADDING;
    }

    /// <summary>The lowest content of the panel, from its top. Internal for the tests, which check that the content fits.</summary>
    internal int ContentBottom { get; }

    public void Open() => Visible = true;

    public void Close() => Visible = false;

    public void Toggle() => Visible = !Visible;

    public void SetFont(string fontName) => FontButton.SetText(ClientChoices.FontLabel(fontName));

    /// <summary>Sets the Show toasts box, with no event.</summary>
    public void SetShowToasts(bool show) => ShowToasts.Checked = show;

    /// <summary>Sets the box that shows the launcher at each start, with no event.</summary>
    public void SetShowLauncherAtStart(bool show) => ShowLauncherAtStart.Checked = show;

    /// <summary>Shows the stored theme in the theme row.</summary>
    public void SetTheme(string? stored) => Theme.ShowStored(stored);

    /// <summary>Shows the stored button font in its row.</summary>
    public void SetButtonFont(string? stored) => ButtonFont.ShowStored(stored);

    /// <summary>Sets the three sliders, with no event.</summary>
    public void SetVolumes(int sound, int music, int ambience) => Volumes.SetVolumes(sound, music, ambience);

    /// <summary>Shows the window size; the step button at an end of the sizes, 1 or <paramref name="max" />, is disabled.</summary>
    public void SetWindowSize(int multiplier, int max)
    {
        WindowSize.SetValue(ClientChoices.WindowSizeLabel(multiplier));
        WindowSize.SetEnds(multiplier > 1, multiplier < max);
    }

    //a check box and its label to its right, up to right
    private LabeledCheckBox AddCheck(string name, string text, int x, int y, int right)
    {
        var check = new LabeledCheckBox(text, right - x, ROW_H, CHECK_LABEL_GAP) { Name = name, X = x, Y = y };
        AddChild(check);

        return check;
    }

    private void AddHeader(string name, string text, int x, ref int y, int width)
    {
        var header = ThemedText.Label(name, ThemeRoles.TextSelected);
        header.Text = text;
        header.SetBounds(new Rectangle(x, y, width, HEADER_H));
        AddChild(header);
        y += HEADER_H + ROW_GAP;
    }
}
