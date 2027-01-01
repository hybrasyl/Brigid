#region
using Brigid.Controls.Components;
using Brigid.Data;
using Brigid.Data.AssetPacks;
using Brigid.Data.Utilities;
using Brigid.Systems;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     The flow that installs and removes the player's themes (BRIG-133), for the theme row of the lobby's Config panel and of
///     the world's Options: + opens the file dialog, a <c>.datf</c> that the player drops on the window goes the same way,
///     and - removes the chosen theme after a question. An installed theme is the chosen theme at once, and after a remove
///     the choice is Automatic. A file that cannot be installed changes nothing, and a message says why.
/// </summary>
internal sealed class ThemeInstallFlow
{
    private readonly ThemeInstalls Installs;
    private readonly ThemePicker Picker;
    private readonly Action<string?> Choose;
    private string? ThemeToRemove;

    public OkPopupMessageControl RemovePrompt { get; } = new("Remove Theme", showCancel: true) { Name = "removetheme" };

    public OkPopupMessageControl Notice { get; } = new("Theme") { Name = "themenotice" };

    /// <param name="installs">The background work, which the game owns.</param>
    /// <param name="picker">The theme row of the screen.</param>
    /// <param name="choose">Saves and applies a choice; the list of the themes changed before it.</param>
    public ThemeInstallFlow(ThemeInstalls installs, ThemePicker picker, Action<string?> choose)
    {
        Installs = installs;
        Picker = picker;
        Choose = choose;

        Picker.InstallRequested += Installs.PickAndPrepare;
        Picker.RemoveRequested += AskToRemove;
        Notice.OnOk += Notice.Hide;
        RemovePrompt.OnOk += OnRemoveConfirmed;
        RemovePrompt.OnCancel += RemovePrompt.Hide;
    }

    /// <summary>Adds the two popups to <paramref name="root" />, over the panel that holds the theme row.</summary>
    public void AddTo(UIPanel root, int zIndex)
    {
        RemovePrompt.ZIndex = zIndex;
        Notice.ZIndex = zIndex;
        root.AddChild(RemovePrompt);
        root.AddChild(Notice);
    }

    /// <summary>
    ///     Takes a file that is ready and installs it. The file waits while a popup of the flow shows, so it does not change
    ///     the choice behind the question, and a message does not replace another one. The screen calls it at its update, and not while the choice of a theme
    ///     must wait.
    /// </summary>
    public void Update()
    {
        if (!RemovePrompt.Visible && !Notice.Visible && Installs.TryTake(out var theme) && theme is not null)
            Finish(theme);

        Picker.SetInstalling(Installs.IsBusy);
    }

    private void Finish(PreparedTheme theme)
    {
        if (UiThemeInstaller.Install(theme, AppPaths.AssetsDir, AppPaths.ThemesDir) is { } problem)
            Notice.Show(problem);
        else
            ShowThemes(theme.Manifest!.PackId);
    }

    private void AskToRemove(UiThemeChoices.Entry theme)
    {
        ThemeToRemove = theme.Value;
        RemovePrompt.Show($"Remove {TextCut.To(theme.Label, 60)}? This deletes its file.");
    }

    private void OnRemoveConfirmed()
    {
        RemovePrompt.Hide();

        if (ThemeToRemove is not { } packId)
            return;

        ThemeToRemove = null;

        if (AssetPackRegistry.RemovePlayerTheme(packId))
            ShowThemes(null);
        else
            Notice.Show("The theme cannot be removed. Close the other Brigid windows and try again.");
    }

    private void ShowThemes(string? chosen)
    {
        Picker.SetEntries(UiThemeChoices.Installed(), chosen);
        Choose(chosen);
    }
}
