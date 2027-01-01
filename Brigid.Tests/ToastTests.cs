#region
using Brigid.Collections;
using Brigid.Controls.Components;
using Brigid.Controls.World.Hud;
using Brigid.Controls.World.Hud.Main;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Screens;
using Brigid.Systems;
using Brigid.ViewModel;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-162: the toasts. A new toast rises at the bottom of the stack, at most three show and the rest wait in their
///     order, a toast shows for its time after its rise and then falls, and the time of the toast under the pointer does
///     not run.
/// </summary>
public sealed class ToastQueueTests
{
    private static Toast Named(string text) => new(text);

    private static string[] Texts(ToastQueue queue) => queue.Shown.Select(shown => shown.Toast.Text).ToArray();

    //a toast that waited does not show when the player turned toasts off while it waited: it goes to Refused
    [Fact]
    public void AWaitingToastThatIsNoLongerAdmittedGoesToRefused()
    {
        var shows = true;
        var refused = new List<string>();
        var queue = new ToastQueue { Admits = _ => shows };
        queue.Refused += toast => refused.Add(toast.Text);

        foreach (var text in new[] { "one", "two", "three", "four", "five" })
            queue.Add(Named(text));

        shows = false;

        foreach (var shown in queue.Shown.ToList())
            queue.Close(shown);

        queue.Advance(ToastQueue.MOTION_MS);

        Assert.Equal(["four", "five"], refused);
        Assert.Equal(0, queue.WaitingCount);
        Assert.Empty(queue.Shown);
    }

    [Fact]
    public void CloseAllTakesOnlyTheToastsOfItsSource()
    {
        var queue = new ToastQueue();

        foreach (var (text, source) in new[] { ("one", "a"), ("two", "b"), ("three", "a"), ("four", "a"), ("five", "b"), ("six", "a") })
            queue.Add(new Toast(text, source));

        queue.CloseAll("a");
        Assert.Equal(1, queue.WaitingCount);

        queue.Advance(ToastQueue.MOTION_MS);

        Assert.Equal(["five", "two"], Texts(queue));
    }

    [Fact]
    public void ANewToastRisesAtTheBottom_AndTheOthersMoveUpOnePlace()
    {
        var queue = new ToastQueue();
        queue.Add(Named("first"));

        var first = queue.Shown[0];
        Assert.Equal(ToastPhase.Rising, first.Phase);
        Assert.Equal(1f, first.Drop);

        queue.Advance(ToastQueue.MOTION_MS / 2.0);
        Assert.Equal(0.5f, first.Drop, 3);

        queue.Advance(ToastQueue.MOTION_MS);
        Assert.Equal(ToastPhase.Showing, first.Phase);
        Assert.Equal(0f, first.Drop);

        queue.Add(Named("second"));

        Assert.Equal(["second", "first"], Texts(queue));

        queue.Advance(ToastQueue.MOTION_MS);

        Assert.Equal(1f, first.Place);
        Assert.Equal(0f, queue.Shown[0].Place);
    }

    [Fact]
    public void AtMostThreeShow_AndTheRestWaitInTheirOrder()
    {
        var queue = new ToastQueue();

        foreach (var text in new[] { "1", "2", "3", "4", "5" })
            queue.Add(Named(text));

        Assert.Equal(["3", "2", "1"], Texts(queue));
        Assert.Equal(2, queue.WaitingCount);

        //the bottom toast closes: when it has fallen, the first toast that waits shows
        queue.Close(queue.Shown[0]);
        queue.Advance(ToastQueue.MOTION_MS);

        Assert.Equal(["4", "2", "1"], Texts(queue));
        Assert.Equal(1, queue.WaitingCount);
    }

    [Fact]
    public void AToastShowsForItsTimeAfterItsRise_ThenFallsAndGoes()
    {
        var queue = new ToastQueue();
        queue.Add(Named("only"));
        var shown = queue.Shown[0];
        queue.Advance(ToastQueue.MOTION_MS);

        queue.Advance(ToastQueue.SHOW_MS - 1);
        Assert.Equal(ToastPhase.Showing, shown.Phase);

        queue.Advance(1);
        Assert.Equal(ToastPhase.Falling, shown.Phase);

        queue.Advance(ToastQueue.MOTION_MS / 2.0);
        Assert.Equal(0.5f, shown.Drop, 3);
        Assert.Single(queue.Shown);

        queue.Advance(ToastQueue.MOTION_MS / 2.0);
        Assert.Empty(queue.Shown);
    }

    [Fact]
    public void TheTimeOfTheToastUnderThePointerDoesNotRun()
    {
        var queue = new ToastQueue();
        queue.Add(Named("held"));
        var shown = queue.Shown[0];
        queue.Advance(ToastQueue.MOTION_MS);

        queue.Advance(ToastQueue.SHOW_MS * 2, shown);
        Assert.Equal(ToastPhase.Showing, shown.Phase);

        queue.Advance(ToastQueue.SHOW_MS);
        Assert.Equal(ToastPhase.Falling, shown.Phase);
    }

    [Fact]
    public void AToastThatClosesDuringItsRiseFallsFromWhereItIs()
    {
        var queue = new ToastQueue();
        queue.Add(Named("quick"));
        var shown = queue.Shown[0];
        queue.Advance(ToastQueue.MOTION_MS * 0.75);

        queue.Close(shown);

        Assert.Equal(ToastPhase.Falling, shown.Phase);
        Assert.Equal(0.25f, shown.Drop, 3);

        queue.Advance(ToastQueue.MOTION_MS * 0.75);
        Assert.Empty(queue.Shown);
    }

    [Fact]
    public void WhenALowerToastGoes_TheToastsAboveItMoveDown()
    {
        var queue = new ToastQueue();
        queue.Add(Named("top"));
        queue.Add(Named("bottom"));
        queue.Advance(ToastQueue.MOTION_MS);
        var top = queue.Shown[1];
        Assert.Equal(1f, top.Place);

        //the lower toast falls, and the toast above it moves down with it to its new place
        queue.Close(queue.Shown[0]);
        queue.Advance(ToastQueue.MOTION_MS / 2.0);

        Assert.Equal(2, queue.Shown.Count);
        Assert.Equal(0.5f, top.Place, 3);

        queue.Advance(ToastQueue.MOTION_MS / 2.0);

        Assert.Same(top, Assert.Single(queue.Shown));
        Assert.Equal(0f, top.Place);
    }

    //the toasts of a hud that hides go to the System tab: the open ones, oldest first, and not one that already closed
    [Fact]
    public void TakeAllGivesTheOpenToastsOldestFirst_AndRemovesThem()
    {
        var queue = new ToastQueue();

        foreach (var text in new[] { "1", "2", "3", "4", "5" })
            queue.Add(Named(text));

        queue.Close(queue.Shown[1]);

        Assert.Equal(["1", "3", "4", "5"], queue.TakeAll().Select(toast => toast.Text));
        Assert.Empty(queue.Shown);
        Assert.Equal(0, queue.WaitingCount);
    }

    [Fact]
    public void AClearRemovesTheToastsThatShowAndWait()
    {
        var queue = new ToastQueue();

        for (var i = 0; i < 5; i++)
            queue.Add(Named(i.ToString()));

        queue.Clear();
        queue.Advance(ToastQueue.MOTION_MS);

        Assert.Empty(queue.Shown);
        Assert.Equal(0, queue.WaitingCount);
    }
}

/// <summary>BRIG-162: the stack of toasts on the new HUD, its place, its clip, its mouse and its lines.</summary>
[Collection("FontEngine")]
public sealed class ToastStackTests : IDisposable
{
    private readonly List<UIElement> Owned = [];

    public ToastStackTests() => FontEngine.Initialize(0);

    public void Dispose()
    {
        foreach (var element in Owned)
            element.Dispose();
    }

    //the pointer that the stacks read: off the screen until a test puts it on a toast
    private Microsoft.Xna.Framework.Point Pointer = new(-1, -1);

    private ToastStack NewStack()
    {
        var root = new UIPanel { Width = ChaosGame.VIRTUAL_WIDTH, Height = ChaosGame.VIRTUAL_HEIGHT };
        var stack = new ToastStack(pointer: () => Pointer);
        root.AddChild(stack);
        Owned.Add(root);

        return stack;
    }

    //the control of the toast at place index of the stack, 0 at the bottom
    private static ToastControl At(ToastStack stack, int index) => stack.ControlOf(stack.Queue.Shown[index])!;

    private static UIPanel RootOf(UIElement element)
    {
        var root = element;

        while (root.Parent is not null)
            root = root.Parent;

        return (UIPanel)root;
    }

    [Fact]
    public void TheStackEndsAtTheBottomOfTheWorld_AndTheBottomToastRestsAtThePlaceOfTheToast()
    {
        var stack = NewStack();

        Assert.Equal(MainHudLayout.World.Bottom, stack.ScreenY + stack.Height);

        stack.Add(new Toast("rest"));
        stack.Advance(ToastQueue.MOTION_MS);

        var toast = At(stack, 0);
        Assert.Equal(MainHudLayout.Toast, new Microsoft.Xna.Framework.Rectangle(toast.ScreenX, toast.ScreenY, toast.Width, toast.Height));
    }

    //a toast rises from under the top edge of the bottom area: at the start it is under the stack, which clips it
    [Fact]
    public void ARisingToastStartsUnderTheStack_SoItCoversNoPartOfTheBottomArea()
    {
        var stack = NewStack();
        stack.Add(new Toast("rise"));

        var toast = At(stack, 0);
        Assert.True(toast.Y >= stack.Height);

        stack.Advance(ToastQueue.MOTION_MS / 2.0);
        Assert.True(toast.Y < stack.Height);
        Assert.True(toast.Y + toast.Height > stack.Height);

        UiClips.Lay(RootOf(stack));
        Assert.False(toast.ContainsPoint(toast.ScreenX + 4, MainHudLayout.World.Bottom + 1));
    }

    [Fact]
    public void TheToastsStackUpward_AndOnlyAToastTakesTheMouse()
    {
        var stack = NewStack();
        stack.Add(new Toast("older"));
        stack.Add(new Toast("newer"));
        stack.Advance(ToastQueue.MOTION_MS);

        Assert.Equal(At(stack, 0).Y - MainHudLayout.TOAST_PITCH, At(stack, 1).Y);

        //the lower toast draws over the toast above it, so a toast that falls goes behind it
        Assert.True(At(stack, 0).ZIndex > At(stack, 1).ZIndex);

        var root = RootOf(stack);
        UiClips.Lay(root);

        Assert.Same(At(stack, 0), InputDispatcher.HitTest(root, At(stack, 0).ScreenX + 4, At(stack, 0).ScreenY + 4));

        //the place of the third toast is empty: the world under it takes the mouse
        Assert.Same(root, InputDispatcher.HitTest(root, stack.ScreenX + 4, stack.ScreenY + 4) ?? root);
        Assert.True(stack.IsPassThrough);
        Assert.Equal(2, stack.Controls.Count(control => control.Visible));
    }

    [Fact]
    public void AClickOpensTheSourceAndClosesTheToast_ARightClickOnlyClosesIt()
    {
        var stack = NewStack();
        var opened = 0;
        stack.Add(new Toast("open me", Open: () => opened++));
        stack.Add(new Toast("close me", Open: () => opened += 10));
        stack.Advance(ToastQueue.MOTION_MS);

        var bottom = At(stack, 0);
        bottom.Press(MouseButton.Right);

        Assert.Equal(0, opened);
        Assert.Equal(ToastPhase.Falling, stack.Queue.Shown[0].Phase);

        //a click on a falling toast does nothing
        bottom.Press(MouseButton.Left);
        Assert.Equal(0, opened);

        At(stack, 1).Press(MouseButton.Left);

        Assert.Equal(1, opened);
        Assert.Equal(ToastPhase.Falling, stack.Queue.Shown[1].Phase);
    }

    //a new toast or a toast that goes moves no other toast to another control, so a press acts on the toast it started on
    [Fact]
    public void ToastsKeepTheirControls_SoAPressActsOnTheToastItStartedOn()
    {
        var stack = NewStack();
        var opened = new List<string>();
        stack.Add(new Toast("first", Open: () => opened.Add("first")));
        stack.Advance(ToastQueue.MOTION_MS);
        var first = At(stack, 0);

        first.OnMouseDown(new MouseDownEvent { Button = MouseButton.Left });
        stack.Add(new Toast("second", Open: () => opened.Add("second")));
        stack.Advance(ToastQueue.MOTION_MS);
        first.OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.Same(first, At(stack, 1));
        Assert.Equal(["first"], opened);
    }

    //a press on a toast that goes, released on the next toast in that control, does nothing
    [Fact]
    public void APressOnAToastThatGoesDoesNotActOnTheNextToastInItsControl()
    {
        var stack = NewStack();
        var opened = new List<string>();
        stack.Add(new Toast("gone", Open: () => opened.Add("gone")));
        stack.Advance(ToastQueue.MOTION_MS);
        var control = At(stack, 0);

        control.OnMouseDown(new MouseDownEvent { Button = MouseButton.Left });
        stack.Queue.Close(stack.Queue.Shown[0]);
        stack.Advance(ToastQueue.MOTION_MS);
        stack.Add(new Toast("next", Open: () => opened.Add("next")));
        control.OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.Same(control, At(stack, 0));
        Assert.Empty(opened);
    }

    //puts the pointer on the middle of the place of the bottom toast at rest, and lays the clips that the stack reads
    private void PointAtTheBottomToast(ToastStack stack)
    {
        Pointer = MainHudLayout.Toast.Center;
        UiClips.Lay(RootOf(stack));
    }

    [Fact]
    public void TheTimeOfTheToastUnderThePointerDoesNotRun()
    {
        var stack = NewStack();
        stack.Add(new Toast("held"));
        stack.Advance(ToastQueue.MOTION_MS);

        PointAtTheBottomToast(stack);
        stack.Advance(ToastQueue.SHOW_MS * 2);

        Assert.Equal(ToastPhase.Showing, stack.Queue.Shown[0].Phase);

        Pointer = new(-1, -1);
        stack.Advance(ToastQueue.SHOW_MS);

        Assert.Equal(ToastPhase.Falling, stack.Queue.Shown[0].Phase);
    }

    //while a toast falls into the toast under it, the pointer holds the toast on top, the lower one, whatever the order of
    //the controls
    [Fact]
    public void ThePointerHoldsTheTopToastWhereTwoToastsOverlap()
    {
        var stack = NewStack();
        stack.Add(new Toast("falls"));
        stack.Advance(ToastQueue.MOTION_MS);
        stack.Add(new Toast("held"));
        stack.Advance(ToastQueue.MOTION_MS);

        var falling = stack.Queue.Shown[1];
        var bottom = stack.Queue.Shown[0];
        Assert.Same(stack.Controls[0], stack.ControlOf(falling));

        stack.Queue.Close(falling);
        stack.Advance(ToastQueue.MOTION_MS * 0.9);
        PointAtTheBottomToast(stack);
        Assert.True(stack.ControlOf(falling)!.ContainsPoint(Pointer.X, Pointer.Y));

        var remaining = bottom.RemainingMs;
        stack.Advance(10);

        Assert.Equal(remaining, bottom.RemainingMs);
    }

    //a toast that shows next in a control under a still pointer gets no new enter from the dispatcher; it is held all the same
    [Fact]
    public void TheNextToastUnderAStillPointerIsHeld()
    {
        var stack = NewStack();
        stack.Add(new Toast("gone"));
        stack.Advance(ToastQueue.MOTION_MS);
        PointAtTheBottomToast(stack);

        At(stack, 0).Press(MouseButton.Right);
        stack.Advance(ToastQueue.MOTION_MS);
        stack.Add(new Toast("next"));
        stack.Advance(ToastQueue.MOTION_MS);
        UiClips.Lay(RootOf(stack));

        stack.Advance(ToastQueue.SHOW_MS * 2);
        Assert.Equal(ToastPhase.Showing, stack.Queue.Shown[0].Phase);
    }

    [Fact]
    public void AShortTextIsOneLine_ALongTextIsTwoLinesThatEndInAnEllipsis()
    {
        var stack = NewStack();
        stack.Add(new Toast("Short"));
        stack.Advance(0);

        Assert.Equal(["Short"], At(stack, 0).LineTexts);

        stack.Add(new Toast(string.Join(" ", Enumerable.Repeat("word", 60))));
        stack.Advance(0);

        var lines = At(stack, 0).LineTexts.ToArray();
        Assert.Equal(2, lines.Length);
        Assert.EndsWith("…", lines[1]);
        Assert.DoesNotContain("…", lines[0]);
    }

    [Fact]
    public void TheIconTakesTheIconPlaceAtTheLeft_AndTheTextIsBesideIt()
    {
        var stack = NewStack();
        stack.Add(new Toast("icon", IconRole: ThemeRoles.StatusAwake));
        stack.Advance(ToastQueue.MOTION_MS);

        var toast = At(stack, 0);
        Assert.Equal(ThemeRoles.StatusAwake, toast.Icon.Role);
        Assert.Equal(MainHudLayout.ToastIcon, new Microsoft.Xna.Framework.Rectangle(toast.Icon.X, toast.Icon.Y, toast.Icon.Width, toast.Icon.Height));
        Assert.True(MainHudLayout.ToastText.X >= MainHudLayout.ToastIcon.Right);
        Assert.True(MainHudLayout.ToastText.Right <= MainHudLayout.Toast.Width);
    }

    //the toasts are above the panels and under the tooltip, and the toast is no longer an empty place
    [Fact]
    public void OnTheHudTheToastsAreAboveThePanelsAndUnderTheTooltip()
    {
        var hud = new MainHudControl(chat: new Chat());
        Owned.Add(hud);

        var children = hud.ChatBox.Parent!.Children.ToList();
        var toasts = children.IndexOf(hud.Toasts);

        Assert.True(toasts > children.FindLastIndex(child => child is HudPanel));
        AssertTheTooltipIsLast(hud);
        Assert.DoesNotContain(children, child => child.Name == "toast");
    }

    //a floating window (the movable inventory, BRIG-186) comes after the HUD is made, and a toast still draws over it and
    //takes the mouse first
    [Fact]
    public void TheToastsAreAboveAFloatingWindow()
    {
        var hud = new MainHudControl(chat: new Chat());
        Owned.Add(hud);

        var window = new HudFloatingWindow("floating", "Floating", new Microsoft.Xna.Framework.Point(100, 60), docks: false, titleClear: 20);
        hud.AddFloatingWindow(window);
        ((UIPanel)hud.ChatBox.Parent!).EnsureChildOrder();

        var children = hud.ChatBox.Parent!.Children.ToList();
        var toasts = children.IndexOf(hud.Toasts);

        Assert.True(toasts > children.IndexOf(window));
        AssertTheTooltipIsLast(hud);
    }

    //the parts of the layouts, the toasts too, are under the tooltip of the HUD
    private static void AssertTheTooltipIsLast(MainHudControl hud)
    {
        hud.EnsureChildOrder();
        Assert.IsType<HudTooltip>(hud.Children[^1]);
    }
}

/// <summary>BRIG-162: the toast settings, and where a toast that does not show goes.</summary>
[Collection("SettingsFiles")]
public sealed class ToastSettingsTests : IDisposable
{
    private readonly string Root = Path.Combine(Path.GetTempPath(), "brigid-toast-cfg-" + Guid.NewGuid().ToString("N"));
    private readonly bool SavedShow = ClientSettings.ShowToasts;
    private readonly IReadOnlySet<string> SavedOff = ClientSettings.ToastSourcesOff;

    public ToastSettingsTests() => Directory.CreateDirectory(Root);

    public void Dispose()
    {
        ClientSettings.ShowToasts = SavedShow;
        ClientSettings.ToastSourcesOff = SavedOff;
        Directory.Delete(Root, true);
    }

    [Fact]
    public void AToastShowsWhenToastsAreOnAndItsSourceIsNotOff()
    {
        ClientSettings.ShowToasts = true;
        ClientSettings.ToastSourcesOff = new HashSet<string> { "help" };

        Assert.True(ClientSettings.ShowsToast(null));
        Assert.True(ClientSettings.ShowsToast("mail"));
        Assert.False(ClientSettings.ShowsToast("help"));

        ClientSettings.ShowToasts = false;

        Assert.False(ClientSettings.ShowsToast(null));
        Assert.False(ClientSettings.ShowsToast("mail"));
    }

    [Fact]
    public void TheSettingsComeBackFromTheFile()
    {
        var path = Path.Combine(Root, "brigid.cfg");
        ClientSettings.ShowToasts = false;
        ClientSettings.ToastSourcesOff = new HashSet<string> { "help", "mail" };
        ClientSettings.Save(path);

        ClientSettings.ShowToasts = true;
        ClientSettings.ToastSourcesOff = new HashSet<string> { "other" };
        ClientSettings.Load(path);

        Assert.False(ClientSettings.ShowToasts);
        Assert.Equal(new HashSet<string> { "help", "mail" }, ClientSettings.ToastSourcesOff);
    }

    //a file from before the toasts has no toast keys: no source is off, and the switch keeps its default (on)
    [Fact]
    public void AFileWithNoToastKeysTurnsNoSourceOff()
    {
        var path = Path.Combine(Root, "brigid.cfg");
        File.WriteAllLines(path, ["Version: 9728", "Speed: 100"]);
        ClientSettings.ToastSourcesOff = new HashSet<string> { "stale" };

        ClientSettings.Load(path);

        Assert.Empty(ClientSettings.ToastSourcesOff);
    }
}

/// <summary>A press and a release on a toast, as the dispatcher sends them.</summary>
internal static class ToastPress
{
    public static void Press(this ToastControl toast, MouseButton button)
    {
        toast.OnMouseDown(new MouseDownEvent { Button = button });
        toast.OnClick(new ClickEvent { Button = button });
    }
}

/// <summary>
///     A toast shows two lines, so a save notice gives its full text to the System chat tab, and its toast carries
///     <c>InChat</c>. A toast that goes to that tab in place of a toast (a retail layout, a HUD change, a toast that toasts
///     no longer admit) then adds no second line.
/// </summary>
[Collection("WorldState")]
public sealed class ToastToChatTests : IDisposable
{
    public ToastToChatTests() => WorldState.Chat.Clear();

    public void Dispose() => WorldState.Chat.Clear();

    [Fact]
    public void AToastGoesToTheSystemTabOnce()
    {
        WorldScreen.ToastToChat(new Toast("one"));
        WorldScreen.ToastToChat(new Toast("two", InChat: true));

        var entry = Assert.Single(WorldState.Chat.Entries);
        Assert.Equal("one", entry.Text);
        Assert.Equal(ChatChannel.System, entry.Channel);
    }

    //the save notice: one System line with the full text, and a toast that carries InChat and opens that line
    [Fact]
    public void ANoticeGivesOneLineAndAToastThatOpensIt()
    {
        var shown = new List<long>();

        var toast = WorldScreen.NoticeToast("Brigid did not save your macros", shown.Add);

        Assert.Equal("Brigid did not save your macros", Assert.Single(WorldState.Chat.Entries).Text);
        Assert.True(toast.InChat);
        toast.Open!();
        Assert.Equal([WorldState.Chat.FirstSequence], shown);

        WorldScreen.ToastToChat(toast);
        Assert.Single(WorldState.Chat.Entries);
    }
}
