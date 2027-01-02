#region
using Brigid.Controls.Components;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     A primitive, asset-free choice in one row: a label and a drop-down. A subclass gives the entries and turns an index
///     into its value.
///     <para>
///         The row is as tall as the drop-down: while the list is open, the row grows with it, so the list draws and
///         takes clicks below the row. Give the row a <see cref="UIElement.ZIndex" /> above the siblings that the open list
///         covers. The children are named <c>label</c> and <c>choice</c>.
///     </para>
/// </summary>
public abstract class ChoicePicker : UIPanel
{
    /// <summary>The width of the label column, and the place of the drop-down.</summary>
    internal const int LABEL_W = 56;

    /// <summary>The width of the drop-down.</summary>
    internal const int CHOICE_W = 180;

    /// <summary>The drop-down. Internal for the tests.</summary>
    internal DropDown Choice { get; }

    /// <summary>
    ///     The most rows that the open list shows (<see cref="DropDown.MaxVisibleRows" />). The host sets it from the space
    ///     below the row, so that the list stays inside the host with any number of entries.
    /// </summary>
    public int MaxListRows
    {
        get => Choice.MaxVisibleRows;
        set => Choice.MaxVisibleRows = value;
    }

    /// <param name="text">The text of the label.</param>
    /// <param name="width">Width of the row.</param>
    /// <param name="rowHeight">Height of the row, and of the drop-down box and its list rows.</param>
    /// <param name="entries">The texts of the entries, in order.</param>
    protected ChoicePicker(string text, int width, int rowHeight, IEnumerable<string> entries)
    {
        Width = width;
        Height = rowHeight;

        var label = ThemedText.Label("label", ThemeRoles.Text);
        label.Text = text;
        label.SetBounds(new Rectangle(0, 0, LABEL_W, rowHeight));

        Choice = new DropDown([.. entries], CHOICE_W, rowHeight) { Name = "choice", X = LABEL_W, Y = 0 };
        Choice.SelectionChanged += OnChosen;
        //the list is clipped to this row and a click outside the row does not reach it, so the row grows with the list at
        //once: a row that grows in Update misses a click on the list in the frame that opened it
        Choice.OpenChanged += () => Height = Choice.Height;

        AddChild(label);
        AddChild(Choice);
    }

    /// <summary>Chooses an entry, as a click on it does. Internal for the tests.</summary>
    internal void Choose(int index)
    {
        Choice.SetSelected(index);
        OnChosen(index);
    }

    /// <summary>The player chose the entry <paramref name="index" />.</summary>
    protected abstract void OnChosen(int index);
}
