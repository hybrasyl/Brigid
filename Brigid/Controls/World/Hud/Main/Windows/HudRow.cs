#region
using System.Diagnostics.CodeAnalysis;
using Brigid.Controls.Components;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     The base of a row in a list of a window of the new HUD. The row shows its <see cref="Item" />, and hides with no
///     item. It has the selected fill while <see cref="IsSelected" />, and the row hover colour under the pointer while
///     <see cref="ShowsHover" />. A left click raises <see cref="Clicked" /> with the item; a subclass that takes other
///     clicks overrides them.
/// </summary>
internal abstract class HudRow<T> : UIPanel where T : class
{
    protected HudRow(int width, int height)
    {
        Width = width;
        Height = height;
        Visible = false;
    }

    /// <summary>The item that the row shows, or null.</summary>
    public T? Item { get; private set; }

    public bool IsSelected { get; protected set; }

    /// <summary>True while the pointer is on the row.</summary>
    protected bool Hovered { get; private set; }

    /// <summary>Whether the pointer on the row shows the hover colour. All rows show it by default.</summary>
    protected virtual bool ShowsHover => true;

    public event Action<T>? Clicked;

    protected internal override Color? DrawnBackgroundColor
        => IsSelected ? ThemeColor(ThemeRoles.RowSelected)
            : Hovered && ShowsHover ? ThemeColor(ThemeRoles.RowHover) : null;

    /// <summary>Sets the item of the row, and shows the row for an item. Returns true when the row shows.</summary>
    protected bool SetItem([NotNullWhen(true)] T? item)
    {
        Item = item;
        Visible = item is not null;

        return Visible;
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
