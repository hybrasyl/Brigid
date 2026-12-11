#region
using Brigid.Data;
using Brigid.Rendering;
using Brigid.Utilities;
#endregion

namespace Brigid.Systems;

/// <summary>
///     The changes of the client's own settings that more than one screen makes (BRIG-218): the world's Options and pause
///     menu, the lobby's Config panel and the launcher. Each change applies the setting and saves it, so two screens cannot
///     disagree about a setting. The theme has its own class, <see cref="UiThemeChoices" />.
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

    /// <summary>The text of a window size: its width and height in pixels.</summary>
    public static string WindowSizeLabel(int multiplier) => $"{ChaosGame.VIRTUAL_WIDTH * multiplier}×{ChaosGame.VIRTUAL_HEIGHT * multiplier}";

    /// <summary>
    ///     Asks the player for a data folder in the system's folder dialog. Returns the folder, or null when the player
    ///     cancels.
    /// </summary>
    public static string? PickDataFolder(ChaosGame game, string? current)
    {
        var picked = FolderPicker.Pick("Select your Dark Ages data folder", current);

        //the dialog ran its own message loop while the game loop waited; drop what the SDL watcher buffered in that time
        //(for example the click that closed the dialog), so that it is not a click on the screen at the next frame
        InputBuffer.DiscardPending();

        //the picker is another process on macOS (osascript) and on Linux (zenity or kdialog), and it can keep the
        //activation when it closes. On macOS the hide of the system cursor then has no effect, and the OS cursor draws over
        //the game cursor. Raising the window when it is already in front does nothing, so raise it on every platform
        game.RaiseWindow();

        return picked;
    }

    /// <summary>True when <paramref name="folder" /> holds the Dark Ages data files.</summary>
    public static bool IsDataFolder(string? folder) => DataContext.IsValidDataDirectory(folder?.Trim());

    /// <summary>
    ///     Saves <paramref name="folder" /> as the data folder for the next start, when it holds the data files. Returns
    ///     false, and saves nothing, when it does not.
    /// </summary>
    public static bool TrySaveDataFolder(string folder)
    {
        if (!IsDataFolder(folder))
            return false;

        LauncherConfig.AssetPath = folder.Trim();
        LauncherConfig.Save();

        return true;
    }

    /// <summary>
    ///     True when two folder paths name the same folder: the full paths, with no separator at the end, and with no case on
    ///     Windows and macOS, whose file systems ignore case by default.
    /// </summary>
    public static bool IsSameFolder(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b))
            return false;

        var comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

        return string.Equals(Normalize(a), Normalize(b), comparison);

        static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path.Trim()));
    }
}
