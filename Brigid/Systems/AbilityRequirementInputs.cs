#region
using Brigid.Collections;
using Brigid.ViewModel;
#endregion

namespace Brigid.Systems;

/// <summary>
///     The attributes that decide the state of an ability of the class (<see cref="AbilityRequirements" />). An attributes
///     packet comes at each change of the vitals, so a list of abilities builds again only when these change.
/// </summary>
internal readonly record struct AbilityRequirementInputs(bool HasData, byte Level, byte Ability, byte Str, byte Int, byte Wis, byte Con, byte Dex, bool IsMaster)
{
    public static AbilityRequirementInputs Of(PlayerAttributes attributes)
        => attributes.Current is { } attrs
            ? new AbilityRequirementInputs(true, attrs.Level, attrs.Ability, attrs.Str, attrs.Int, attrs.Wis, attrs.Con, attrs.Dex, WorldState.IsMaster)
            : new AbilityRequirementInputs(false, 0, 0, 0, 0, 0, 0, 0, WorldState.IsMaster);
}
