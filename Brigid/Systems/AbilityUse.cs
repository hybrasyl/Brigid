#region
using Brigid.Networking;
using Brigid.ViewModel;
#endregion

namespace Brigid.Systems;

/// <summary>
///     A use of a book slot, on every HUD (BRIG-187): the books hold the chants, the spell types, the cast lines and the
///     cooldowns. A slot on its cooldown does nothing.
/// </summary>
public static class AbilityUse
{
    /// <summary>A skill says its chant, then is used.</summary>
    public static void UseSkill(byte slot, SkillBook book, IAbilityConnection connection)
    {
        if (book.IsOnCooldown(slot))
            return;

        var chant = book.GetSlot(slot).Chant;

        if (!string.IsNullOrEmpty(chant))
            connection.SendChant(chant);

        connection.UseSkill(slot);
    }

    /// <summary>
    ///     A spell of the book of <paramref name="casting" /> casts at once, chants on the player (<paramref name="selfId" />
    ///     at its tile), waits for a target, or asks the player through <paramref name="ask" />, which casts with
    ///     <see cref="CastingSystem.CastWithArgs" /> (<see cref="SpellCast.Use" />). The spell and its cast lines come from
    ///     the one book.
    /// </summary>
    public static void UseSpell(
        byte slot,
        CastingSystem casting,
        IAbilityConnection connection,
        uint selfId,
        int selfX,
        int selfY,
        Action<SpellCast> ask)
    {
        var book = casting.Book;

        if (SpellCast.Of(slot, book.GetSlot(slot)) is not { } spell)
            return;

        if (book.IsOnCooldown(slot))
            return;

        switch (spell.Use)
        {
            case SpellUse.CastNow:
                connection.UseSpell(slot);

                break;

            case SpellUse.ChantOnSelf:
                casting.BeginTargeting(spell);
                casting.SelectTarget(selfId, selfX, selfY, connection);

                break;

            case SpellUse.Target:
                casting.BeginTargeting(spell);

                break;

            case SpellUse.Prompt:
                //a click for the spell that waited for a target must not go behind the prompt
                casting.CancelTargeting();
                ask(spell);

                break;
        }
    }
}
