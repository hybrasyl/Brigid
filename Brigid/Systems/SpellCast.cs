#region
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
#endregion

namespace Brigid.Systems;

/// <summary>What a use of a spell does: it casts at once, chants on the player, waits for a target, or asks the player for a text or numbers.</summary>
public enum SpellUse
{
    CastNow,
    ChantOnSelf,
    Target,
    Prompt
}

/// <summary>
///     A spell that the player casts, with the facts that the casting reads. They come from the spell book when the cast
///     starts (BRIG-187), so a cast does not read a slot control of a HUD. A chant edit while the spell waits for a target or
///     chants applies from the next cast; the casting reads the cast lines from the book again (<see cref="CastingSystem" />).
/// </summary>
public sealed record SpellCast(
    byte Slot,
    string AbilityName,
    SpellType SpellType,
    byte CastLines,
    string[] Chants,
    string Prompt = "")
{
    /// <summary>What a use of this spell does. A prompt spell asks first (BRIG-195). Only a no-target spell casts without a target; one with lines chants on the player.</summary>
    public SpellUse Use
        => SpellArgs.IsPrompt(SpellType) ? SpellUse.Prompt
            : SpellType != SpellType.NoTarget ? SpellUse.Target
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
                data.Chants ?? [],
                //Hybrasyl ends an empty prompt with a NUL
                data.Prompt?.TrimEnd('\0') ?? string.Empty);

    /// <summary>The chant of line <paramref name="line" /> (from 0); a line past the kept lines has no chant.</summary>
    public string ChantAt(int line) => (line >= 0) && (line < Chants.Length) ? Chants[line] : string.Empty;
}
