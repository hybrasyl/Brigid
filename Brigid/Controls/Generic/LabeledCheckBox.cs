#region
using Brigid.Controls.Components;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     A <see cref="CheckBox" /> and its label in one row (BRIG-218). The box is at the left, centred in the height of the
///     row, and the label fills the rest of the row in the <see cref="ThemeRoles.Text" /> colour. A click on any part of
///     the row toggles the box, as on the launcher. The host places the row with <see cref="UIElement.SetBounds" />. The
///     children are named <c>box</c> and <c>label</c>.
/// </summary>
public sealed class LabeledCheckBox : UIPanel
{
    /// <summary>The space between the box and its label, when the host gives none.</summary>
    public const int DEFAULT_GAP = 4;

    private readonly int Gap;
    private readonly UILabel Label;

    /// <summary>The box. Internal for the tests.</summary>
    internal CheckBox Box { get; }

    /// <summary>Raised when the player toggles the box, with the new value. A set of <see cref="Checked" /> raises nothing.</summary>
    public event Action<bool>? CheckedChanged;

    /// <summary>True while the box is checked. A set raises no event, so the host can show a stored value.</summary>
    public bool Checked
    {
        get => Box.Checked;
        set => Box.Checked = value;
    }

    /// <summary>The text of the label.</summary>
    public string Text
    {
        get => Label.Text;
        set => Label.Text = value;
    }

    /// <param name="text">The text of the label.</param>
    /// <param name="width">Width of the row.</param>
    /// <param name="height">Height of the row; the box is centred in it.</param>
    /// <param name="gap">The space between the box and the label.</param>
    public LabeledCheckBox(string text, int width, int height = CheckBox.DEFAULT_SIZE, int gap = DEFAULT_GAP)
    {
        Gap = gap;
        Box = new CheckBox { Name = "box" };
        Box.CheckedChanged += value => CheckedChanged?.Invoke(value);
        Label = ThemedText.Label("label", ThemeRoles.Text);
        Label.Text = text;

        AddChild(Box);
        AddChild(Label);
        SetBounds(new Rectangle(0, 0, width, height));
    }

    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);
        Box.X = 0;
        Box.Y = (Height - CheckBox.DEFAULT_SIZE) / 2;

        var labelX = CheckBox.DEFAULT_SIZE + Gap;
        Label.SetBounds(new Rectangle(labelX, 0, Math.Max(0, Width - labelX), Height));
    }

    //a click on the label or the space of the row toggles the box; a click on the box toggles it in the box
    public override void OnClick(ClickEvent e)
    {
        if (e.Button != MouseButton.Left)
            return;

        Box.Toggle();
        e.Handled = true;
    }
}
