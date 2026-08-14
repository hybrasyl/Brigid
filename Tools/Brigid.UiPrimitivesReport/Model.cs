namespace Brigid.UiPrimitivesReport;

/// <summary>An addressable child control of an authored panel — what a datf pack would target for a reskin.</summary>
internal sealed record ChildRef(
    string Ref,             // e.g. "bankshoppanel.titlelabel"
    string Member,          // C# field/property name, or the prefab control name for prefab children
    string Type,            // element control type (arrays/lists unwrapped): UILabel, TextButton, ItemRow, ...
    string Classification,  // "primitive" | "shared" | "one-off"
    string Source,          // "field" | "prefab" | "inline"
    bool Repeated,          // backed by an array/list of controls
    int? Count,             // element count when statically known
    string? PrefabName,     // the legacy control-file entry name when created via CreateXxx("name")
    bool DatBacked,         // draws from a legacy .dat prefab/sprite
    string? Notes,
    IReadOnlyList<ChildRef> Children); // nested sub-children (e.g. rows -> iconimage)

/// <summary>
///     An inline child control with no field or prefab name behind it, so no pack can address it. Either a genuine
///     decorative element — which must say so with a <c>//decorative:</c> comment — or a gap to close by naming it.
///     See <c>docs/architecture/brigid-skinnable-primitives.md</c>.
/// </summary>
internal sealed record AnonymousChild(
    string Type,            // the control type constructed inline: UILabel, UIImage, ...
    int Line,               // 1-based source line of the construction
    bool Decorative);       // a //decorative: comment leads the containing statement

/// <summary>An authored panel/popup the team built, with its addressable children.</summary>
internal sealed record PanelEntry(
    string Class,           // BankShopPanel
    string RefBase,         // bankshoppanel
    string Base,            // immediate base type
    string File,            // repo-relative source path
    string? Summary,        // first line of the class XML doc
    bool DatBacked,         // uses any legacy .dat prefab/sprite
    string? PrefabName,     // the PrefabPanel control-file this panel loads (base("_x")), if any
    IReadOnlyList<string> Assets, // legacy .dat asset names referenced directly
    int AnonymousChildren,  // inline unnamed UI children (not individually addressable)
    IReadOnlyList<AnonymousChild> Anonymous, // one row per anonymous child — the per-panel gap list
    IReadOnlyList<ChildRef> Children)
{
    /// <summary>Anonymous children that claim no decorative exemption — the ones this panel must still fix.</summary>
    public int UnexplainedAnonymous => Anonymous.Count(a => !a.Decorative);

    /// <summary>True when every child is addressable or explicitly decorative — the panel is up to spec.</summary>
    public bool UpToSpec => UnexplainedAnonymous == 0;
}

/// <summary>A custom control used as a child by one or more panels — the reusable authored building blocks.</summary>
internal sealed record SharedControl(
    string Type,
    bool Shared,            // used by >= 2 panels
    string? File,
    IReadOnlyList<string> UsedBy);

internal sealed record ReportStats(
    int Panels,
    int SharedCustomControls,
    int AddressableRefs,
    int DatBackedPanels,
    int AnonymousChildren,      // inline children with nothing to key on
    int UnexplainedAnonymous,   // of those, the ones with no //decorative: exemption — the work remaining
    int PanelsUpToSpec)         // panels with zero unexplained anonymous children
{
    /// <summary>
    ///     Share of child controls a pack can address, counting an explicitly decorative child as intentional rather
    ///     than as a gap. 100% means every panel is up to spec.
    /// </summary>
    public double NameCoverage
        => (AddressableRefs + AnonymousChildren) == 0
            ? 1d
            : (double)(AddressableRefs + (AnonymousChildren - UnexplainedAnonymous)) / (AddressableRefs + AnonymousChildren);
}

/// <summary>The full authored-UI-primitive report (serialized to JSON; rendered to Markdown).</summary>
internal sealed record Report(
    string GeneratedUtc,
    string RepoRoot,
    string RefScheme,
    ReportStats Stats,
    IReadOnlyList<PanelEntry> Panels,
    IReadOnlyList<SharedControl> SharedControls);
