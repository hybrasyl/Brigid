#region
using Brigid.Controls.Components;
using Brigid.Rendering;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     A panel that shows the tooltips of the buttons in it (<see cref="ButtonBase.TooltipLines" />): the new HUD, a
///     <see cref="TooltipModal" /> and the lobby main menu. A button
///     finds the first host above it when the pointer comes on it, so a button that a window adds later needs no wiring.
/// </summary>
public interface ITooltipHost
{
    /// <summary>Shows <paramref name="lines" /> for <paramref name="anchor" />; the lines are read while they show.</summary>
    void ShowTooltip(UIElement anchor, Func<IReadOnlyList<TooltipLine>> lines);

    /// <summary>Hides the tooltip when it shows for <paramref name="anchor" />.</summary>
    void HideTooltip(UIElement anchor);

    /// <summary>The first host above <paramref name="element" />, or null: the host of a button's tooltip, or of a list row's.</summary>
    public static ITooltipHost? Above(UIElement element)
    {
        for (var current = element.Parent; current is not null; current = current.Parent)
            if (current is ITooltipHost host)
                return host;

        return null;
    }
}

/// <summary>The lines of a button tooltip that is one line of text in the <see cref="ThemeRoles.Text" /> role.</summary>
public static class ButtonTooltip
{
    /// <summary>A fixed text.</summary>
    public static Func<IReadOnlyList<TooltipLine>> Text(string text)
    {
        IReadOnlyList<TooltipLine> lines = [TooltipLine.Themed(text, ThemeRoles.Text)];

        return () => lines;
    }

    /// <summary>A text that the button reads at each show, as a state that changes ("Hide chat", "Show chat").</summary>
    public static Func<IReadOnlyList<TooltipLine>> Text(Func<string> text) => () => [TooltipLine.Themed(text(), ThemeRoles.Text)];
}
