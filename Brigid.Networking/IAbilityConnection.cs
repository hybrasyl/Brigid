namespace Brigid.Networking;

/// <summary>
///     The packets of a use of a skill or a spell and of its chant (BRIG-187). <see cref="ConnectionManager" /> sends them;
///     a test reads them back.
/// </summary>
public interface IAbilityConnection
{
    /// <summary>Sends the start of a chant of <paramref name="castLineCount" /> lines.</summary>
    void SendBeginChant(byte castLineCount);

    /// <summary>Sends one line of a chant.</summary>
    void SendChant(string message);

    /// <summary>Sends a skill use request.</summary>
    void UseSkill(byte slot);

    /// <summary>Sends a spell use request, with the bytes of a prompt spell after the slot.</summary>
    void UseSpell(byte slot, byte[]? argsData = null);

    /// <summary>Sends a targeted spell cast at a specific entity and position.</summary>
    void UseSpellOnTarget(byte slot, uint targetId, int targetX, int targetY);
}
