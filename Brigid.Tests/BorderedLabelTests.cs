#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Definitions;
using Brigid.Rendering;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The bordered label: the look of a button with no click of its own, so a click on it goes on to its parent through
///     the dispatcher, which ends a click at the first panel that it reaches.
/// </summary>
[Collection("FontEngine")]
public sealed class BorderedLabelTests
{
    public BorderedLabelTests() => FontEngine.Initialize(0);

    //a panel that counts the clicks that reach it
    private sealed class ClickCounter : UIPanel
    {
        public int Clicks;

        public override void OnClick(ClickEvent e)
        {
            Clicks++;
            e.Handled = true;
        }
    }

    [Fact]
    public void AClickOnTheLabelReachesItsParent()
    {
        var parent = new ClickCounter { Width = 100, Height = 20 };
        var label = new BorderedLabel(ButtonTier.Small) { Name = "label", Width = 80, Text = "Buy" };
        parent.AddChild(label);
        var updateClip = typeof(UIElement).GetMethod("UpdateClipRect", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        updateClip.Invoke(parent, null);
        updateClip.Invoke(label, null);

        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        dispatcher.DispatchMouseButton(parent, 5, 5, 0, KeyModifiers.None, MouseButton.Left, isPress: true);
        dispatcher.DispatchMouseButton(parent, 5, 5, 0, KeyModifiers.None, MouseButton.Left, isPress: false);

        Assert.Same(label, InputDispatcher.HitTest(parent, 5, 5));
        Assert.Equal(1, parent.Clicks);
    }

    [Fact]
    public void EachStateHasTheFillAndThePartOfItsButtonState()
    {
        var label = new BorderedLabel(ButtonTier.Normal);

        Assert.Equal(ThemeRoles.ButtonNormal, label.StateRole);
        Assert.Equal(DialogPalette.ButtonIdleFill, label.DrawnBackgroundColor);

        label.OnMouseEnter();
        Assert.Equal(ThemeRoles.ButtonHover, label.StateRole);
        Assert.Equal(DialogPalette.ButtonHoverFill, label.DrawnBackgroundColor);

        label.Selected = true;
        Assert.Equal(ThemeRoles.ButtonPressed, label.StateRole);
        Assert.Equal(DialogPalette.ButtonPressFill, label.DrawnBackgroundColor);

        label.ResetInteractionState();
        Assert.False(label.Hovered);
    }

    [Fact]
    public void ADisabledLabelShowsTheDisabledTextBorderAndPart()
    {
        var label = new BorderedLabel(ButtonTier.Normal);

        label.SetEnabled(false);
        label.ApplyForegroundRole();

        Assert.Equal(ThemeRoles.ButtonDisabled, label.StateRole);
        Assert.Equal(DialogPalette.ButtonIdleFill, label.DrawnBackgroundColor);
        Assert.Equal(DialogPalette.ForRole(ThemeRoles.Divider), label.DrawnBorderColor);
        Assert.Equal(DialogPalette.ForRole(ThemeRoles.TextDisabled), label.DrawnForegroundColor);
    }
}
