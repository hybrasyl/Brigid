#region
using System.Text;
#endregion

namespace Brigid.Networking;

/// <summary>
///     The text that the wire can send. DALib writes each string of a client packet in Latin-1, so a letter after U+00FF
///     arrives as "?". <see cref="ToWire" /> folds the typographic marks that a pasted text often has to their plain forms,
///     and <see cref="Unsendable" /> finds the letters that still cannot be sent. The connection folds each text that the
///     player wrote (chat, whispers, chants, the notepad, the profile and the boards); a name or a password is never
///     changed.
/// </summary>
public static class WireText
{
    /// <summary>The most characters of a string8 field: a chat line, a whisper, a chant and a board subject.</summary>
    public const int STRING8_MAX = byte.MaxValue;

    /// <summary>
    ///     The most characters of a chat message of a player, the same for each player and each chat (BRIG-244). It leaves
    ///     room for the longest name, 12 letters, in <see cref="SpokenMax" />.
    /// </summary>
    public const int MESSAGE_MAX = 240;

    /// <summary>
    ///     The most characters of a say or a shout by <paramref name="name" />. The server sends the line to each player as
    ///     "Name: text" or "Name! text" in one string8, so the name and its two marks take a part of the field. A longer line
    ///     wraps the length byte of an older Hybrasyl server, which then shows only the name, and the current server drops it.
    /// </summary>
    public static int SpokenMax(string name) => STRING8_MAX - name.Length - 2;

    //the typographic marks that a pasted text often has, and the plain marks that the wire sends in their place
    private static readonly Dictionary<char, string> PlainMarks = new()
    {
        ['\u2018'] = "'",
        ['\u2019'] = "'",
        ['\u201A'] = "'",
        ['\u2032'] = "'",
        ['\u201C'] = "\"",
        ['\u201D'] = "\"",
        ['\u201E'] = "\"",
        ['\u2033'] = "\"",
        ['\u2010'] = "-",
        ['\u2011'] = "-",
        ['\u2012'] = "-",
        ['\u2013'] = "-",
        ['\u2014'] = "-",
        ['\u2015'] = "-",
        ['\u2212'] = "-",
        ['\u2026'] = "...",
        ['\u2022'] = "*",
        ['\u00A0'] = " ",
        ['\u2007'] = " ",
        ['\u2009'] = " ",
        ['\u202F'] = " "
    };

    /// <summary>
    ///     The text that the wire sends: each typographic quote, dash, ellipsis, bullet or space becomes its plain form. The
    ///     wire sends a text in Latin-1, which would send those marks as "?".
    /// </summary>
    public static string? ToWire(string? text)
    {
        if (string.IsNullOrEmpty(text) || !text.Any(PlainMarks.ContainsKey))
            return text;

        var plain = new StringBuilder(text.Length);

        foreach (var letter in text)
            if (PlainMarks.TryGetValue(letter, out var mark))
                plain.Append(mark);
            else
                plain.Append(letter);

        return plain.ToString();
    }

    /// <summary>
    ///     <see cref="ToWire" />, cut to <paramref name="maxLength" /> characters with no half of a surrogate pair at the end.
    ///     A fold can make a text longer ("..." for an ellipsis), and the codec refuses a string8 of more than 255 bytes.
    /// </summary>
    public static string ToWire(string? text, int maxLength)
    {
        var plain = ToWire(text) ?? string.Empty;

        if (plain.Length <= maxLength)
            return plain;

        var cut = char.IsHighSurrogate(plain[maxLength - 1]) ? maxLength - 1 : maxLength;

        return plain[..cut];
    }

    /// <summary>
    ///     The letters of the texts that the wire cannot send, each once, in the order of the texts. The wire sends a text in
    ///     Latin-1, so a letter after U+00FF would arrive as "?". A mark that <see cref="ToWire" /> folds is not one of them.
    /// </summary>
    public static List<string> Unsendable(params string?[] texts)
    {
        var letters = new List<string>();

        foreach (var text in texts)
            foreach (var rune in (ToWire(text) ?? string.Empty).EnumerateRunes())
                if ((rune.Value > 0xFF) && !letters.Contains(rune.ToString()))
                    letters.Add(rune.ToString());

        return letters;
    }

    /// <summary>
    ///     How many characters <paramref name="text" /> is past <paramref name="max" /> on the wire, where an ellipsis goes as
    ///     three characters; 0 or less when it fits.
    /// </summary>
    public static int ExcessOf(string text, int max) => ToWire(text)!.Length - max;

    /// <summary>
    ///     The message of a send that is <paramref name="excess" /> characters too long, or more when the box cut the paste
    ///     (<paramref name="isCut" />).
    /// </summary>
    public static string TooLongMessage(int excess, bool hasEllipsis, bool isCut)
        => $"Too long by {excess}{(isCut ? "+" : string.Empty)}.{(hasEllipsis ? " Each … counts as 3." : string.Empty)}";

    /// <summary>The message of a send that has letters that the wire cannot send: each letter, once.</summary>
    public static string UnsendableMessage(IReadOnlyList<string> letters)
        => letters.Count == 1
            ? $"\"{letters[0]}\" cannot be sent. Change it, then send again."
            : $"These letters cannot be sent: {string.Join(" ", letters.Select(letter => $"\"{letter}\""))}. Change them, then send again.";
}
