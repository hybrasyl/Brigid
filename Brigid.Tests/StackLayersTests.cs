#region
using Brigid.Controls.Components;
using Brigid.Systems;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-245: a window that opened over a window of a higher layer took the keys and drew under it (a paper of the server
///     over a spell prompt, the result of a trade over the options).
/// </summary>
public sealed class StackLayersTests : IDisposable
{
    private readonly UIPanel Root = new();
    private readonly InputDispatcher Dispatcher = new(registerAsInstance: false);
    private readonly StackLayers Layers = new();
    private readonly UIPanel Options;
    private readonly UIPanel Paper;
    private readonly UIPanel Result;

    public StackLayersTests()
    {
        Options = Add(10);
        Paper = Add(2);
        Result = Add(3);
    }

    public void Dispose()
    {
        Dispatcher.Dispose();
        Root.Dispose();
    }

    private UIPanel Add(int layer)
    {
        var window = new UIPanel { ZIndex = layer, Visible = false };
        Root.AddChild(window);

        return window;
    }

    private void Open(UIPanel window)
    {
        window.Visible = true;
        Dispatcher.PushControl(window);
        Layers.Place(Dispatcher.Stack, Root);
    }

    private void Close(UIPanel window)
    {
        window.Visible = false;
        Dispatcher.RemoveControl(window);
        Layers.Place(Dispatcher.Stack, Root);
    }

    //the windows that show, from the back to the front
    private UIElement[] Drawn()
    {
        Root.EnsureChildOrder();

        return Root.Children.Where(child => child.Visible).ToArray();
    }

    [Fact]
    public void EachWindowShowsOverTheOnesThatOpenedBeforeIt()
    {
        Open(Options);
        Open(Paper);
        Assert.Equal([Options, Paper], Drawn());

        Open(Result);
        Assert.Equal([Options, Paper, Result], Drawn());

        //new content in an open window takes the keys again
        Open(Paper);
        Assert.Equal([Options, Result, Paper], Drawn());
    }

    //the same layer keeps the order of the children, so the window that opened last can be the first child
    [Fact]
    public void AnEarlierChildOfTheSameLayerShowsOverALaterOne()
    {
        var later = Add(10);
        Open(later);
        Open(Options);

        Assert.Equal([later, Options], Drawn());
    }

    [Fact]
    public void AWindowGoesBackToItsOwnLayer()
    {
        Open(Options);
        Open(Paper);
        Open(Result);

        Close(Options);
        Assert.Equal((2, 3), (Paper.ZIndex, Result.ZIndex));

        Open(Options);
        Close(Paper);
        Close(Result);
        Assert.Equal((10, 2, 3), (Options.ZIndex, Paper.ZIndex, Result.ZIndex));
    }

    [Fact]
    public void WindowsInTheOrderOfTheirLayersStay()
    {
        Open(Paper);
        Open(Result);
        Open(Options);

        Assert.Equal((2, 3, 10), (Paper.ZIndex, Result.ZIndex, Options.ZIndex));
    }

    //a menu or an open list in a window has a layer in that window
    [Fact]
    public void APanelInAWindowKeepsItsLayer()
    {
        var list = new UIPanel { ZIndex = 1 };
        Options.AddChild(list);
        Open(Options);
        Open(list);

        Assert.Equal(1, list.ZIndex);
    }
}
