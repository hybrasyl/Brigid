#region
using Brigid.Controls.Components;
using Brigid.Rendering;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     The field rows of a profile, which the Details window, the Inspect window and the status book share (BRIG-151,
///     BRIG-196): a label beside each value. A window with other fields than <see cref="Names" /> gives its own list.
/// </summary>
internal static class ProfileFieldRows
{
    /// <summary>The fields, in the order of the rows.</summary>
    public static readonly string[] Names = ["Name", "Class", "Species", "Guild", "Rank", "Nation", "Title"];

    /// <summary>The label of each field, added to <paramref name="parent" />.</summary>
    public static UILabel[] AddLabels(UIPanel parent, IReadOnlyList<string>? names = null)
        => (names ?? Names).Select(name =>
                {
                    var label = HudText.Label($"{name.ToLowerInvariant()}_label", ThemeRoles.Text);
                    label.Text = name;
                    parent.AddChild(label);

                    return label;
                })
                .ToArray();

    /// <summary>
    ///     A value label for each of the first <paramref name="count" /> fields, added to <paramref name="parent" />. The
    ///     Details window has one fewer: its Title is a drop-down.
    /// </summary>
    public static UILabel[] AddValues(UIPanel parent, int count, IReadOnlyList<string>? names = null)
        => (names ?? Names).Take(count)
                .Select(name =>
                {
                    var value = HudText.Label(name.ToLowerInvariant(), ThemeRoles.Text);
                    parent.AddChild(value);

                    return value;
                })
                .ToArray();
}
