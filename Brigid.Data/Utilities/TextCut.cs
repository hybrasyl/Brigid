namespace Brigid.Data.Utilities;

/// <summary>The one cut of a text to a most number of characters.</summary>
public static class TextCut
{
    /// <summary>
    ///     The text cut to <paramref name="max" /> characters at most, with no half of a surrogate pair at its end: a cut
    ///     between the halves would leave a lone half, which a save writes as U+FFFD.
    /// </summary>
    public static string To(string text, int max)
        => text.Length <= max ? text
            : max <= 0 ? string.Empty
            : text[..(char.IsHighSurrogate(text[max - 1]) ? max - 1 : max)];
}
