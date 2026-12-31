#region
using Brigid.Systems;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     The theme choice: a <see cref="ChoicePicker" /> of theme entries. The host owns the value: it gives the entries and
///     the stored value, and handles <see cref="ThemeChosen" />. A stored value that no entry has selects the first entry.
/// </summary>
public sealed class ThemePicker : ChoicePicker
{
    private readonly UiThemeChoices.Entry[] Entries;

    /// <summary>Raised when the player chooses an entry, with its value.</summary>
    public event Action<string?>? ThemeChosen;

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
        ShowStored(stored);
    }

    /// <summary>Shows the entry of the stored value, and raises no event. A value that no entry has shows the first entry.</summary>
    public void ShowStored(string? stored) => Choice.SetSelected(UiThemeChoices.IndexOf(Entries, stored));

    protected override void OnChosen(int index) => ThemeChosen?.Invoke(Entries[index].Value);
}
