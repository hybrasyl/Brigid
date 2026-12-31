#region
using Brigid.Collections;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Controls.World.Popups.Dialog;
using Brigid.Data.Models;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Screens;
using Brigid.Systems;
using Chaos.DarkAges.Definitions;
using DALib.Networking.Packets.Server;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-156 E4: the NPC dialogue of the retail layouts. Its parts are at the places of the retail wireframe; it shows
///     each state of an <see cref="NpcDialogue" />; one reply waits at a time; the keys, the wheel and the close events.
/// </summary>
[Collection("FontEngine")]
public sealed class RetailDialogueTests : IDisposable
{
    private readonly NpcDialogue Dialogue = new();
    private readonly RetailDialogueControl Control;
    private readonly InputDispatcher Dispatcher = new(registerAsInstance: false);

    public RetailDialogueTests()
    {
        FontEngine.Initialize(0);
        Control = new RetailDialogueControl(Dialogue, new NpcListIcons(_ => null, _ => null, (_, _) => null));

        //as in the world: a focused field blocks the mouse outside the panel of the stack that holds it
        Dispatcher.PushControl(Control);
    }

    public void Dispose()
    {
        Dispatcher.Dispose();
        Control.Dispose();
    }

    private UIPanel Panel(string name) => Control.FindChild<UIPanel>(name)!;

    private TextButton Button(string panel, string name) => Panel(panel).FindChild<TextButton>(name)!;

    private void Show(NpcDialogPacket packet)
    {
        Dialogue.Show(packet);
        Control.ShowDialogue();
    }

    private void Show(MenuType type, NpcMenu menu)
    {
        Dialogue.Show(NpcDialogueTests.Menu(type, menu));
        Control.ShowDialogue();
    }

    private void ShowOptions(params string[] options)
        => Show(DialogueWindowTests.Dialog(DialogType.DialogMenu, new OptionsDialog { Options = [.. options] }));

    private void ShowText(string text = "Hello.", bool next = true, bool previous = false)
        => Show(DialogueWindowTests.Dialog(DialogType.Normal, next: next, previous: previous, text: text));

    //the pick can go on one layout and time out on the other
    [Fact]
    public void ATimeoutNoticeShowsWhereTheDialogueShows()
    {
        using var window = new DialogueWindowControl(Dialogue);
        var toasts = new List<Toast>();
        var notice = Control.FindChild<UIPanel>("notice")!;

        WorldScreen.ShowTimeoutNotice("No answer.", window, Control, toasts.Add);
        Assert.False(notice.Visible);

        ShowOptions("Buy");
        WorldScreen.ShowTimeoutNotice("No answer.", window, Control, toasts.Add);
        Assert.True(notice.Visible);
        Assert.Empty(toasts);

        Control.Hide();
        window.ShowDialogue();
        WorldScreen.ShowTimeoutNotice("No answer.", window, Control, toasts.Add);
        Assert.False(notice.Visible);
        Assert.Equal("No answer.", Assert.Single(toasts).Text);
    }

    private void ShowPrompt()
        => Show(DialogueWindowTests.Dialog(DialogType.TextEntry, new TextInputDialog { TopCaption = "Name:", InputLength = 20, BottomCaption = "Think." }));

    private void ShowSkills(int count)
        => Show(
            MenuType.ShowSkills,
            new SkillListMenu { PursuitId = 0xFF30, Skills = Enumerable.Range(0, count).Select(i => new NpcMenuCastable(3, 1, 1, $"Skill {i:D2}")).ToList() });

    private void Click(UIElement target) => ClickAt(target.ScreenX + 4, target.ScreenY + 4);

    private void ClickAt(int x, int y) => Dispatcher.ClickAt(Control, x, y, LaysOwnClip);

    private void LayClips() => UiClips.Lay(Control, LaysOwnClip);

    private static bool LaysOwnClip(UIElement element) => element is NpcPortraitView;

    private void Wheel(UIElement target, int delta)
    {
        LayClips();
        Control.OnMouseScroll(new MouseScrollEvent { ScreenX = target.ScreenX + 30, ScreenY = target.ScreenY + 30, Delta = delta });
    }

    private bool Press(Keys key, KeyModifiers modifiers = KeyModifiers.None)
    {
        var e = new KeyDownEvent { Key = key, Modifiers = modifiers };
        Control.OnKeyDown(e);

        return e.Handled;
    }

    private static Rectangle OnScreen(UIElement element) => new(element.ScreenX, element.ScreenY, element.Width, element.Height);

    // the layout

    [Fact]
    public void ThePartsAreAtThePlacesOfTheWireframe()
    {
        Assert.Equal(new Rectangle(0, 372, 640, 108), OnScreen(Panel("frame")));
        Assert.Equal(new Rectangle(20, 382, 388, 16), OnScreen(Panel("frame").FindChild<UILabel>("name")!));
        Assert.Equal(new Rectangle(26, 400, 580, 48), OnScreen(Panel("frame").FindChild<UILabel>("text")!));
        Assert.Equal(new Rectangle(606, 400, 11, 12), OnScreen(Panel("frame").FindChild<ArrowButton>("scroll_up")!));
        Assert.Equal(new Rectangle(606, 437, 11, 12), OnScreen(Panel("frame").FindChild<ArrowButton>("scroll_down")!));
        Assert.Equal(new Rectangle(20, 452, 61, 18), OnScreen(Button("frame", "previous")));
        Assert.Equal(new Rectangle(84, 452, 61, 18), OnScreen(Button("frame", "next")));
        Assert.Equal(new Rectangle(495, 452, 61, 18), OnScreen(Button("frame", "top")));
        Assert.Equal(new Rectangle(559, 452, 61, 18), OnScreen(Button("frame", "close")));
        Assert.Equal(new Rectangle(0, 254, 132, 118), OnScreen(Panel("portrait_box")));
        Assert.Equal(new Rectangle(214, 178, 426, 194), OnScreen(Panel("list")));
        Assert.Equal(new Rectangle(559, 349, 61, 18), OnScreen(Button("list", "ok")));
        Assert.Equal(new Rectangle(214, 270, 426, 102), OnScreen(Panel("entry")));
        Assert.Equal(new Rectangle(559, 349, 61, 18), OnScreen(Button("entry", "ok")));
    }

    [Fact]
    public void ThePartsOfAPanelDoNotOverlap()
    {
        UiAssert.NoOverlap(Panel("frame").Children.Select(child => (child.Name, OnScreen(child))));
        UiAssert.NoOverlap(Panel("list").Children.Select(child => (child.Name, OnScreen(child))));

        ShowPrompt();
        UiAssert.NoOverlap(Panel("entry").Children.Where(child => child.Visible).Select(child => (child.Name, OnScreen(child))));

        Show(DialogueWindowTests.Dialog(DialogType.Protected));
        UiAssert.NoOverlap(Panel("entry").Children.Where(child => child.Visible).Select(child => (child.Name, OnScreen(child))));
        Assert.All(Panel("entry").Children, child => Assert.True(Panel("entry").Bounds.Contains(OnScreen(child)), child.Name));
    }

    //the bank and shop panel has no names yet
    [Fact]
    public void EveryChildHasAUniqueName()
    {
        Assert.Equal(Control.Children.Count, Control.Children.Select(child => child.Name).Distinct().Count());

        foreach (var name in new[] { "frame", "portrait_box", "options", "list", "entry", "notice" })
            UiAssert.NamedTree(Panel(name));
    }

    [Theory]
    [InlineData(100, 200, 0, 172, 100, 200)]
    [InlineData(400, 744, 0, 0, 200, 372)]
    public void AnIllustrationStandsOnTheFrame(int width, int height, int x, int y, int shownWidth, int shownHeight)
        => Assert.Equal(new Rectangle(x, y, shownWidth, shownHeight), RetailDialogueLayout.IllustrationOf(new Point(width, height)));

    [Fact]
    public void AnImageWithNoSizeHasNoPlace() => Assert.Equal(Rectangle.Empty, RetailDialogueLayout.IllustrationOf(Point.Zero));

    // the states

    [Fact]
    public void ATextHasPagesAndCloseAndNoTop()
    {
        ShowText(next: true, previous: false);

        Assert.True(Control.Visible);
        Assert.Equal("Aingeal", Panel("frame").FindChild<UILabel>("name")!.Text);
        Assert.True(Button("frame", "previous").Visible);
        Assert.False(Button("frame", "previous").Enabled);
        Assert.True(Button("frame", "next").Enabled);
        Assert.False(Button("frame", "top").Visible);
        Assert.True(Button("frame", "close").Visible);
        Assert.False(Panel("options").Visible);
        Assert.False(Panel("list").Visible);
        Assert.False(Panel("entry").Visible);
        Assert.False(Panel("bank_shop").Visible);
    }

    [Fact]
    public void AMenuHasTopAndNoPages()
    {
        ShowSkills(1);

        Assert.True(Button("frame", "top").Visible);
        Assert.False(Button("frame", "previous").Visible);
        Assert.False(Button("frame", "next").Visible);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(19)]
    [InlineData(40)]
    public void TheOptionsGrowUpFromTheFrameAndStayOnTheScreen(int count)
    {
        ShowOptions([.. Enumerable.Range(0, count).Select(i => $"Option {i}")]);
        var options = Panel("options");

        Assert.True(options.Visible);
        Assert.Equal(372, options.Y + options.Height);
        Assert.Equal(640, options.X + options.Width);
        Assert.True(options.Y >= 0);
        Assert.Equal(16 + 18 * Math.Min(count, 19), options.Height);
    }

    [Fact]
    public void ALongOptionShowsWhole()
    {
        const string OPTION = "I would like to hear the whole story of the war of the shadows, please.";
        ShowOptions(OPTION, "No");
        var row = Panel("options").Children.Single(child => child.Name == "option_0");

        Assert.True(row.Width >= Math.Min(TextRenderer.MeasureWidth(OPTION) + 8, 600));
    }

    [Fact]
    public void AClickPicksTheOptionUnderThePointer()
    {
        var picks = new List<int>();
        Control.OptionPicked += picks.Add;
        ShowOptions("Yes", "No");

        Click(Panel("options").Children.Single(child => child.Name == "option_1"));

        Assert.Equal([1], picks);
    }

    [Fact]
    public void AClickAfterAScrollPicksTheOptionThatShows()
    {
        var picks = new List<int>();
        Control.OptionPicked += picks.Add;
        ShowOptions([.. Enumerable.Range(0, 25).Select(i => $"Option {i}")]);
        var options = Panel("options");

        Wheel(options, -1);
        Click(options.Children.Single(child => child.Name == "option_0"));

        Assert.Equal([1], picks);
    }

    [Fact]
    public void AListPicksOnADoubleClickOrOk()
    {
        var picks = new List<string>();
        Control.EntryPicked += entry => picks.Add(entry.Name);
        ShowSkills(3);
        var row = Panel("list").Children.Single(child => child.Name == "entry_1");

        Assert.False(Button("list", "ok").Enabled);
        Click(row);
        Assert.Empty(picks);
        Assert.True(Button("list", "ok").Enabled);

        Click(Button("list", "ok"));
        Assert.Equal(["Skill 01"], picks);

        Click(row);
        Click(row);
        Assert.Equal(["Skill 01", "Skill 01"], picks);
    }

    [Fact]
    public void AScrollOfTheListClearsTheSelection()
    {
        var picks = 0;
        Control.EntryPicked += _ => picks++;
        ShowSkills(30);
        var list = Panel("list");
        Click(list.Children.Single(child => child.Name == "entry_0"));
        Assert.True(Button("list", "ok").Enabled);

        Wheel(list, -1);

        Assert.False(Button("list", "ok").Enabled);
        Assert.True(Press(Keys.Enter));
        Assert.Equal(0, picks);
    }

    [Fact]
    public void AScrollBetweenTwoClicksPicksNothing()
    {
        var picks = 0;
        Control.EntryPicked += _ => picks++;
        ShowSkills(30);
        var row = Panel("list").Children.Single(child => child.Name == "entry_0");

        Click(row);
        Wheel(Panel("list"), -1);
        Click(row);

        Assert.Equal(0, picks);
        Assert.True(Button("list", "ok").Enabled);
    }

    [Fact]
    public void ASkillThatThePlayerKnowsTakesNoClick()
    {
        var picks = 0;
        Control.EntryPicked += _ => picks++;
        WorldState.SkillBook.SetSlot(1, 3, "Skill 00");

        try
        {
            ShowSkills(2);
            var row = Panel("list").Children.Single(child => child.Name == "entry_0");
            Click(row);
            Click(row);
        } finally
        {
            WorldState.SkillBook.Clear();
        }

        Assert.Equal(0, picks);
        Assert.False(Button("list", "ok").Enabled);
    }

    //the server named the sword in slot 4: the apple that a swap puts there is not an offer
    [Fact]
    public void AnItemThatMovedIntoASlotOfTheListIsNotOffered()
    {
        WorldState.Inventory.SetSlot(4, 200, DisplayColor.Default, "Sword", false, 1, 0, 0);
        WorldState.Inventory.SetSlot(5, 100, DisplayColor.Default, "Shield", false, 1, 0, 0);

        try
        {
            Show(MenuType.ShowPlayerItems, new PlayerItemListMenu { PursuitId = 0xFF40, Slots = [4, 5] });
            var list = (RetailListPanel)Panel("list");
            Assert.Equal(["Sword", "Shield"], list.EntriesShown.Select(entry => entry.Item));

            WorldState.Inventory.SetSlot(4, 100, DisplayColor.Default, "Apple", false, 1, 0, 0);
            Control.RefreshList();
            Assert.Equal(["Shield"], list.EntriesShown.Select(entry => entry.Item));

            //a new list names what its slots hold now
            Show(MenuType.ShowPlayerItems, new PlayerItemListMenu { PursuitId = 0xFF40, Slots = [4, 5] });
            Assert.Equal(["Apple", "Shield"], list.EntriesShown.Select(entry => entry.Item));
        } finally
        {
            WorldState.Inventory.Clear();
        }
    }

    [Fact]
    public void TopAsksForTheMainMenu()
    {
        var tops = 0;
        Control.TopRequested += () => tops++;
        ShowSkills(1);

        Click(Button("frame", "top"));

        Assert.Equal(1, tops);
    }

    // the shop

    private void ShowShop()
    {
        ((BankShopPanel)Panel("bank_shop")).MetadataSource = _ => new Dictionary<string, ItemMetadataEntry>();

        Show(
            MenuType.ShowItems,
            new ItemListMenu
            {
                PursuitId = 0xFF11,
                Items = [new NpcMenuItem(100, 0, 50, "Apple", string.Empty), new NpcMenuItem(200, 0, 1500, "Sword", string.Empty)]
            });
    }

    [Fact]
    public void TheShopShowsAloneAndEnterClosesItWithNoSelection()
    {
        var closes = 0;
        Control.CloseRequested += () => closes++;
        ShowShop();

        Assert.True(Panel("bank_shop").Visible);
        Assert.False(Panel("frame").Visible);

        Assert.True(Press(Keys.Enter));

        Assert.Equal(1, closes);
        Assert.False(Control.Visible);
    }

    [Theory]
    [InlineData(Keys.Enter)]
    [InlineData(Keys.Space)]
    public void AKeyPicksTheSelectedItemOfTheShop(Keys key)
    {
        var picks = new List<string>();
        Control.ShopItemPicked += picks.Add;
        ShowShop();
        var shop = Panel("bank_shop");

        //the second row of the items
        ClickAt(shop.ScreenX + shop.Width / 2, shop.ScreenY + 20 + 34 + 17);
        Assert.Empty(picks);
        Press(key);

        Assert.Equal(["Sword"], picks);
        Assert.True(Control.Visible);
    }

    [Fact]
    public void APromptSendsItsTextTrimmedAndNothingWhenEmpty()
    {
        var sent = new List<string>();
        Control.TextSubmitted += sent.Add;
        ShowPrompt();
        var field = Assert.Single(Control.AnswerFields);

        Assert.True(field.IsFocused);
        Assert.Equal(20, field.MaxLength);
        Press(Keys.Enter);
        Assert.Empty(sent);

        DialogueWindowTests.TypeIn(field, "  Deoch ");
        Click(Button("entry", "ok"));

        Assert.Equal(["Deoch"], sent);
    }

    [Fact]
    public void AProtectedDialogueSendsTheIdAndThePassword()
    {
        var sent = new List<(string, string)>();
        Control.ProtectedSubmitted += (id, password) => sent.Add((id, password));
        Show(DialogueWindowTests.Dialog(DialogType.Protected));

        Assert.Equal(2, Control.AnswerFields.Count);
        DialogueWindowTests.TypeIn(Control.AnswerFields[0], "me");
        Press(Keys.Enter);
        Assert.Empty(sent);

        DialogueWindowTests.TypeIn(Control.AnswerFields[1], "key");
        Press(Keys.Enter);

        Assert.Equal([("me", "key")], sent);
    }

    [Fact]
    public void TabGoesFromTheIdToThePasswordAndBack()
    {
        Show(DialogueWindowTests.Dialog(DialogType.Protected));
        Assert.True(Control.AnswerFields[0].IsFocused);

        Press(Keys.Tab);
        Assert.True(Control.AnswerFields[1].IsFocused);
        Assert.False(Control.AnswerFields[0].IsFocused);

        Press(Keys.Tab, KeyModifiers.Shift);
        Assert.True(Control.AnswerFields[0].IsFocused);
    }

    // one reply at a time

    [Fact]
    public void AWaitingReplyStopsEachStepButClose()
    {
        var steps = 0;
        var closes = 0;
        Control.NextRequested += () => steps++;
        Control.OptionPicked += _ => steps++;
        Control.CloseRequested += () => closes++;
        ShowOptions("Yes", "No");
        Dialogue.TryBeginReply();
        Control.Update(new GameTime());

        Click(Panel("options").Children.Single(child => child.Name == "option_0"));
        Press(Keys.Enter);

        Assert.Equal(0, steps);
        Assert.False(Button("frame", "next").Enabled);

        Click(Button("frame", "close"));

        Assert.Equal(1, closes);
        Assert.False(Control.Visible);
    }

    // the keys

    [Fact]
    public void EnterGoesToTheNextPageAndThenCloses()
    {
        var steps = new List<string>();
        Control.NextRequested += () => steps.Add("next");
        Control.CloseRequested += () => steps.Add("close");

        ShowText(next: true);
        Press(Keys.Enter);
        ShowText(next: false);
        Press(Keys.Space);

        Assert.Equal(["next", "close"], steps);
        Assert.False(Control.Visible);
    }

    private HudTextRow<NpcChoice>[] OptionRows => [.. Panel("options").Children.OfType<HudTextRow<NpcChoice>>().Where(row => row.Visible)];

    private string FocusedOption => Assert.Single(OptionRows, row => row.IsSelected).TextShown;

    private List<int> ShowMenu(int count)
    {
        ShowOptions([.. Enumerable.Range(1, count).Select(i => $"{i}")]);
        var picks = new List<int>();
        Control.OptionPicked += picks.Add;

        return picks;
    }

    [Theory]
    [InlineData(Keys.Enter)]
    [InlineData(Keys.Space)]
    public void UpAndDownMoveTheOptionThatAKeyPicks(Keys pick)
    {
        var picks = ShowMenu(3);
        Assert.Equal("1", FocusedOption);

        Assert.True(Press(Keys.Down));
        Press(Keys.Down);
        Assert.True(Press(Keys.Up));
        Assert.Equal("2", FocusedOption);
        Assert.Empty(picks);

        Press(pick);

        Assert.Equal([1], picks);
    }

    [Fact]
    public void TheOptionsWrapAtTheEndsAndStayInView()
    {
        const int COUNT = RetailDialogueLayout.OPTIONS_MAX_ROWS + 5;
        ShowMenu(COUNT);

        Press(Keys.Up);
        Assert.Equal($"{COUNT}", FocusedOption);

        Press(Keys.Down);
        Assert.Equal("1", FocusedOption);
        Assert.Equal("1", OptionRows[0].TextShown);

        for (var i = 0; i < RetailDialogueLayout.OPTIONS_MAX_ROWS; i++)
            Press(Keys.Down);

        //the list scrolls by the one row that it needs
        Assert.Equal($"{RetailDialogueLayout.OPTIONS_MAX_ROWS + 1}", FocusedOption);
        Assert.Equal("2", OptionRows[0].TextShown);
    }

    //the player does not walk with the key either
    [Fact]
    public void TheArrowsDoNotMoveWhileAReplyWaits()
    {
        ShowMenu(3);
        Dialogue.TryBeginReply();

        Assert.True(Press(Keys.Down));
        Assert.Equal("1", FocusedOption);
    }

    [Fact]
    public void AnArrowHeldSinceTheMenuBeforeDoesNotMoveThroughTheNext()
    {
        ShowMenu(3);
        Press(Keys.Down);
        ShowMenu(3);
        Assert.Equal("1", FocusedOption);

        var repeat = new KeyDownEvent { Key = Keys.Down, IsRepeat = true };
        Control.OnKeyDown(repeat);
        Assert.True(repeat.Handled);
        Assert.Equal("1", FocusedOption);

        Press(Keys.Down);
        Control.OnKeyDown(new KeyDownEvent { Key = Keys.Down, IsRepeat = true });
        Assert.Equal("3", FocusedOption);
    }

    //Enter after a click whose reply got no answer picks the same option again
    [Fact]
    public void AClickMovesTheKeyFocus()
    {
        var picks = ShowMenu(3);

        Click(OptionRows[2]);

        Assert.Equal([2], picks);
        Assert.Equal("3", FocusedOption);
    }

    [Fact]
    public void TheArrowsGoOnToTheWorldWithNoOptionsOrWithAModifier()
    {
        ShowText();
        Assert.False(Press(Keys.Down));

        ShowMenu(3);
        Assert.False(Press(Keys.Down, KeyModifiers.Shift));
        Assert.Equal("1", FocusedOption);
    }

    //Space is the assail key, and the dialogue can come while the player holds it
    [Theory]
    [InlineData(Keys.Enter)]
    [InlineData(Keys.Space)]
    public void AHeldKeyAnswersNothing(Keys key)
    {
        var answers = new List<string>();
        Control.OptionPicked += _ => answers.Add("option");
        Control.ShopItemPicked += answers.Add;
        Control.NextRequested += () => answers.Add("next");
        Control.CloseRequested += () => answers.Add("close");
        var fromElsewhere = new KeyDownEvent { Key = key, IsRepeat = true, IsHeldFromElsewhere = true };

        ShowText(next: true);
        Control.OnKeyDown(fromElsewhere);
        Assert.True(fromElsewhere.Handled);

        ShowOptions("Yes", "No");
        Control.OnKeyDown(new KeyDownEvent { Key = key, IsRepeat = true });

        //with no selection, Enter closes the shop
        ShowShop();
        Control.OnKeyDown(new KeyDownEvent { Key = key, IsRepeat = true });
        Assert.Empty(answers);

        //a key that was pressed on the text turns its pages while the player holds it
        ShowText(next: true);
        Control.OnKeyDown(new KeyDownEvent { Key = key, IsRepeat = true });
        Assert.Equal(["next"], answers);
    }

    [Fact]
    public void EscapeClosesOnce()
    {
        var closes = 0;
        Control.CloseRequested += () => closes++;
        ShowText();

        Assert.True(Press(Keys.Escape));
        Press(Keys.Escape);

        Assert.Equal(1, closes);
    }

    [Fact]
    public void AltEnterAndTheHudKeysGoOnToTheWorld()
    {
        ShowText();

        Assert.False(Press(Keys.Enter, KeyModifiers.Alt));
        Assert.False(Press(Keys.OemQuestion, KeyModifiers.Shift));
    }

    [Fact]
    public void AHideRaisesNoClose()
    {
        var closes = 0;
        Control.CloseRequested += () => closes++;
        ShowText();

        Control.Hide();

        Assert.False(Control.Visible);
        Assert.Empty(Control.AnswerFields);
        Assert.Equal(0, closes);
    }

    // the text and the notice

    [Fact]
    public void ALongTextScrollsWithTheArrowsAndStartsAgainAtItsTop()
    {
        ShowText(string.Join("\n", Enumerable.Range(0, 12).Select(i => $"Line {i}")));
        var up = Panel("frame").FindChild<ArrowButton>("scroll_up")!;
        var down = Panel("frame").FindChild<ArrowButton>("scroll_down")!;

        Assert.True(down.Visible);
        Assert.False(up.Enabled);

        Click(down);
        Control.Update(new GameTime());
        Assert.True(up.Enabled);

        ShowText("Short.");
        Assert.False(down.Visible);
    }

    [Fact]
    public void AfterAFontChangeTheTextScrollsToItsLastLine()
    {
        var text = string.Join(' ', Enumerable.Repeat("The road to Mileth goes past the old mill.", 40));
        var engine = FontEngine.Instance;
        var ranges = new List<int>();

        try
        {
            for (var face = 0; face < engine.FontCount; face++)
            {
                engine.SetActiveFont((face + 1) % engine.FontCount);
                ShowText(text);
                engine.SetActiveFont(face);
                Control.Update(new GameTime());
                var changed = StepsToTheEnd();

                ShowText(text);
                Assert.Equal(StepsToTheEnd(), changed);
                ranges.Add(changed);
            }
        } finally
        {
            engine.SetActiveFont(0);
        }

        //the faces wrap the text to different counts of lines, else this test shows nothing
        Assert.True(ranges.Distinct().Count() > 1);
    }

    private int StepsToTheEnd()
    {
        var down = Panel("frame").FindChild<ArrowButton>("scroll_down")!;
        var steps = 0;

        for (; down.Enabled && (steps < 200); steps++)
        {
            down.PerformClick();
            Control.Update(new GameTime());
        }

        return steps;
    }

    [Fact]
    public void ANoticeShowsForATime()
    {
        ShowOptions("Withdraw");
        Control.ShowNotice("Your bank is empty.");
        var notice = Panel("notice");

        Assert.True(notice.Visible);
        Assert.False(OnScreen(notice).Intersects(OnScreen(Panel("options"))));

        Control.Update(new GameTime(TimeSpan.Zero, TimeSpan.FromSeconds(4)));
        Assert.True(notice.Visible);
        Control.Update(new GameTime(TimeSpan.Zero, TimeSpan.FromSeconds(2)));
        Assert.False(notice.Visible);
    }

    [Fact]
    public void TheNextStateEndsTheNotice()
    {
        ShowOptions("Withdraw");
        Control.ShowNotice("Your bank is empty.");

        ShowText();

        Assert.False(Panel("notice").Visible);
    }
}
