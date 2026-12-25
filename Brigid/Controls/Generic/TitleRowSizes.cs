namespace Brigid.Controls.Generic;

/// <summary>
///     The sizes of the title row of the new HUD (BRIG-127, BRIG-203): the panels (<c>HudPanel</c>), the floating windows
///     (<c>HudFloatingWindow</c>) and the modals with the <see cref="ModalFrame.TitleRow" /> frame. The row is inside the
///     frame padding, its buttons are square, and the title keeps the place of two buttons clear at each end, so it stays
///     centred.
/// </summary>
public static class TitleRowSizes
{
    /// <summary>The distance from the edge of the frame to the title row and to the content.</summary>
    public const int PADDING = 6;

    /// <summary>The height of the title row.</summary>
    public const int HEIGHT = 16;

    /// <summary>The size of a square button in the title row.</summary>
    public const int BUTTON = ButtonTiers.SMALL;

    /// <summary>The gap between two buttons.</summary>
    public const int GAP = 2;

    /// <summary>The space that the title keeps clear at each end of the row.</summary>
    public const int CLEAR = 2 * BUTTON + GAP;

    /// <summary>The text of a maximize button while the window has its usual size.</summary>
    public const string MAXIMIZE_TEXT = "+";

    /// <summary>The text of a maximize button while the window fills the screen.</summary>
    public const string RESTORE_TEXT = "-";
}
