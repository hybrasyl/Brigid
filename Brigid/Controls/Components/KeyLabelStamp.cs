#region
using Brigid.Systems.Keybinds;
#endregion

namespace Brigid.Controls.Components;

/// <summary>
///     The <see cref="KeyLabels.Generation" /> at which a control last named a key. A change of the keyboard layout bumps
///     the generation, and then <see cref="Changed" /> is true until the control names its keys again and calls
///     <see cref="Mark" />. A new stamp is current, because a control names its keys when it is made or shown.
/// </summary>
public sealed class KeyLabelStamp
{
    private int Generation = KeyLabels.Generation;

    /// <summary>True when the key names are from another layout than the current one.</summary>
    public bool Changed => Generation != KeyLabels.Generation;

    /// <summary>Records that the key names are from the current layout.</summary>
    public void Mark() => Generation = KeyLabels.Generation;
}
