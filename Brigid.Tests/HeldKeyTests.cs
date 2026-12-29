#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.LobbyLogin;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework.Input;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The keys of the lobby through the dispatcher (BRIG-245): a key that is down when a panel opens does nothing in it
///     until the player releases it, and a mouse press hides the focus of the menu in the order of the events.
/// </summary>
[Collection("UITextBoxFocus")]
public sealed class HeldKeyTests : IDisposable
{
    private readonly InputDispatcher Dispatcher;
    private readonly KeyRoot Root = new() { Width = 640, Height = 480 };

    public HeldKeyTests()
    {
        FontEngine.Initialize(0);
        Dispatcher = new InputDispatcher();
    }

    public void Dispose()
    {
        Root.Dispose();
        Dispatcher.Dispose();
    }

    private static BufferedInputEvent Down(Keys key, bool repeat = false)
        => BufferedInputEvent.ForKeyDown(key, KeyModifiers.None, key) with { IsRepeat = repeat };

    private static BufferedInputEvent Up(Keys key) => BufferedInputEvent.ForKeyUp(key, KeyModifiers.None, key);

    private static BufferedInputEvent Press()
        => BufferedInputEvent.ForMouseButton(MouseButton.Left, true, 5, 5, KeyModifiers.None);

    private void Frame(params BufferedInputEvent[] events) => Dispatcher.DispatchEvents(Root, events, 0);

    [Theory]
    [InlineData(Keys.Tab)]
    [InlineData(Keys.Left)]
    [InlineData(Keys.Right)]
    public void AKeyThatWasDownWhenTheGreetingOpened_MovesNothingUntilItsRelease(Keys key)
    {
        var greeting = new ServerGreetingControl();
        Root.AddChild(greeting);
        Frame(Down(key));
        greeting.Show("Welcome");

        Frame(Down(key, repeat: true));
        Assert.True(greeting.OkButton.HasKeyFocus);

        Frame(Up(key), Down(key));
        Assert.True(greeting.CancelButton.HasKeyFocus);

        //a key that went down in the greeting repeats there
        Frame(Down(key, repeat: true));
        Assert.True(greeting.OkButton.HasKeyFocus);
    }

    [Theory]
    [InlineData(Keys.Enter)]
    [InlineData(Keys.Space)]
    [InlineData(Keys.Right)]
    public void AKeyHeldFromTheStoryButton_TurnsNoPage(Keys key)
    {
        const string PAGES = """{ "pages": [{ "kind": "text", "text": "a" }, { "kind": "text", "text": "b" }, { "kind": "text", "text": "c" }] }""";
        var view = new StoryView();
        Root.AddChild(view);
        Frame(Down(key));
        view.Show(StoryScript.Parse(PAGES, message => Assert.Fail(message)));

        Frame(Down(key, repeat: true));
        Assert.Equal(0, view.PageIndex);

        //a key that the player pressed here and holds turns them
        Frame(Up(key), Down(key));
        Frame(Down(key, repeat: true));
        Assert.Equal(2, view.PageIndex);
    }

    [Fact]
    public void AKeyHeldWhileStoryClosesAndOpensAgain_TurnsNoPage()
    {
        const string PAGES = """{ "pages": [{ "kind": "text", "text": "a" }, { "kind": "text", "text": "b" }, { "kind": "text", "text": "c" }] }""";
        var script = StoryScript.Parse(PAGES, message => Assert.Fail(message));
        var view = new StoryView();
        Root.AddChild(view);
        view.Show(script);
        Frame(Down(Keys.Space));

        view.Hide();
        view.Show(script);
        Frame(Down(Keys.Space, repeat: true));

        Assert.Equal(0, view.PageIndex);
    }

    //the parent of a focused text box gets the keys that the box lets through, but not a held one
    [Fact]
    public void AHeldKeyInAFocusedField_DoesNotReachTheModal()
    {
        var modal = new KeyCounter { Width = 200, Height = 100, UsesControlStack = true, IsModal = true };
        var field = new UITextBox { Name = "field", Width = 100, Height = 14 };
        modal.AddChild(field);
        Root.AddChild(modal);
        Frame(Down(Keys.Enter));
        Dispatcher.PushControl(modal);
        field.IsFocused = true;

        Frame(Down(Keys.Enter, repeat: true));
        Assert.Equal(0, modal.Keys);

        Frame(Up(Keys.Enter), Down(Keys.Enter));
        Assert.Equal(1, modal.Keys);
    }

    //Space is the assail key, and a group invite can come while the player holds it
    [Theory]
    [InlineData(Keys.Space)]
    [InlineData(Keys.Enter)]
    [InlineData(Keys.Escape)]
    public void AKeyHeldInTheWorld_DoesNotAnswerAPopup(Keys key)
    {
        var popup = new OkPopupMessageControl("Group Invite", showCancel: true);
        var answers = 0;
        popup.OnOk += () => answers++;
        popup.OnCancel += () => answers++;
        Root.AddChild(popup);
        Frame(Down(key));
        popup.Show("Join the group?");

        Frame(Down(key, repeat: true));
        Assert.Equal(0, answers);

        Frame(Up(key), Down(key));
        Assert.Equal(1, answers);
    }

    //in the world, the panel under a popup that closes gets the explicit focus
    [Fact]
    public void AHeldEscape_ClosesOnlyThePopupOnTop()
    {
        var lower = new OkPopupMessageControl("Lower", showCancel: true);
        var upper = new OkPopupMessageControl("Upper", showCancel: true);
        lower.OnCancel += lower.Hide;

        upper.OnCancel += () =>
        {
            upper.Hide();
            Dispatcher.SetExplicitFocus(lower);
        };

        Root.AddChild(lower);
        Root.AddChild(upper);
        lower.Show("a");
        upper.Show("b");

        Frame(Down(Keys.Escape));
        Frame(Down(Keys.Escape, repeat: true));
        Assert.False(upper.Visible);
        Assert.True(lower.Visible);

        Frame(Up(Keys.Escape), Down(Keys.Escape));
        Assert.False(lower.Visible);
    }

    [Fact]
    public void AHeldTab_DoesNotMoveTheFieldOfAFormThatOpens()
    {
        var form = new UIPanel { Width = 200, Height = 100, UsesControlStack = true };
        var first = new UITextBox { Name = "first", Width = 100, Height = 14, IsTabStop = true };
        var second = new UITextBox { Name = "second", Y = 20, Width = 100, Height = 14, IsTabStop = true };
        form.AddChild(first);
        form.AddChild(second);
        Root.AddChild(form);
        Frame(Down(Keys.Tab));
        Dispatcher.PushControl(form);
        first.IsFocused = true;

        Frame(Down(Keys.Tab, repeat: true));
        Assert.True(first.IsFocused);

        Frame(Up(Keys.Tab), Down(Keys.Tab));
        Assert.True(second.IsFocused);
    }

    //the Enter came first, so it presses the focused button; the later one does not
    [Fact]
    public void AMousePress_HidesTheFocusForTheKeysAfterIt()
    {
        var menu = NewMenu();
        var clicks = 0;
        menu.CreateButton.Clicked += () => clicks++;
        Frame(Down(Keys.Down));

        Frame(Down(Keys.Enter), Press());
        Assert.Equal(1, clicks);
        Assert.False(menu.CreateButton.HasKeyFocus);

        Frame(Up(Keys.Enter), Down(Keys.Enter));
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void APanelOnTheControlStack_TakesTheKeysOfTheMenu()
    {
        var menu = NewMenu();
        var form = new UIPanel();
        Dispatcher.PushControl(form);

        Assert.False(menu.TakeKey(new KeyDownEvent { Key = Keys.Down }));

        Dispatcher.RemoveControl(form);
        Assert.True(menu.TakeKey(new KeyDownEvent { Key = Keys.Down }));
    }

    private MainMenuControl NewMenu()
    {
        var menu = new MainMenuControl();
        menu.EnableButtons();
        Root.AddChild(menu);
        Root.Menu = menu;

        return menu;
    }

    private sealed class KeyCounter : UIPanel
    {
        public int Keys { get; private set; }

        public override void OnKeyDown(KeyDownEvent e)
        {
            Keys++;
            e.Handled = true;
        }
    }

    //the root of the lobby gives the keys to the menu
    private sealed class KeyRoot : UIPanel
    {
        public MainMenuControl? Menu { get; set; }

        public override void OnKeyDown(KeyDownEvent e) => e.Handled = Menu?.TakeKey(e) == true;
    }
}
