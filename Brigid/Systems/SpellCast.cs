#region
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
#endregion

namespace Brigid.Systems;

/// <summary>What a use of a spell does: it casts at once, it chants on the player, or it waits for a target.</summary>
public enum SpellUse
{
    CastNow,
    ChantOnSelf,
    Target
}

/// <summary>
///     A spell that the player casts, with the facts that the casting reads. They come from the spell book when the cast
///     starts (BRIG-187), so a cast does not read a slot control of a HUD.
/// </summary>
public sealed record SpellCast(
    byte Slot,
    string AbilityName,
    SpellType SpellType,
    byte CastLines,
    string[] Chants)
{
    /// <summary>The number of chant lines that the client keeps for a spell.</summary>
    public const int MAX_CHANT_LINES = 10;

    /// <summary>What a use of this spell does. Only a no-target spell casts without a target; one with lines chants on the player.</summary>
    public SpellUse Use
        => SpellType != SpellType.NoTarget ? SpellUse.Target
            : CastLines == 0 ? SpellUse.CastNow
            : SpellUse.ChantOnSelf;

    /// <summary>The spell of book slot <paramref name="slot" />, or null for an empty slot.</summary>
    public static SpellCast? Of(byte slot, in SpellBook.SpellSlotData data)
        => string.IsNullOrEmpty(data.AbilityName)
            ? null
            : new SpellCast(
                slot,
                data.AbilityName,
                data.SpellType,
                data.CastLines,
                ChantLinesOf(data.Chants));

    /// <summary>The chant of line <paramref name="line" /> (from 0); a line past the kept lines has no chant.</summary>
    public string ChantAt(int line) => (line >= 0) && (line < Chants.Length) ? Chants[line] : string.Empty;

    /// <summary>A copy of <see cref="MAX_CHANT_LINES" /> chant lines, with an empty line where <paramref name="chants" /> has no text.</summary>
    public static string[] ChantLinesOf(string[]? chants)
    {
        var lines = new string[MAX_CHANT_LINES];

        for (var i = 0; i < MAX_CHANT_LINES; i++)
            lines[i] = (chants is not null) && (i < chants.Length) ? chants[i] ?? string.Empty : string.Empty;

        return lines;
    }
}
