using System.Text;

namespace Brigid.UiPrimitivesReport;

/// <summary>The list of the controls of each class, for a person who makes a layout override or a smoke test.</summary>
internal static class ReportText
{
    public static string Of(IReadOnlyList<ChildControl> children)
    {
        var text = new StringBuilder("# Brigid UI controls\n\nEach control that the client makes, by its class and its name. A `*` is a part that the client computes, for example the number of a row.\n");

        foreach (var owner in children.GroupBy(child => child.Owner).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            text.Append($"\n## {owner.Key}\n\n`{owner.First().File}`\n\n| Reference | Control |\n|---|---|\n");

            foreach (var child in owner.OrderBy(child => child.Line))
                text.Append($"| {(child.Reference is { } reference ? $"`{reference}`" : child.IsDecorative ? "(decorative)" : "**no name**")} | {child.Type} |\n");
        }

        return text.ToString();
    }
}
