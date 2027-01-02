#region
using Brigid.Controls.Components;
using Brigid.Data.AssetPacks;
using Brigid.Systems;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     The theme choice: a <see cref="ChoicePicker" /> of theme entries. The host owns the value: it gives the entries and
///     the stored value, and handles <see cref="ThemeChosen" />. A stored value that no entry has selects the first entry.
///     <para>
///         After the drop-down, + asks for a theme file and - asks to remove the chosen theme (BRIG-133). - is dimmed when
///         the player did not install the chosen theme. The host handles both through <see cref="ThemeInstallFlow" />. The
///         two buttons are named <c>install</c> and <c>remove</c>.
///     </para>
/// </summary>
public sealed class ThemePicker : ChoicePicker
{
    //the space before each of the two buttons
    private const int BUTTON_GAP = 4;

    private UiThemeChoices.Entry[] Entries;

    /// <summary>Raised when the player chooses an entry, with its value.</summary>
    public event Action<string?>? ThemeChosen;

    /// <summary>Raised when the player clicks +, and no install is in work.</summary>
    public event Action? InstallRequested;

    /// <summary>Raised when the player clicks -, with the chosen theme, which the player installed.</summary>
    public event Action<UiThemeChoices.Entry>? RemoveRequested;

    internal TextButton InstallButton { get; }
    internal TextButton RemoveButton { get; }

    /// <param name="width">Width of the row.</param>
    /// <param name="rowHeight">Height of the row, and of the drop-down box and its list rows.</param>
    /// <param name="entries">The entries, in order (<see cref="UiThemeChoices.EntriesFor" />). The first entry is the default.</param>
    /// <param name="stored">The stored value. A value that no entry has (case ignored) selects the first entry.</param>
    public ThemePicker(
        int width,
        int rowHeight,
        IReadOnlyList<UiThemeChoices.Entry> entries,
        string? stored)
        : base("Theme", width, rowHeight, entries.Select(entry => entry.Label))
    {
        Entries = [.. entries];

        InstallButton = new TextButton("+", ButtonTiers.NORMAL, ButtonTier.Normal)
        {
            Name = "install",
            X = LABEL_W + CHOICE_W + BUTTON_GAP,
            TooltipLines = ButtonTooltip.Text(() => InstallButton!.Dimmed ? "A theme install is in progress" : "Install a theme file")
        };

        InstallButton.Clicked += () =>
        {
            if (!InstallButton.Dimmed)
                InstallRequested?.Invoke();
        };

        RemoveButton = new TextButton("-", ButtonTiers.NORMAL, ButtonTier.Normal)
        {
            Name = "remove",
            X = InstallButton.X + InstallButton.Width + BUTTON_GAP,
            TooltipLines = ButtonTooltip.Text(() => RemoveButton!.Dimmed ? "Only a theme that you installed can be removed" : "Remove this theme")
        };

        RemoveButton.Clicked += () =>
        {
            if (!RemoveButton.Dimmed)
                RemoveRequested?.Invoke(Entries[Choice.SelectedIndex]);
        };

        AddChild(InstallButton);
        AddChild(RemoveButton);
        ShowStored(stored);
    }

    /// <summary>Replaces the entries and shows the stored value, after an install or a remove. Raises no event.</summary>
    public void SetEntries(IReadOnlyList<UiThemeChoices.Entry> entries, string? stored)
    {
        Entries = [.. entries];
        Choice.SetItems(Entries.Select(entry => entry.Label).ToArray());
        ShowStored(stored);
    }

    /// <summary>Dims + while a theme file is in work.</summary>
    public void SetInstalling(bool installing)
    {
        if (InstallButton.Dimmed != installing)
            InstallButton.SetDimmed(installing);
    }

    /// <summary>Shows the entry of the stored value, and raises no event. A value that no entry has shows the first entry.</summary>
    public void ShowStored(string? stored)
    {
        Choice.SetSelected(UiThemeChoices.IndexOf(Entries, stored));
        RefreshRemove();
    }

    protected override void OnChosen(int index)
    {
        RefreshRemove();
        ThemeChosen?.Invoke(Entries[index].Value);
    }

    private void RefreshRemove() => RemoveButton.SetDimmed(!AssetPackRegistry.IsPlayerTheme(Entries[Choice.SelectedIndex].Value));
}
