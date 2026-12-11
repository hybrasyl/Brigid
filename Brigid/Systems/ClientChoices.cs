#region
using Brigid.Data;
using Brigid.Rendering;
#endregion

namespace Brigid.Systems;

/// <summary>
///     The changes of the client's own settings that more than one screen makes (BRIG-218): the world's Options and pause
///     menu, the lobby's Config panel and the launcher. Each change applies the setting and saves it, so two screens cannot
///     disagree about a setting. Also the pick and the test of the data folder, which only the launcher changes. The theme
///     has its own class, <see cref="UiThemeChoices" />.
/// </summary>
public static class ClientChoices
{
    /// <summary>Shows the next font face, saves it and returns its name.</summary>
    public static string CycleFont()
    {
        FontEngine.Instance.CycleFont();
        ClientSettings.FontIndex = FontEngine.Instance.ActiveFontIndex;
        ClientSettings.Save();

        return FontEngine.Instance.ActiveFontName;
    }

    /// <summary>The text of a font button: the name of the active face.</summary>
    public static string FontLabel(string fontName) => $"Font : {fontName}";

    /// <summary>The switch of every toast (BRIG-162); a toast that is off goes to the System chat tab.</summary>
    public static void SetShowToasts(bool show)
    {
        ClientSettings.ShowToasts = show;
        ClientSettings.Save();
    }

    public static void SetSoundVolume(SoundSystem sound, int volume)
    {
        sound.SetSoundVolume(volume);
        ClientSettings.SoundVolume = volume;
        ClientSettings.Save();
    }

    public static void SetMusicVolume(SoundSystem sound, int volume)
    {
        sound.SetMusicVolume(volume);
        ClientSettings.MusicVolume = volume;
        ClientSettings.Save();
    }

    public static void SetAmbienceVolume(SoundSystem sound, int volume)
    {
        sound.SetAmbienceVolume(volume);
        ClientSettings.AmbienceVolume = volume;
        ClientSettings.Save();
    }

    /// <summary>Gives the sound system the saved volumes.</summary>
    public static void ApplySavedVolumes(SoundSystem sound)
    {
        sound.SetSoundVolume(ClientSettings.SoundVolume);
        sound.SetMusicVolume(ClientSettings.MusicVolume);
        sound.SetAmbienceVolume(ClientSettings.AmbienceVolume);
    }

    /// <summary>
    ///     Resizes the window to <paramref name="multiplier" /> times 640×480, as far as the display lets it, and saves the
    ///     size that it applied. Returns that size.
    /// </summary>
    public static int SetWindowSize(ChaosGame game, int multiplier)
    {
        var applied = game.SetWindowMultiplier(multiplier);
        LauncherConfig.WindowMultiplier = applied;
        LauncherConfig.Save();

        return applied;
    }

    /// <summary>
    ///     Steps the window size by <paramref name="step" /> and saves it. A step past the smallest or the largest size does
    ///     nothing. Returns the size after the step.
    /// </summary>
    public static int StepWindowSize(ChaosGame game, int step)
        => SteppedWindowSize(game.CurrentWindowMultiplier, step, game.MaxWindowMultiplierForDisplay()) is { } next
            ? SetWindowSize(game, next)
            : game.CurrentWindowMultiplier;

    /// <summary>
    ///     The next window size of Alt+Enter: one size larger, or the smallest after the largest that the display fits.
    ///     Saves it. Returns the size after the change.
    /// </summary>
    public static int CycleWindowSize(ChaosGame game)
    {
        var next = game.CurrentWindowMultiplier + 1;

        return SetWindowSize(game, next > game.MaxWindowMultiplierForDisplay() ? 1 : next);
    }

    /// <summary>The size after a step from <paramref name="current" />, from 1 to <paramref name="max" />; null when the size does not change.</summary>
    internal static int? SteppedWindowSize(int current, int step, int max)
    {
        var next = Math.Clamp(current + step, 1, Math.Max(1, max));

        return next == current ? null : next;
    }

    /// <summary>The text of a window size: its width and height in pixels.</summary>
    public static string WindowSizeLabel(int multiplier) => $"{ChaosGame.VIRTUAL_WIDTH * multiplier}×{ChaosGame.VIRTUAL_HEIGHT * multiplier}";

    /// <summary>Asks the player for a data folder in the system's folder dialog. Null when the player cancels.</summary>
    public static string? PickDataFolder(ChaosGame game, string? current) => game.PickFolder("Select your Dark Ages data folder", current);

    /// <summary>True when <paramref name="folder" /> holds the Dark Ages data files.</summary>
    public static bool IsDataFolder(string? folder) => DataContext.IsValidDataDirectory(folder?.Trim());

    /// <summary>The text of the "Show the launcher at start" box, on the launcher and in the Config panel.</summary>
    public const string SHOW_LAUNCHER_AT_START = "Show the launcher at start";

    /// <summary>Shows the launcher at each start, or only when the client is not set up (BRIG-218).</summary>
    public static void SetShowLauncherAtStart(bool show)
    {
        LauncherConfig.ShowLauncherAtStart = show;
        LauncherConfig.Save();
    }
}
