#region
using Brigid.Networking;
using Brigid.ViewModel;
#endregion

namespace Brigid.Systems;

/// <summary>Why a spell cannot cast now.</summary>
public enum CastBlock
{
    None,

    /// <summary>Its cooldown runs.</summary>
    Cooldown,

    /// <summary>Its slot is empty or holds another spell.</summary>
    Gone
}

/// <summary>
///     Tracks the state of the spell casting pipeline: target selection (cast mode) and chant line sequencing.
/// </summary>
public sealed class CastingSystem
{
    private const float CHANT_INTERVAL_MS = 1000f;

    /// <summary>
    ///     The book of the spells that this system casts. The server sends a spell again when its lines change (a staff on or
    ///     off), so the cast reads the lines from the book at the target and at each tick, not at the key press (BRIG-187).
    /// </summary>
    public SpellBook Book { get; }

    /// <param name="book">The spell book that holds the spells that this system casts.</param>
    public CastingSystem(SpellBook book) => Book = book;

    //the cast lines of a spell now; null when its slot holds another spell now: the cast stops, so it does not cast the
    //other spell
    private byte? LinesOf(SpellCast spell) => Book.CastLinesOf(spell.Slot, spell.AbilityName);

    /// <summary>
    ///     Why <paramref name="spell" /> cannot cast now: its slot does not hold it now, or its cooldown runs. The cooldown is
    ///     the one of the slot, so it says nothing about a spell that left it.
    /// </summary>
    public CastBlock BlockOf(SpellCast spell)
        => LinesOf(spell) is null            ? CastBlock.Gone
            : Book.IsOnCooldown(spell.Slot) ? CastBlock.Cooldown
                                              : CastBlock.None;

    private float ElapsedMs;
    private int LineIndex;

    //sends the cast of the spell that chants, at the last tick
    private Action<IAbilityConnection>? SendCast;

    /// <summary>
    ///     The spell currently being chanted. Null when no chant is in progress.
    /// </summary>
    public SpellCast? ChantingSpell { get; private set; }

    /// <summary>
    ///     The spell awaiting target selection. Independent of <see cref="ChantingSpell" /> so the player can
    ///     pre-aim a new spell while an existing chant is still running; <see cref="SelectTarget" /> aborts the
    ///     old chant and starts the new one.
    /// </summary>
    public SpellCast? TargetingSpell { get; private set; }

    /// <summary>
    ///     True when chant lines are being sent on a timer.
    /// </summary>
    public bool IsChanting => ChantingSpell is not null;

    /// <summary>
    ///     True when waiting for the player to select a target entity.
    /// </summary>
    public bool IsTargeting => TargetingSpell is not null;

    /// <summary>
    ///     True when any casting activity is in progress (targeting or chanting).
    /// </summary>
    public bool IsActive => IsTargeting || IsChanting;

    /// <summary>
    ///     Enters target selection mode for a spell. Does NOT touch any in-progress chant — the caller can
    ///     queue up the next spell's aim while the current chant keeps running.
    /// </summary>
    public void BeginTargeting(SpellCast spell) => TargetingSpell = spell;

    /// <summary>
    ///     Exits target selection without starting a cast. Preserves any in-progress chant.
    /// </summary>
    public void CancelTargeting() => TargetingSpell = null;

    /// <summary>
    ///     Handles a server-sent CancelCasting — aborts an in-progress chant only. Targeting state is left
    ///     alone so movement/auto-assail side effects on the server don't kick the player out of cast mode
    ///     when they haven't selected a target yet.
    /// </summary>
    public void CancelChant()
    {
        ChantingSpell = null;
        SendCast = null;
        LineIndex = 0;
        ElapsedMs = 0;
    }

    /// <summary>
    ///     Clears all casting activity — targeting and chanting alike.
    /// </summary>
    public void Reset()
    {
        CancelTargeting();
        CancelChant();
    }

    /// <summary>
    ///     Uses the currently-targeting spell on the supplied target. Aborts any in-progress chant (the new
    ///     spell always takes over) and either casts immediately (0-line spells) or begins a new chant. A spell whose slot holds
    ///     another spell now is not cast. Returns true if a chant was started, false if the spell was cast immediately or
    ///     no-op'd.
    /// </summary>
    public bool SelectTarget(
        uint targetId,
        int targetX,
        int targetY,
        IAbilityConnection connection)
    {
        var selected = TargetingSpell;
        TargetingSpell = null;

        if (selected is null)
            return false;

        return Start(selected, to => to.UseSpellOnTarget(selected.Slot, targetId, targetX, targetY), connection);
    }

    /// <summary>
    ///     Casts a prompt spell with <paramref name="args" />, the bytes after its slot (BRIG-195). It chants as a cast on a
    ///     target does, and the bytes go at the last tick. Returns true if a chant was started.
    /// </summary>
    public bool CastWithArgs(SpellCast spell, byte[] args, IAbilityConnection connection)
        => Start(spell, to => to.UseSpell(spell.Slot, args), connection);

    //casts at once, or starts the chant; sendCast sends the cast packet
    private bool Start(SpellCast selected, Action<IAbilityConnection> sendCast, IAbilityConnection connection)
    {
        //the cooldown can start, or the spell can leave its slot, while it waits for its target or its text; a chant that
        //runs then goes on
        if ((BlockOf(selected) != CastBlock.None) || (LinesOf(selected) is not { } lines))
            return false;

        //new spell overrides the current chant whether 0-line or multi-line
        CancelChant();

        if (lines == 0)
        {
            sendCast(connection);

            return false;
        }

        //begin new chant sequence
        ChantingSpell = selected;
        SendCast = sendCast;
        LineIndex = 1;
        ElapsedMs = 0;

        connection.SendBeginChant(lines);

        var firstChant = selected.ChantAt(0);

        if (!string.IsNullOrEmpty(firstChant))
            connection.SendChant(firstChant);

        return true;
    }

    /// <summary>
    ///     Ticks the chant timer. Sends the next chant line every second. On the final tick, sends the spell name and cast
    ///     packet. A chant whose slot holds another spell now stops with no cast.
    /// </summary>
    public void Update(float deltaMs, IAbilityConnection connection)
    {
        if (ChantingSpell is null)
            return;

        ElapsedMs += deltaMs;

        if (ElapsedMs < CHANT_INTERVAL_MS)
            return;

        ElapsedMs -= CHANT_INTERVAL_MS;

        if (LinesOf(ChantingSpell) is not { } castLines)
        {
            CancelChant();

            return;
        }

        if (LineIndex < castLines)
        {
            var chant = ChantingSpell.ChantAt(LineIndex);

            if (!string.IsNullOrEmpty(chant))
                connection.SendChant(chant);

            LineIndex++;
        } else
        {
            //final: send spell name as chant + cast packet
            connection.SendChant(ChantingSpell.AbilityName);
            SendCast?.Invoke(connection);
            CancelChant();
        }
    }
}