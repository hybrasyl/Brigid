using System.Text.RegularExpressions;

namespace Brigid.UiPrimitivesReport;

/// <summary>
///     One control that the source of the client makes. <paramref name="Name" /> has a <c>*</c> for each part that the
///     source computes (<c>row_*</c>), and is null when the control has no name.
/// </summary>
internal sealed partial record ChildControl(string Owner, string Type, string? Name, bool IsDecorative, string File, int Line)
{
    /// <summary>The name of a control whose name the scan cannot read.</summary>
    public const string UNREADABLE = "?";

    /// <summary>What a layout override and the smoke tests address: the class, then the name.</summary>
    public string? Reference => Name is null ? null : $"{Owner.ToLowerInvariant()}.{Name}";

    public string? Problem
        => IsDecorative ? null
            : Type == "new()" ? "has a type that the scan cannot read; write the type after new"
            : Name is null ? "has no Name; give it one, or put a //decorative: comment on its statement"
            : Name == UNREADABLE ? "has a name that the scan cannot read; give it as a string, a constant or a parameter"
            : GoodName().IsMatch(Name) ? null
            : $"has the name \"{Name}\"; a name has lowercase letters, digits and _ only";

    public string Describe() => $"{File}:{Line} {Type} in {Owner} {Problem}";

    [GeneratedRegex("^[a-z0-9_*]+$")]
    private static partial Regex GoodName();
}
