#region
using Brigid.Rendering;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     The standard sizes of a text button or a tab (BRIG-233). A tier holds the height of the box and the size of the text
///     in it, so the ink of each face, and the border, have clear space between them.
/// </summary>
public enum ButtonTier
{
    /// <summary>14 px, with the small text: title-row buttons, tool buttons and chat tabs.</summary>
    Small,

    /// <summary>18 px: most buttons and tabs.</summary>
    Normal,

    /// <summary>24 px: the columns of the menus.</summary>
    Large
}

/// <summary>The sizes of each <see cref="ButtonTier" />. The heights are constants, so that a layout can use them.</summary>
public static class ButtonTiers
{
    /// <summary>The height of a <see cref="ButtonTier.Small" /> box.</summary>
    public const int SMALL = 14;

    /// <summary>The height of a <see cref="ButtonTier.Normal" /> box.</summary>
    public const int NORMAL = 18;

    /// <summary>The height of a <see cref="ButtonTier.Large" /> box.</summary>
    public const int LARGE = 24;

    extension(ButtonTier tier)
    {
        /// <summary>The height of the box.</summary>
        public int Height => tier switch
        {
            ButtonTier.Small  => SMALL,
            ButtonTier.Normal => NORMAL,
            ButtonTier.Large  => LARGE,
            _                 => throw new ArgumentOutOfRangeException(nameof(tier), tier, null)
        };

        /// <summary>The size of the text in the box.</summary>
        public TextSize TextSize => tier == ButtonTier.Small ? TextSize.Small : TextSize.Normal;
    }
}
