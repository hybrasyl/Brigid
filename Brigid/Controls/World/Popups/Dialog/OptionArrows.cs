#region
using Brigid.Definitions;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.World.Popups.Dialog;

/// <summary>
///     The rule of Up and Down over the options of an NPC dialogue, for the Dialogue window of New and the retail dialogue:
///     a key that was down before the options came does not move through them.
/// </summary>
internal sealed class OptionArrows
{
    //the arrow keys that went down since the options came: only their repeats move the focus
    private readonly HashSet<Keys> Pressed = [];

    /// <summary>Other options show.</summary>
    public void Reset() => Pressed.Clear();

    /// <summary>
    ///     The step of a key over the options: -1 or 1, or 0 for an arrow that does not move. Null for a key that is not an
    ///     arrow, or that has a modifier: it goes on to the world.
    /// </summary>
    public int? StepOf(KeyDownEvent e)
    {
        if (e.Key is not (Keys.Up or Keys.Down) || (e.Modifiers != KeyModifiers.None))
            return null;

        if (!e.IsRepeat)
            Pressed.Add(e.Key);

        if (!Pressed.Contains(e.Key) || e.IsHeldFromElsewhere)
            return 0;

        return e.Key == Keys.Up ? -1 : 1;
    }

    /// <summary>The option after <paramref name="step" /> from <paramref name="index" /> (-1 for none), with a wrap at the ends.</summary>
    public static int Move(int index, int step, int count)
        => ((index < 0) && (step < 0) ? count - 1 : index + step + count) % count;
}
