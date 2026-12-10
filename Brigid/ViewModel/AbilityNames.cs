namespace Brigid.ViewModel;

/// <summary>The parts of the name that the server sends for a skill or a spell, "Name (Lev:X/Y)".</summary>
public static class AbilityNames
{
    private const string LEVEL_MARK = "(Lev:";

    /// <summary>The level text of a name, the text between "(Lev:" and ")" ("25/50"), or an empty string when the name has none.</summary>
    public static string LevelText(string? name)
    {
        if (string.IsNullOrEmpty(name))
            return string.Empty;

        var levIndex = name.LastIndexOf(LEVEL_MARK, StringComparison.Ordinal);

        if (levIndex <= 0)
            return string.Empty;

        var start = levIndex + LEVEL_MARK.Length;
        var end = name.IndexOf(')', start);

        return end > start ? name[start..end] : string.Empty;
    }
}
