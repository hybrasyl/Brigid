#region
using Brigid.Controls.Components;
using Brigid.Rendering;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>The one order of the states of a button box, and the theme part of each state.</summary>
internal static class ButtonFaceStates
{
    /// <summary>The state to show: disabled, then pressed, then hover.</summary>
    public static ButtonFaceState Of(bool enabled, bool pressed, bool hovered)
        => !enabled ? ButtonFaceState.Disabled
            : pressed ? ButtonFaceState.Pressed
            : hovered ? ButtonFaceState.Hover : ButtonFaceState.Normal;

    extension(ButtonFaceState state)
    {
        /// <summary>The button part of the theme for the state.</summary>
        public string PartRole => state switch
        {
            ButtonFaceState.Disabled => ThemeRoles.ButtonDisabled,
            ButtonFaceState.Pressed  => ThemeRoles.ButtonPressed,
            ButtonFaceState.Hover    => ThemeRoles.ButtonHover,
            _                    => ThemeRoles.ButtonNormal
        };
    }
}
