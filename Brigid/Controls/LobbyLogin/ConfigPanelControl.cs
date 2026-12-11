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
///     The sections are Look (the theme, the font, the toasts), Sound (three volumes), Window (the window size) and Data
///     folder (the folder of the game data, which applies at the next start). The server-backed settings stay in the
///     world's Options, as they need a world connection.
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
    internal const string RESTART_HINT = "Restart to apply";
    internal const string NOT_DATA_FOLDER = "This folder has no Dark Ages data files.";

    private const int PADDING = TitleRowSizes.PADDING;
    private const int TITLE_HEIGHT = TitleRowSizes.HEIGHT;
    private const int CLOSE_SIZE = TitleRowSizes.BUTTON;

    private const int ROW_H = 16;
    private const int ROW_GAP = 4;
    private const int HEADER_H = 14;
    private const int SECTION_GAP = 8;

    private const int LABEL_W = 64;
    private const int SLIDER_W = 146;
    private const int SLIDER_H = 14;
    private const int SLIDER_STRIDE = 20;
    private const int FONT_W = 160;
    private const int TOAST_GAP = 12;
    private const int CHECK_LABEL_GAP = 6;
    private const int STEPPER_W = 140;
    private const int CHANGE_W = 64;
    private const int STATUS_GAP = 8;

    private readonly TextButton FontButton;
    private readonly SliderControl SoundSlider;
    private readonly SliderControl MusicSlider;
    private readonly SliderControl AmbienceSlider;
    private readonly Stepper WindowSize;
    private readonly UILabel FolderPath;
    private readonly UILabel FolderStatus;
    private readonly FontGenerationStamp FolderStamp = new();

    //the whole path; the label shows its end when it is too long
    private string Folder = string.Empty;

    public event Action<string?>? ThemeChosen;
    public event Action? FontRequested;
    public event Action<bool>? ShowToastsChanged;
    public event Action<int>? SoundVolumeChanged;
    public event Action<int>? MusicVolumeChanged;
    public event Action<int>? AmbienceVolumeChanged;

    /// <summary>Raised with -1 or 1 when the player steps the window size down or up.</summary>
    public event Action<int>? WindowSizeStepped;

    public event Action? DataFolderRequested;

    /// <summary>The theme row. Internal for the tests.</summary>
    internal ThemePicker Theme { get; }

    internal CheckBox ShowToasts { get; }
    internal TextButton CloseButton { get; }
    internal TextButton ChangeFolderButton { get; }

    /// <summary>The text of the font button, the window size and the data folder status. Internal for the tests.</summary>
    internal string FontText => FontButton.Text;

    internal string WindowSizeText => WindowSize.ValueText;
    internal string FolderText => FolderPath.Text;
    internal string FolderStatusText => FolderStatus.Visible ? FolderStatus.Text : string.Empty;

    /// <summary>The volumes that the sliders show. Internal for the tests.</summary>
    internal (int Sound, int Music, int Ambience) Volumes => (SoundSlider.Value, MusicSlider.Value, AmbienceSlider.Value);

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

        var title = Label("title", ThemeRoles.TextTitle, HorizontalAlignment.Center);
        title.Text = "Config";
        title.SetBounds(new Rectangle(x + CLOSE_SIZE, y, width - 2 * CLOSE_SIZE, TITLE_HEIGHT));
        AddChild(title);

        CloseButton = new TextButton("X", CLOSE_SIZE, CLOSE_SIZE)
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

        //a choice applies at once, so the row has no hint
        Theme = new ThemePicker(width, ROW_H, themes, ClientSettings.UiTheme, UiThemeChoices.IsActive)
        {
            Name = "theme",
            X = x,
            Y = y,
            ZIndex = 1
        };

        Theme.ThemeChosen += value => ThemeChosen?.Invoke(value);
        AddChild(Theme);
        y += ROW_H + ROW_GAP;

        FontButton = new TextButton(ClientChoices.FontLabel(FontEngine.Instance.ActiveFontName), FONT_W, ROW_H) { Name = "font", X = x, Y = y };
        FontButton.Clicked += () => FontRequested?.Invoke();
        AddChild(FontButton);

        ShowToasts = new CheckBox
        {
            Name = "show_toasts",
            X = x + FONT_W + TOAST_GAP,
            Y = y + (ROW_H - CheckBox.DEFAULT_SIZE) / 2,
            Checked = ClientSettings.ShowToasts
        };

        ShowToasts.CheckedChanged += show => ShowToastsChanged?.Invoke(show);
        AddChild(ShowToasts);

        var toastsLabel = Label("show_toasts_label", ThemeRoles.Text);
        toastsLabel.Text = "Show toasts";
        var toastsX = ShowToasts.X + CheckBox.DEFAULT_SIZE + CHECK_LABEL_GAP;
        toastsLabel.SetBounds(new Rectangle(toastsX, y, x + width - toastsX, ROW_H));
        AddChild(toastsLabel);
        y += ROW_H + SECTION_GAP;

        //sound: applied at once, as in the pause menu
        AddHeader("sound_header", "Sound", x, ref y, width);
        SoundSlider = AddSlider("sound", "Sound", x, ref y);
        SoundSlider.ValueChanged += volume => SoundVolumeChanged?.Invoke(volume);
        MusicSlider = AddSlider("music", "Music", x, ref y);
        MusicSlider.ValueChanged += volume => MusicVolumeChanged?.Invoke(volume);
        AmbienceSlider = AddSlider("ambience", "Ambience", x, ref y);
        AmbienceSlider.ValueChanged += volume => AmbienceVolumeChanged?.Invoke(volume);
        y += SECTION_GAP - (SLIDER_STRIDE - SLIDER_H);

        //window: applied at once, as Alt+Enter does
        AddHeader("window_header", "Window", x, ref y, width);
        WindowSize = new Stepper(STEPPER_W, ROW_H) { Name = "window_size", X = x, Y = y };
        WindowSize.Previous += () => WindowSizeStepped?.Invoke(-1);
        WindowSize.Next += () => WindowSizeStepped?.Invoke(1);
        AddChild(WindowSize);
        y += ROW_H + SECTION_GAP;

        //data folder: saved for the next start
        AddHeader("folder_header", "Data folder", x, ref y, width);
        FolderPath = Label("folder", ThemeRoles.Text);
        FolderPath.ShrinkToFit = false;
        FolderPath.SetBounds(new Rectangle(x, y, width, ROW_H));
        AddChild(FolderPath);
        y += ROW_H + ROW_GAP;

        ChangeFolderButton = new TextButton("Change", CHANGE_W, ROW_H) { Name = "change_folder", X = x, Y = y };
        ChangeFolderButton.Clicked += () => DataFolderRequested?.Invoke();
        AddChild(ChangeFolderButton);

        FolderStatus = Label("folder_status", ThemeRoles.TextDisabled);
        FolderStatus.SetBounds(new Rectangle(x + CHANGE_W + STATUS_GAP, y, width - CHANGE_W - STATUS_GAP, ROW_H));
        FolderStatus.Visible = false;
        AddChild(FolderStatus);
    }

    /// <summary>The lowest content of the panel, from its top. Internal for the tests, which check that the content fits.</summary>
    internal int ContentBottom => FolderStatus.Y + FolderStatus.Height + PADDING;

    public void Open() => Visible = true;

    public void Close() => Visible = false;

    public void Toggle() => Visible = !Visible;

    public void SetFont(string fontName) => FontButton.SetText(ClientChoices.FontLabel(fontName));

    /// <summary>Sets the three sliders, with no event.</summary>
    public void SetVolumes(int sound, int music, int ambience)
    {
        SoundSlider.SetValue(sound);
        MusicSlider.SetValue(music);
        AmbienceSlider.SetValue(ambience);
    }

    public void SetWindowSize(int multiplier) => WindowSize.SetValue(ClientChoices.WindowSizeLabel(multiplier));

    /// <summary>
    ///     Shows the saved data folder. It says "Restart to apply" when the saved folder is not the folder that the client
    ///     runs with.
    /// </summary>
    public void SetDataFolder(string? saved, string? running)
    {
        ShowFolder(saved);

        var restart = !string.IsNullOrWhiteSpace(saved) && !ClientChoices.IsSameFolder(saved, running);
        ShowStatus(restart ? RESTART_HINT : string.Empty, ThemeRoles.TextDisabled);
    }

    /// <summary>Says that the folder that the player picked has no game data; the saved folder does not change.</summary>
    public void ShowDataFolderError() => ShowStatus(NOT_DATA_FOLDER, ThemeRoles.TextError);

    public override void Update(GameTime gameTime)
    {
        //the end of the path that fits depends on the face and the window scale
        if (Visible && FolderStamp.Changed)
            FitFolder();

        base.Update(gameTime);
    }

    private void ShowFolder(string? folder)
    {
        Folder = folder?.Trim() ?? string.Empty;
        FitFolder();
    }

    private void FitFolder()
    {
        FolderPath.Text = TextRenderer.FitEndWithEllipsis(Folder, FolderPath.Width, FolderPath.MeasureText);
        FolderStamp.Mark();
    }

    private void ShowStatus(string text, string role)
    {
        FolderStatus.SetForegroundRole(role);
        FolderStatus.Text = text;
        FolderStatus.Visible = text.Length > 0;
    }

    private void AddHeader(string name, string text, int x, ref int y, int width)
    {
        var header = Label(name, ThemeRoles.TextSelected);
        header.Text = text;
        header.SetBounds(new Rectangle(x, y, width, HEADER_H));
        AddChild(header);
        y += HEADER_H + ROW_GAP;
    }

    private SliderControl AddSlider(string name, string text, int x, ref int y)
    {
        var label = Label($"{name}_label", ThemeRoles.Text);
        label.Text = text;
        label.SetBounds(new Rectangle(x, y + (SLIDER_H - ROW_H) / 2, LABEL_W, ROW_H));
        AddChild(label);

        var slider = new SliderControl(SLIDER_W, SLIDER_H) { Name = name, X = x + LABEL_W, Y = y };
        AddChild(slider);
        y += SLIDER_STRIDE;

        return slider;
    }

    private static UILabel Label(string name, string role, HorizontalAlignment alignment = HorizontalAlignment.Left)
    {
        var label = new UILabel
        {
            Name = name,
            HorizontalAlignment = alignment,
            VerticalAlignment = VerticalAlignment.Center,
            PaddingLeft = 0,
            PaddingRight = 0,
            IsHitTestVisible = false
        };

        label.SetForegroundRole(role);

        return label;
    }
}
