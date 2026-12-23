#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Definitions;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.World.Popups.Options;

/// <summary>
///     Center-screen menu opened with Escape or Q (BRIG-55). Contains Sound / Music / Ambience sliders and the Settings,
///     Report, Exit to Menu and Exit Game buttons; Close is the bottom bar's. Clicking Settings closes the menu and opens the
///     Options modal (Friends/Macros now live as tabs there). Report closes it and opens the Report window (BRIG-229).
///     Exit to Menu logs out to the login screen; Exit Game logs out the same way, then closes the client (BRIG-139).
///     Escape closes the menu, and X closes it and exits to the menu.
///     <para>
///         A primitive <see cref="CenteredModalPanel" /> that takes the theme: the frame, the buttons, the sliders and the
///         label colours come from the theme, with the flat <see cref="DialogPalette" /> look as the fallback. Every child
///         has a lowercase name.
///     </para>
/// </summary>
public sealed class PauseMenuControl : CenteredModalPanel
{
    private const int PANEL_W = 260;
    private const int PANEL_H = 204;

    private const int BUTTON_W = 100;
    private const int BUTTON_H = ButtonTiers.LARGE;
    private const int BUTTON_GAP = 12;
    private const int BUTTON_ROW_GAP = 10;
    private const int SECTION_GAP = 6;

    private readonly VolumeSliders Volumes;

    public PauseMenuControl()
        : base("Menu", PANEL_W, PANEL_H, useTheme: true)
    {
        Name = "pausemenu";

        var content = ContentBounds;
        var y = content.Y + SECTION_GAP;

        Volumes = new VolumeSliders
        {
            X = content.X + (content.Width - VolumeSliders.ROW_WIDTH) / 2,
            Y = y
        };

        Volumes.SoundChanged += v => OnSoundVolumeChanged?.Invoke(v);
        Volumes.MusicChanged += v => OnMusicVolumeChanged?.Invoke(v);
        Volumes.AmbienceChanged += v => OnAmbienceVolumeChanged?.Invoke(v);
        AddChild(Volumes);
        y += 3 * VolumeSliders.ROW_STRIDE;

        //a grid of two by two
        var left = content.X + (content.Width - (2 * BUTTON_W + BUTTON_GAP)) / 2;
        var right = left + BUTTON_W + BUTTON_GAP;
        var upper = y + SECTION_GAP;
        var lower = upper + BUTTON_H + BUTTON_ROW_GAP;

        AddMenuButton("settings", "Settings", left, upper, () => OnSettings?.Invoke());
        AddMenuButton("report", "Report", right, upper, () => OnReport?.Invoke());
        AddMenuButton("exit_menu", "Exit to Menu", left, lower, () => OnExitToMenu?.Invoke());
        AddMenuButton("exit_game", "Exit Game", right, lower, () => OnExitGame?.Invoke());
    }

    //each button closes the menu first
    private void AddMenuButton(string name, string text, int x, int y, Action action)
    {
        var button = new TextButton(text, BUTTON_W, ButtonTier.Large) { Name = name, X = x, Y = y };

        button.Clicked += () =>
        {
            Hide();
            action();
        };
        AddChild(button);
    }

    public int GetMusicVolume() => Volumes.Music;

    public int GetSoundVolume() => Volumes.Sound;

    public int GetAmbienceVolume() => Volumes.Ambience;

    /// <summary>Sets the three sliders, with no event.</summary>
    public void SetVolumes(int sound, int music, int ambience) => Volumes.SetVolumes(sound, music, ambience);

    public event AmbienceVolumeChangedHandler? OnAmbienceVolumeChanged;
    public event ExitHandler? OnExitGame;
    public event ExitHandler? OnExitToMenu;
    public event MusicVolumeChangedHandler? OnMusicVolumeChanged;
    public event Action? OnReport;
    public event SettingsHandler? OnSettings;
    public event SoundVolumeChangedHandler? OnSoundVolumeChanged;

    //every key that the menu does not use goes on to the world screen, as before the rebuild: Q closes the menu again, and
    //a panel hotkey closes it and opens its panel
    protected override bool LetsKeysThrough => true;

    //X closes the menu and exits to the menu. Exit Game closes the client, so it has no key. The base closes the menu on
    //Escape
    public override void OnKeyDown(KeyDownEvent e)
    {
        if (e.Key == Keys.X)
        {
            Hide();
            OnExitToMenu?.Invoke();
            e.Handled = true;

            return;
        }

        base.OnKeyDown(e);
    }
}
