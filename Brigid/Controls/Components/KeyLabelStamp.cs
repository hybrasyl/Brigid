#region
using Brigid.Systems.Keybinds;
#endregion

namespace Brigid.Controls.Components;

/// <summary>
///     The <see cref="KeyLabels.Generation" /> and the <see cref="Keybinds.Generation" /> at which a control last named a
///     key. A change of the keyboard layout, or of a binding, bumps one of them, and then <see cref="Changed" /> is true
///     until the control names its keys again and calls <see cref="Mark" />. A new stamp is current, because a control names its keys when it is made or shown.
/// </summary>
public sealed class KeyLabelStamp
{
    private (int Labels, int Binds) Named = Now;

    private static (int Labels, int Binds) Now => (KeyLabels.Generation, Keybinds.Generation);

    /// <summary>True when the key names are from another layout, or from before a change of a key.</summary>
    public bool Changed => Named != Now;

    /// <summary>Records that the key names are current.</summary>
    public void Mark() => Named = Now;
}
