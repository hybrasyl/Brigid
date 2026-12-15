#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.Scrolling;

/// <summary>
///     A multi-line text box with its vertical scroll bar at its right: the edit of a Diary note, the body of the post form
///     and the editable paper. The box and the bar can have different parents (an <see cref="InputSlotPane" /> draws its
///     slot only behind a text box that is its direct child), so the field is not a panel. The owner adds
///     <see cref="Box" /> and <see cref="Bar" /> to their parents, calls <see cref="Place" /> at each layout and
///     <see cref="Sync" /> at each update while the field shows.
/// </summary>
public sealed class ScrollingTextField
{
    /// <param name="name">The name of the box.</param>
    /// <param name="barName">The name of the bar.</param>
    /// <param name="maxLength">The most characters that the box takes.</param>
    public ScrollingTextField(string name, string barName, int maxLength)
    {
        Box = new UITextBox
        {
            Name = name,
            IsMultiLine = true,
            IsSelectable = true,
            MaxLength = maxLength,
            IsTabStop = true
        };
        Box.SetForegroundRole(ThemeRoles.InputText);

        Bar = new ScrollBarControl { Name = barName };
        TextBoxScrollSync.Wire(Box, Bar);
    }

    public UITextBox Box { get; }

    public ScrollBarControl Bar { get; }

    /// <summary>
    ///     Puts the box in <paramref name="bounds" /> less the width of the bar, and the bar at the right of
    ///     <paramref name="bounds" />. The bounds are in the space of the bar's parent; <paramref name="boxOrigin" /> is the
    ///     place of the box's parent in that space.
    /// </summary>
    public void Place(Rectangle bounds, Point boxOrigin = default)
    {
        var boxWidth = Math.Max(0, bounds.Width - ScrollBarControl.DEFAULT_WIDTH);
        Box.SetBounds(new Rectangle(bounds.X - boxOrigin.X, bounds.Y - boxOrigin.Y, boxWidth, bounds.Height));
        Bar.SetBounds(new Rectangle(bounds.X + boxWidth, bounds.Y, ScrollBarControl.DEFAULT_WIDTH, bounds.Height));
    }

    /// <summary>Gives the bar the line count and the scroll of the box (<see cref="TextBoxScrollSync.Sync" />).</summary>
    public void Sync() => TextBoxScrollSync.Sync(Box, Bar);
}
