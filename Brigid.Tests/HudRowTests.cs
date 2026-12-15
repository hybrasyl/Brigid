using Brigid.Controls.Components;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Definitions;
using Brigid.Rendering;
using Xunit;

namespace Brigid.Tests;

// BRIG-155: the base of the rows of the new HUD's windows. A row shows its item and hides with none, fills with the hover
// colour under the pointer (not when it is dimmed), with the selected colour while it is selected, and a left click
// raises Clicked with the item.
[Collection("FontEngine")]
public sealed class HudRowTests : IDisposable
{
    private readonly List<UIElement> Owned = [];

    public HudRowTests() => FontEngine.Initialize(0);

    public void Dispose()
    {
        foreach (var owned in Owned)
            owned.Dispose();
    }

    private HudTextRow<string> NewRow()
    {
        var row = new HudTextRow<string>(100, 16);
        Owned.Add(row);

        return row;
    }

    [Fact]
    public void ARowShowsWithAnItemAndHidesWithNone()
    {
        var row = NewRow();
        Assert.False(row.Visible);

        row.Bind("Inbox", "Inbox", selected: false);
        Assert.True(row.Visible);
        Assert.Equal("Inbox", row.Item);

        row.Bind(null, string.Empty, selected: false);
        Assert.False(row.Visible);
        Assert.Null(row.Item);
    }

    [Fact]
    public void ThePointerFillsTheRowWithTheHoverColour()
    {
        var row = NewRow();
        row.Bind("Inbox", "Inbox", selected: false);
        Assert.Null(row.DrawnBackgroundColor);

        row.OnMouseEnter();
        Assert.Equal(DialogPalette.ForRole(ThemeRoles.RowHover), row.DrawnBackgroundColor);

        row.OnMouseLeave();
        Assert.Null(row.DrawnBackgroundColor);

        row.OnMouseEnter();
        row.ResetInteractionState();
        Assert.Null(row.DrawnBackgroundColor);
    }

    [Fact]
    public void ADimmedRowHasNoHoverAndASelectedRowHasTheSelectedColour()
    {
        var row = NewRow();
        row.OnMouseEnter();

        row.Bind("Outbox", "Outbox", selected: false, dimmed: true);
        Assert.Null(row.DrawnBackgroundColor);

        row.Bind("Inbox", "Inbox", selected: true);
        Assert.Equal(DialogPalette.ForRole(ThemeRoles.RowSelected), row.DrawnBackgroundColor);
    }

    [Fact]
    public void ALeftClickRaisesClickedWithTheItem()
    {
        var row = NewRow();
        List<string> clicked = [];
        row.Clicked += clicked.Add;
        row.Bind("Inbox", "Inbox", selected: false);

        row.OnClick(new ClickEvent { Button = MouseButton.Right });
        row.OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.Equal(["Inbox"], clicked);
    }
}
