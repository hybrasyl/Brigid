#region
using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Chaos.DarkAges.Definitions;
#endregion

namespace Brigid.Networking;

/// <summary>
///     The bytes that a prompt spell sends after its slot (<c>0x0F</c>, BRIG-195), as the retail client writes them: the
///     typed text in Latin-1 with no length, or one to four numbers, each a big-endian <c>u16</c>.
/// </summary>
public static class SpellArgs
{
    /// <summary>The most characters that the retail client takes for a prompt spell.</summary>
    public const int MAX_TEXT = 100;

    /// <summary>True for a spell that asks the player for a text or for numbers.</summary>
    public static bool IsPrompt(SpellType type) => (type == SpellType.Prompt) || (NumbersOf(type) > 0);

    /// <summary>How many numbers a spell type asks for; 0 for a type that asks for none.</summary>
    public static int NumbersOf(SpellType type)
        => type switch
        {
            SpellType.Prompt1Num  => 1,
            SpellType.Prompt2Nums => 2,
            SpellType.Prompt3Nums => 3,
            SpellType.Prompt4Nums => 4,
            _                     => 0
        };

    /// <summary>
    ///     The bytes for <paramref name="typed" />, or null when the spell does not take it: an empty text, a text that is too
    ///     long or has a letter that the wire cannot send, or numbers that are not the count of the type, from 0 to 65535, with a comma
    ///     between them.
    /// </summary>
    public static byte[]? Of(SpellType type, string typed)
    {
        if (NumbersOf(type) is var count and > 0)
            return NumbersFrom(typed, count);

        return (typed.Length == 0) || (WireText.Unsendable(typed).Count > 0) || (WireText.ExcessOf(typed, MAX_TEXT) > 0)
            ? null
            : Encoding.Latin1.GetBytes(WireText.ToWire(typed)!);
    }

    private static byte[]? NumbersFrom(string typed, int count)
    {
        var parts = typed.Split(',');

        if (parts.Length != count)
            return null;

        var bytes = new byte[count * sizeof(ushort)];

        for (var i = 0; i < count; i++)
        {
            if (!ushort.TryParse(parts[i].AsSpan().Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                return null;

            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(i * sizeof(ushort)), number);
        }

        return bytes;
    }
}
