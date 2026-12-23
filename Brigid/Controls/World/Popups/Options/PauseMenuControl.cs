#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Definitions;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.World.Popups.Options;

/// <summary>
///     Center-screen menu opened with Escape or Q (BRIG-55). Contains Sound / Music / Ambience sliders and the Settings,
///     Exit to Menu and Exit Game buttons; Close is the bottom bar's. Clicking Settings closes the menu and opens the
///     Options modal (Friends/Macros now live as tabs there). Exit to Menu logs out to the login screen; Exit Game logs out
///     the same way, then closes the client (BRIG-139). Escape closes the menu, and X closes it and exits to the menu.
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

        //Settings alone and centred below the sliders, then the two exits side by side: three buttons do not fit one row
        var settingsY = y + SECTION_GAP;

        var settings = new TextButton("Settings", BUTTON_W, ButtonTier.Large)
        {
            Name = "settings",
            X = content.X + (content.Width - BUTTON_W) / 2,
            Y = settingsY
        };
        settings.Clicked += () =>
        {
            Hide();
            OnSettings?.Invoke();
        };
        AddChild(settings);

        var exitsX = content.X + (content.Width - (2 * BUTTON_W + BUTTON_GAP)) / 2;
        var exitsY = settingsY + BUTTON_H + BUTTON_ROW_GAP;

        var exitMenu = new TextButton("Exit to Menu", BUTTON_W, ButtonTier.Large) { Name = "exit_menu", X = exitsX, Y = exitsY };
        exitMenu.Clicked += ExitToMenu;
        AddChild(exitMenu);

        var exitGame = new TextButton("Exit Game", BUTTON_W, ButtonTier.Large)
        {
            Name = "exit_game",
            X = exitsX + BUTTON_W + BUTTON_GAP,
            Y = exitsY
        };
        exitGame.Clicked += ExitGame;
        AddChild(exitGame);
    }

    private void ExitToMenu()
    {
        Hide();
        OnExitToMenu?.Invoke();
    }

    private void ExitGame()
    {
        Hide();
        OnExitGame?.Invoke();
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
            ExitToMenu();
            e.Handled = true;

            return;
        }

        base.OnKeyDown(e);
    }
}
