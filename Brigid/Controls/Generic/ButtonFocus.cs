#region
using Brigid.Definitions;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     The keyboard focus of a group of buttons (BRIG-223): the main menu with its alert, and the login notice. Tab, Right and Down go to
///     the next button, and Shift+Tab, Left and Up to the one before it. A disabled button, or one that does not show, is passed, and the
///     ends wrap. The button with the focus shows it (<see cref="ButtonBase.SetKeyFocus" />). A click of the mouse on
///     a button of the group hides the focus, and the next key goes on from that button; a host can also hide it
///     (<see cref="Hide" />).
/// </summary>
public sealed class ButtonFocus
{
    private readonly List<ButtonBase> Buttons = [];
    private readonly int FixedCount;

    //the place in the order, or -1 before the first key or click
    private int Index = -1;
    private bool Pressing;

    /// <param name="buttons">The buttons in the order of the keys.</param>
    public ButtonFocus(IReadOnlyList<ButtonBase> buttons)
    {
        Add(buttons);
        FixedCount = buttons.Count;
    }

    /// <summary>
    ///     Puts <paramref name="buttons" /> after the buttons of the constructor, in place of the last ones. They are new
    ///     buttons at each call. A focus on a button that goes away hides, and the next key starts at an end.
    /// </summary>
    public void SetLast(IReadOnlyList<ButtonBase> buttons)
    {
        if (Index >= FixedCount)
        {
            Hide();
            Index = -1;
        }

        Buttons.RemoveRange(FixedCount, Buttons.Count - FixedCount);
        Add(buttons);
    }

    private void Add(IReadOnlyList<ButtonBase> buttons)
    {
        foreach (var button in buttons)
        {
            Buttons.Add(button);
            button.Clicked += () => OnClicked(button);
        }
    }

    /// <summary>True after a key moved the focus, until <see cref="Hide" /> or a click, also while its button is disabled.</summary>
    public bool Shows { get; private set; }

    /// <summary>The button that shows the focus and can be pressed, or null.</summary>
    public ButtonBase? Focused => Shows && CanTake(Buttons[Index]) ? Buttons[Index] : null;

    /// <summary>Gives the focus to a button of the group.</summary>
    public void Focus(ButtonBase button)
    {
        var index = Buttons.IndexOf(button);

        if (index >= 0)
            Set(index, true);
    }

    /// <summary>Hides the focus. The next move key goes on from its place.</summary>
    public void Hide()
    {
        if (Shows)
            Set(Index, false);
    }

    /// <summary>Moves the focus for a move key. True when the key is one.</summary>
    public bool TakeMoveKey(KeyDownEvent e)
    {
        if (e.Ctrl || e.Alt || e.Meta)
            return false;

        switch (e.Key)
        {
            case Keys.Tab:
                Move(e.Shift ? -1 : 1);

                return true;

            case Keys.Down or Keys.Right:
                Move(1);

                return true;

            case Keys.Up or Keys.Left:
                Move(-1);

                return true;

            default:
                return false;
        }
    }

    /// <summary>Presses the button that shows the focus. False when no button does.</summary>
    public bool Press()
    {
        if (Focused is not { } button)
            return false;

        Pressing = true;

        try
        {
            button.PressByKey();
        } finally
        {
            Pressing = false;
        }

        return true;
    }

    private void Move(int step)
    {
        //with no place yet, the next button is the first one, and the one before is the last one
        var index = (Index < 0) && (step < 0) ? 0 : Index;

        for (var i = 0; i < Buttons.Count; i++)
        {
            index = (index + step + Buttons.Count) % Buttons.Count;

            if (!CanTake(Buttons[index]))
                continue;

            Set(index, true);

            return;
        }
    }

    //the click of an alert's action can take its button out of the group first
    private void OnClicked(ButtonBase button)
    {
        var index = Buttons.IndexOf(button);

        if (!Pressing && (index >= 0))
            Set(index, false);
    }

    private void Set(int index, bool shows)
    {
        if (Index >= 0)
            Buttons[Index].SetKeyFocus(false);

        Index = index;
        Shows = shows;
        Buttons[index].SetKeyFocus(shows);
    }

    private static bool CanTake(ButtonBase button) => button is { Enabled: true, IsEffectivelyVisible: true };
}
