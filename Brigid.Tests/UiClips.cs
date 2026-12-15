#region
using System.Reflection;
using Brigid.Controls.Components;
#endregion

namespace Brigid.Tests;

/// <summary>
///     Lays the clips of a tree as its draws lay them: the dispatcher's hit test reads the clip of the last draw, so a test
///     that hit-tests with no draw lays them first.
/// </summary>
internal static class UiClips
{
    private static readonly MethodInfo UpdateClipRect =
        typeof(UIElement).GetMethod("UpdateClipRect", BindingFlags.NonPublic | BindingFlags.Instance)!;

    /// <summary>Lays the clip of <paramref name="element" /> and of each element in it, top down.</summary>
    /// <param name="element">The top of the tree.</param>
    /// <param name="skip">An element that lays its own clip when it draws; its tree is left as it is.</param>
    public static void Lay(UIElement element, Func<UIElement, bool>? skip = null)
    {
        if (skip?.Invoke(element) == true)
            return;

        UpdateClipRect.Invoke(element, null);

        if (element is UIPanel panel)
            foreach (var child in panel.Children)
                Lay(child, skip);
    }
}
