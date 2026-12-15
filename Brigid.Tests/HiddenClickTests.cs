using Brigid.Controls.Components;
using Brigid.Definitions;
using Xunit;

namespace Brigid.Tests;

// BRIG-217: a press on a row of the server list, then Enter, which picks a server and hides the list, then the release:
// the dispatcher sent the click to the hidden row, and a second server was picked. A captured element that is hidden at
// the release gets no click.
[Collection("UITextBoxFocus")]
public sealed class HiddenClickTests : IDisposable
{
    private readonly InputDispatcher Dispatcher = new(registerAsInstance: false);

    public void Dispose() => Dispatcher.Dispose();

    private sealed class Row : UIPanel
    {
        public int Clicks;

        public Row()
        {
            Width = 50;
            Height = 50;
            UpdateClipRect();
        }

        public override void OnClick(ClickEvent e)
        {
            Clicks++;
            e.Handled = true;
        }
    }

    [Fact]
    public void AClickOnAShownElementGoesThrough()
    {
        var row = new Row();

        Dispatcher.DispatchMouseButton(row, 10, 10, 0, KeyModifiers.None, MouseButton.Left, isPress: true);
        Dispatcher.DispatchMouseButton(row, 10, 10, 0, KeyModifiers.None, MouseButton.Left, isPress: false);

        Assert.Equal(1, row.Clicks);
    }

    [Fact]
    public void AnElementThatWasHiddenWhileTheButtonWasDownGetsNoClick()
    {
        var row = new Row();

        Dispatcher.DispatchMouseButton(row, 10, 10, 0, KeyModifiers.None, MouseButton.Left, isPress: true);
        row.Visible = false;
        Dispatcher.DispatchMouseButton(row, 10, 10, 0, KeyModifiers.None, MouseButton.Left, isPress: false);

        Assert.Equal(0, row.Clicks);
    }
}
