#region
using Brigid.Controls.Components;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     A row of one line of text in a list of a window of the new HUD: the selected fill while it is selected, and the row
///     hover colour under the pointer. A dimmed row shows in the disabled colour, with no hover. A click raises
///     <see cref="Clicked" /> with the item of the row.
/// </summary>
internal sealed class HudTextRow<T> : UIPanel where T : class
{
    private const int PAD = 4;

    private readonly UILabel Text;
    private bool Hovered;

    public HudTextRow(int width, int height)
    {
        Width = width;
        Height = height;
        Visible = false;

        Text = HudText.Label("text", ThemeRoles.Text);
        Text.SetBounds(new Rectangle(PAD, 0, Math.Max(0, width - 2 * PAD), height));
        AddChild(Text);
    }

    /// <summary>The item that the row shows, or null.</summary>
    public T? Item { get; private set; }

    public bool IsSelected { get; private set; }

    public bool IsDimmed { get; private set; }

    internal string TextShown => Text.Text;

    public event Action<T>? Clicked;

    protected internal override Color? DrawnBackgroundColor
        => IsSelected ? ThemeColor(ThemeRoles.RowSelected)
            : Hovered && !IsDimmed ? ThemeColor(ThemeRoles.RowHover) : null;

    /// <summary>Shows <paramref name="item" /> as <paramref name="text" />, or hides the row for null.</summary>
    public void Bind(T? item, string text, bool selected, bool dimmed = false)
    {
        Item = item;
        Visible = item is not null;
        IsSelected = selected;
        IsDimmed = dimmed;

        if (item is null)
            return;

        Text.Text = text;
        Text.SetForegroundRole(dimmed ? ThemeRoles.TextDisabled : selected ? ThemeRoles.TextSelected : ThemeRoles.Text);
    }

    public override void OnMouseEnter() => Hovered = true;

    public override void OnMouseLeave() => Hovered = false;

    public override void ResetInteractionState()
    {
        Hovered = false;
        base.ResetInteractionState();
    }

    public override void OnClick(ClickEvent e)
    {
        if ((e.Button == MouseButton.Left) && Item is { } item)
            Clicked?.Invoke(item);

        e.Handled = true;
    }
}
