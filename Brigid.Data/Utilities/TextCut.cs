#region
using System.Text;
#endregion

namespace Brigid.Data.Utilities;

/// <summary>The one cut of a text to a most number of characters, or of bytes in UTF-8.</summary>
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

    /// <summary>The text cut to <paramref name="maxBytes" /> bytes of UTF-8 at most, with no part of a character at its end.</summary>
    public static string ToBytes(string text, int maxBytes)
    {
        var bytes = 0;
        var length = 0;

        foreach (var rune in text.EnumerateRunes())
        {
            bytes += rune.Utf8SequenceLength;

            if (bytes > maxBytes)
                break;

            length += rune.Utf16SequenceLength;
        }

        return text[..length];
    }
}
