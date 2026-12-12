using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Xunit;

namespace Brigid.Tests;

/// <summary>
///     BRIG-218: a check box and its label in one row. A click on any part of the row toggles the box and raises one
///     event; a set of the value raises nothing. The Config panel, the Options settings and the chat tab editor use it.
/// </summary>
[Collection("FontEngine")]
public sealed class LabeledCheckBoxTests
{
    public LabeledCheckBoxTests() => FontEngine.Initialize(0);

    private static Rectangle Bounds(UIElement element) => new(element.X, element.Y, element.Width, element.Height);

    [Fact]
    public void AClickOnTheRowTogglesTheBoxOnce()
    {
        var check = new LabeledCheckBox("Show toasts", 120, 18);
        var changes = new List<bool>();
        check.CheckedChanged += changes.Add;

        check.OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.True(check.Checked);
        Assert.Equal([true], changes);
    }

    [Fact]
    public void AClickOnTheBoxTogglesItOnce()
    {
        var check = new LabeledCheckBox("Show toasts", 120, 18);
        var changes = new List<bool>();
        check.CheckedChanged += changes.Add;

        check.Box.OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.True(check.Checked);
        Assert.Equal([true], changes);
    }

    [Fact]
    public void ASetOfTheValueRaisesNothing()
    {
        var check = new LabeledCheckBox("Show toasts", 120, 18);
        var changes = 0;
        check.CheckedChanged += _ => changes++;

        check.Checked = true;
        check.OnClick(new ClickEvent { Button = MouseButton.Right });

        Assert.True(check.Checked);
        Assert.Equal(0, changes);
    }

    //the box is centred in the row, and the label takes the rest of the row after the gap
    [Fact]
    public void TheBoxIsCentredAndTheLabelFillsTheRow()
    {
        var check = new LabeledCheckBox("Show toasts", 120, 18, 6);

        check.SetBounds(new Rectangle(10, 20, 150, 24));

        Assert.Equal(new Rectangle(0, (24 - CheckBox.DEFAULT_SIZE) / 2, CheckBox.DEFAULT_SIZE, CheckBox.DEFAULT_SIZE), Bounds(check.Box));
        var label = check.Children.Single(child => child.Name == "label");
        Assert.Equal(new Rectangle(CheckBox.DEFAULT_SIZE + 6, 0, 150 - CheckBox.DEFAULT_SIZE - 6, 24), Bounds(label));
    }
}
