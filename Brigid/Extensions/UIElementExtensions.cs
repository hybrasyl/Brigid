#region
using Brigid.Controls.Components;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Extensions;

public static class UIElementExtensions
{
    private static readonly Rectangle ScreenRect = new(
        0,
        0,
        ChaosGame.VIRTUAL_WIDTH,
        ChaosGame.VIRTUAL_HEIGHT);

    extension(UIElement element)
    {
        /// <summary>True when <paramref name="other" /> is this element or an element in it.</summary>
        public bool Holds(UIElement? other)
        {
            for (var current = other; current is not null; current = current.Parent)
                if (current == element)
                    return true;

            return false;
        }

        public void CenterHorizontallyOnScreen() => element.X = ScreenRect.CenterX(element.Width);

        public void CenterIn(Rectangle rect)
        {
            element.X = rect.CenterX(element.Width);
            element.Y = rect.CenterY(element.Height);
        }

        public void CenterVerticallyOnScreen() => element.Y = ScreenRect.CenterY(element.Height);
    }
}