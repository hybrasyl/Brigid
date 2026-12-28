#region
using Brigid.Controls.Components;
using Brigid.Definitions;
#endregion

namespace Brigid.Tests;

/// <summary>A click through the dispatcher, so it reaches the element that a player hits.</summary>
internal static class UiClicks
{
    /// <summary>Clicks the left button at a point of the tree of <paramref name="root" />.</summary>
    /// <param name="skip">An element that lays its own clip (<see cref="UiClips.Lay" />).</param>
    public static void ClickAt(this InputDispatcher dispatcher, UIPanel root, int x, int y, Func<UIElement, bool>? skip = null)
    {
        UiClips.Lay(root, skip);
        dispatcher.DispatchMouseButton(root, x, y, 0, KeyModifiers.None, MouseButton.Left, isPress: true);
        dispatcher.DispatchMouseButton(root, x, y, 0, KeyModifiers.None, MouseButton.Left, isPress: false);
    }
}
