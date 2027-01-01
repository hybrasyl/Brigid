#region
using Brigid.Data.AssetPacks;
#endregion

namespace Brigid.Systems;

/// <summary>
///     The theme choices that the player sees in Options (<c>ThemePicker</c>) and in the launcher: Automatic (the first
///     theme), each theme by its display name, and None (the flat look). A choice is stored in
///     <see cref="ClientSettings.UiTheme" />; the world applies it at once (<see cref="Choose" />), and each lobby applies the
///     stored choice when it starts (<see cref="Apply" />). Free of UI types, so that the asset-free launcher can use it.
/// </summary>
public static class UiThemeChoices
{
    /// <summary>
    ///     Saves <paramref name="value" /> as the player's theme. The one writer of a theme choice: the lobby's Config panel
    ///     and debug key, and the world's Options. The launcher gives its choice to the asset load, which saves it.
    /// </summary>
    public static void Save(string? value)
    {
        ClientSettings.UiTheme = value;
        ClientSettings.Save();
    }

    /// <summary>
    ///     Saves <paramref name="value" /> and makes its theme the active theme: the choice in the world's Options (BRIG-226).
    ///     The controls of the world stay, because they hold what the player does now; each one reads its parts and colours
    ///     at each draw, and a panel that grows for its frame fits it again at its next update (<c>FramePanel.FitFrame</c>).
    /// </summary>
    public static void Choose(string? value)
    {
        Save(value);
        Apply(value);

        //the title face in the same frame as the rest of the theme
        ThemeArt.EnsureThemeFonts();
    }

    /// <summary>One entry: the stored value (null for Automatic) and the text that a list shows.</summary>
    public readonly record struct Entry(string? Value, string Label);

    /// <summary>
    ///     The entries for <paramref name="themes" />, in their order: Automatic, each theme by its display name, and None.
    ///     Two themes with the same display name show their <c>pack_id</c> too.
    /// </summary>
    public static List<Entry> EntriesFor(IEnumerable<AssetPackManifest> themes)
    {
        var list = themes.ToList();

        var shared = list.GroupBy(manifest => manifest.DisplayName, StringComparer.OrdinalIgnoreCase)
                         .Where(group => group.Count() > 1)
                         .Select(group => group.Key)
                         .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return
        [
            new Entry(null, "Automatic"),
            .. list.Select(manifest => new Entry(
                manifest.PackId,
                shared.Contains(manifest.DisplayName) ? $"{manifest.DisplayName} ({manifest.PackId})" : manifest.DisplayName)),
            new Entry(AssetPackRegistry.NO_UI_THEME, "None")
        ];
    }

    /// <summary>The entries for the registered themes (<see cref="EntriesFor" />): the lists of Options and of the lobby.</summary>
    public static List<Entry> Installed() => EntriesFor(AssetPackRegistry.UiThemePacks.Select(pack => pack.Manifest));

    /// <summary>
    ///     The index of the entry with the stored value (case ignored). A value that no entry has, or no value, gives the
    ///     first entry.
    /// </summary>
    public static int IndexOf(IReadOnlyList<Entry> entries, string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored))
            return 0;

        for (var i = 0; i < entries.Count; i++)
            if (string.Equals(entries[i].Value, stored.Trim(), StringComparison.OrdinalIgnoreCase))
                return i;

        return 0;
    }

    /// <summary>
    ///     The value of the first entry after the entry of <paramref name="stored" /> (the first entry follows the last) whose
    ///     theme is not the active theme, so each step shows a change; <paramref name="stored" /> when every entry gives the
    ///     active theme. The debug key of the lobby steps through the themes with it.
    /// </summary>
    public static string? NextAfter(IReadOnlyList<Entry> entries, string? stored)
    {
        var start = IndexOf(entries, stored);

        for (var step = 1; step <= entries.Count; step++)
        {
            var value = entries[(start + step) % entries.Count].Value;

            if (!IsActive(value))
                return value;
        }

        return stored;
    }

    /// <summary>True when the theme of <paramref name="stored" /> is the active theme.</summary>
    public static bool IsActive(string? stored) => ReferenceEquals(AssetPackRegistry.ResolveUiTheme(stored), AssetPackRegistry.GetUiThemePack());

    /// <summary>
    ///     Makes the theme of <paramref name="stored" /> the active theme (BRIG-218). True when the active theme
    ///     changed; false when it is already active, and then the registry is not changed and logs nothing.
    /// </summary>
    public static bool Apply(string? stored)
    {
        if (IsActive(stored))
            return false;

        AssetPackRegistry.SelectUiTheme(stored);

        return true;
    }
}
