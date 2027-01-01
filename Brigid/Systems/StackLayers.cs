#region
using Brigid.Controls.Components;
#endregion

namespace Brigid.Systems;

/// <summary>
///     Draws the windows of a screen in the order of the control stack: the window with the keys is the one in front. Each
///     window has a layer of its own (<see cref="UIElement.ZIndex" />), and one that opens over a window of the same or a
///     higher layer goes above it while both are open.
/// </summary>
internal sealed class StackLayers
{
    //the own layer of each window that is raised now
    private readonly Dictionary<UIPanel, int> OwnLayers = [];

    /// <summary>
    ///     Gives each visible window of <paramref name="stack" /> that is a child of <paramref name="root" /> its layer, and
    ///     the windows that closed their own one again. The screen calls it at each update.
    /// </summary>
    public void Place(IReadOnlyList<UIPanel> stack, UIPanel root)
    {
        foreach (var window in OwnLayers.Keys.Where(window => !window.Visible || !stack.Contains(window)).ToList())
        {
            OwnLayers.Remove(window, out var own);
            window.ZIndex = own;
        }

        int? below = null;

        foreach (var window in stack)
        {
            if (!window.Visible || (window.Parent != root))
                continue;

            var own = OwnLayers.GetValueOrDefault(window, window.ZIndex);
            var layer = below is { } under && (own <= under) ? under + 1 : own;

            if (layer == own)
                OwnLayers.Remove(window);
            else
                OwnLayers[window] = own;

            window.ZIndex = layer;
            below = layer;
        }
    }
}
