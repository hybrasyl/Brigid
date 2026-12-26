#region
using Brigid.Controls.Components;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     A row of one line of text in a list of a window of the new HUD (<see cref="HudRow{T}" />). A dimmed row shows in
///     the disabled colour, with no hover.
/// </summary>
internal sealed class HudTextRow<T> : HudRow<T> where T : class
{
    /// <summary>The space at each side of the text.</summary>
    internal const int PAD = 4;

    private readonly UILabel Text;

    public HudTextRow(int width, int height) : base(width, height)
    {
        Text = HudText.Label("text", ThemeRoles.Text);
        Text.SetBounds(new Rectangle(PAD, 0, Math.Max(0, width - 2 * PAD), height));
        AddChild(Text);
    }

    public bool IsDimmed { get; private set; }

    internal string TextShown => Text.Text;

    protected override bool ShowsHover => !IsDimmed;

    /// <summary>
    ///     Shows <paramref name="item" /> as <paramref name="text" />, or hides the row for null. The text starts
    ///     <paramref name="indent" /> pixels from the left (a topic under its header in the Help window); <paramref name="role" />
    ///     replaces the text role of the state (a header in the title colour).
    /// </summary>
    public void Bind(T? item, string text, bool selected, bool dimmed = false, int indent = PAD, string? role = null)
    {
        IsSelected = selected;
        IsDimmed = dimmed;

        if (!SetItem(item))
            return;

        Text.SetBounds(new Rectangle(indent, 0, Math.Max(0, Width - indent - PAD), Height));
        Text.Text = text;
        Text.SetForegroundRole(role ?? (dimmed ? ThemeRoles.TextDisabled : selected ? ThemeRoles.TextSelected : ThemeRoles.Text));
    }
}
