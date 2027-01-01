#region
using Brigid.Collections;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Controls.World.Popups.Dialog;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Systems;
using Chaos.DarkAges.Definitions;
using DALib.Networking.Packets.Server;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-201: the Dialogue window shows each state of an <see cref="NpcDialogue" />: the text with its pages, the
///     options, the prompt and the Protected prompt; one reply waits at a time; the keys; and the close events.
/// </summary>
[Collection("FontEngine")]
public sealed class DialogueWindowTests : IDisposable
{
    //the world of the new HUD
    private static readonly Rectangle World = new(4, 24, 632, 347);

    private readonly NpcDialogue Dialogue = new();
    private readonly DialogueWindowControl Window;

    public DialogueWindowTests()
    {
        FontEngine.Initialize(0);
        Window = new DialogueWindowControl(Dialogue);
        Window.SetViewportBounds(World);
    }

    public void Dispose() => Window.Dispose();

    internal static NpcDialogPacket Dialog(DialogType type, NpcDialog? body = null, bool next = true, bool previous = false, string text = "Hello.")
        => new()
        {
            DialogType = (NpcDialogType)(byte)type,
            ObjectType = 1,
            SourceId = 77,
            PursuitId = 12,
            DialogId = 5,
            HasNextButton = next,
            HasPreviousButton = previous,
            Name = "Aingeal",
            Text = text,
            Body = body ?? new TextDialog()
        };

    private void Show(NpcDialogPacket packet)
    {
        Dialogue.Show(packet);
        Window.ShowDialogue();
    }

    private TextButton Button(string name) => Window.FindChild<TextButton>(name)!;

    [Fact]
    public void EveryChildHasAUniqueName() => UiAssert.NamedTree(Window);

    [Fact]
    public void ATextHasPagesAndClose()
    {
        Show(Dialog(DialogType.Normal, next: true, previous: false));

        Assert.True(Window.Visible);
        Assert.Equal(new Point(312, 339), new Point(Window.Width, Window.Height));
        Assert.Equal("Aingeal", Window.TitleText);
        Assert.Equal(World.X + (World.Width - 312) / 2, Window.X);
        Assert.Equal(new Point(6, 7), new Point(Button("close").X, Button("close").Y));
        Assert.True(Button("previous").Visible);
        Assert.False(Button("previous").Enabled);
        Assert.True(Button("next").Enabled);
        Assert.True(Button("close_dialogue").Visible);
        Assert.False(Button("cancel").Visible);
        Assert.False(Button("ok").Visible);
        Assert.False(Window.FindChild<UIPanel>("options")!.Visible);

        //the text fills the window under the title row
        var text = Window.FindChild<UIPanel>("text")!;
        Assert.Equal(Window.ContentBounds, new Rectangle(text.X, text.Y, text.Width, text.Height));
    }

    [Fact]
    public void AWaitingReplyDisablesThePages()
    {
        Show(Dialog(DialogType.Normal, next: true, previous: true));

        Dialogue.TryBeginReply();
        Window.Update(new GameTime());

        Assert.False(Button("next").Enabled);
        Assert.False(Button("previous").Enabled);

        Dialogue.Tick(NpcDialogue.REPLY_TIMEOUT_MS);
        Window.Update(new GameTime());

        Assert.True(Button("next").Enabled);
    }

    [Fact]
    public void OptionsShowUnderTheTextWithCancel()
    {
        Show(Dialog(DialogType.DialogMenu, new OptionsDialog { Options = ["Yes", "No"] }));
        var picks = new List<int>();
        Window.OptionPicked += picks.Add;

        var options = Window.FindChild<UIPanel>("options")!;
        var text = Window.FindChild<UIPanel>("text")!;

        Assert.True(options.Visible);
        Assert.Equal(["Yes", "No"], Window.ShownChoices.Select(choice => choice.Text));
        Assert.True(Button("cancel").Visible);
        Assert.False(Button("close_dialogue").Visible);
        Assert.Equal(DialogueWindowControl.OPTION_ROWS * DialogueWindowControl.ROW_H, options.Height);
        Assert.Equal(Window.ContentBounds.Height - 4 - options.Height, text.Height);
        Assert.Equal(text.Y + text.Height + 4, options.Y);

        options.OnClick(new ClickEvent { Button = MouseButton.Left, ScreenX = options.ScreenX + 5, ScreenY = options.ScreenY + DialogueWindowControl.ROW_H + 3 });

        Assert.Equal([1], picks);
    }

    //the dispatcher gives a click to the deepest element under the pointer and ends it at the first panel on the way up:
    //the row must not be a panel, so the click reaches the list
    [Fact]
    public void AClickThatTheDispatcherGivesToARowPicksItsOption()
    {
        Show(Dialog(DialogType.DialogMenu, new OptionsDialog { Options = ["Yes", "No"] }));
        var picks = new List<int>();
        Window.OptionPicked += picks.Add;

        var options = LayOptions();

        var x = options.ScreenX + 5;
        var y = options.ScreenY + DialogueWindowControl.ROW_H + 3;
        var hit = InputDispatcher.HitTest(Window, x, y);
        Assert.IsType<DialogueChoiceRow>(hit);

        using var dispatcher = new InputDispatcher(registerAsInstance: false);
        dispatcher.DispatchMouseButton(Window, x, y, 0, KeyModifiers.None, MouseButton.Left, isPress: true);
        dispatcher.DispatchMouseButton(Window, x, y, 0, KeyModifiers.None, MouseButton.Left, isPress: false);

        Assert.Equal([1], picks);
    }

    //binds the option rows and lays the clips, as a frame does, so the dispatcher can hit a row
    private UIPanel LayOptions()
    {
        var options = Window.FindChild<UIPanel>("options")!;
        ((VirtualizedListView<DialogueChoice, DialogueChoiceRow>)options).BindRowsNow();
        UiClips.Lay(Window, element => element is NpcPortraitView);

        return options;
    }

    [Fact]
    public void AnOptionTakesNoClickWhileAReplyWaits()
    {
        Show(Dialog(DialogType.DialogMenu, new OptionsDialog { Options = ["Yes", "No"] }));
        var picks = 0;
        Window.OptionPicked += _ => picks++;
        Dialogue.TryBeginReply();

        var options = Window.FindChild<UIPanel>("options")!;
        options.OnClick(new ClickEvent { Button = MouseButton.Left, ScreenX = options.ScreenX + 5, ScreenY = options.ScreenY + 3 });

        Assert.Equal(0, picks);
    }

    [Fact]
    public void APromptShowsItsCaptionAndSubmitsWithEnter()
    {
        Show(Dialog(DialogType.TextEntry, new TextInputDialog { TopCaption = "Your name:", InputLength = 8, BottomCaption = "" }));
        string? submitted = null;
        Window.TextSubmitted += text => submitted = text;

        Assert.True(Window.FindChild<UIPanel>("prompt")!.Visible);
        Assert.Equal("Your name:", Window.FindChild<UILabel>("caption")!.Text);
        Assert.True(Window.Prompt.Field.IsFocused);
        Assert.Equal(8, Window.Prompt.Field.MaxLength);
        Assert.True(Button("ok").Visible);
        Assert.True(Button("close_dialogue").Visible);
        Assert.False(Button("previous").Visible);

        foreach (var c in "Brigid")
            Window.Prompt.Field.OnTextInput(new TextInputEvent { Character = c });

        Window.OnKeyDown(new KeyDownEvent { Key = Keys.Enter });

        Assert.Equal("Brigid", submitted);
        Assert.True(Window.Visible);
    }

    [Fact]
    public void TheProtectedPromptMasksThePasswordAndSubmitsBothFields()
    {
        Show(Dialog(DialogType.Protected));
        (string Id, string Password)? submitted = null;
        Window.ProtectedSubmitted += (id, password) => submitted = (id, password);

        Assert.True(Window.FindChild<UIPanel>("protected")!.Visible);
        Assert.True(Window.ProtectedPrompt.PasswordField.IsMasked);
        Assert.False(Window.ProtectedPrompt.IdField.IsMasked);
        Assert.True(Window.ProtectedPrompt.IdField.IsFocused);

        Window.ProtectedPrompt.IdField.Text = "brigid";
        Window.ProtectedPrompt.PasswordField.Text = "secret";
        Button("ok").PerformClick();

        Assert.Equal(("brigid", "secret"), submitted);
    }

    [Fact]
    public void EnterInATextGoesToTheNextPageElseCloses()
    {
        Show(Dialog(DialogType.Normal, next: true));
        var nexts = 0;
        var closes = 0;
        Window.NextRequested += () => nexts++;
        Window.CloseRequested += () => closes++;

        Window.OnKeyDown(new KeyDownEvent { Key = Keys.Enter });

        Assert.Equal(1, nexts);
        Assert.True(Window.Visible);

        Show(Dialog(DialogType.Normal, next: false));
        Window.OnKeyDown(new KeyDownEvent { Key = Keys.Space });

        Assert.Equal(1, closes);
        Assert.False(Window.Visible);
    }

    [Theory]
    [InlineData("escape")]
    [InlineData("x")]
    [InlineData("close")]
    public void ThePlayersCloseRaisesTheCloseEventOnce(string how)
    {
        Show(Dialog(DialogType.Normal));
        var closes = 0;
        Window.CloseRequested += () => closes++;

        switch (how)
        {
            case "escape":
                Window.OnKeyDown(new KeyDownEvent { Key = Keys.Escape });

                break;
            case "x":
                Button("close").PerformClick();

                break;
            default:
                Button("close_dialogue").PerformClick();

                break;
        }

        Window.Hide();

        Assert.False(Window.Visible);
        Assert.Equal(1, closes);
    }

    [Fact]
    public void HideHasNoCloseEvent()
    {
        Show(Dialog(DialogType.TextEntry, new TextInputDialog { TopCaption = "", InputLength = 8, BottomCaption = "" }));
        var closes = 0;
        Window.CloseRequested += () => closes++;

        Window.Hide();

        Assert.False(Window.Visible);
        Assert.False(Window.Prompt.Field.IsFocused);
        Assert.Equal(0, closes);
    }

    [Fact]
    public void AKeyTheWindowDoesNotUseGoesOn()
    {
        Show(Dialog(DialogType.Normal));

        var e = new KeyDownEvent { Key = Keys.F1 };
        Window.OnKeyDown(e);

        Assert.False(e.Handled);
    }

    //the portrait reads its clip when it draws, so it shows inside the scroll view, and the part that scrolls out is cut
    [Fact]
    public void ThePortraitShowsInsideTheScrollView()
    {
        //a long text makes the flow taller than the portrait, as a portrait does when it shows
        Show(Dialog(DialogType.Normal, text: string.Join(" ", Enumerable.Repeat("word", 200))));
        UiClips.Lay(Window, element => element is NpcPortraitView);

        var portrait = Window.FindChild<NpcPortraitView>("portrait")!;
        var (target, shown) = portrait.DrawArea(new Point(32, 32));

        Assert.False(shown.IsEmpty);
        Assert.Equal(target, shown);

        var flow = Window.FindChild<UIPanel>("flow")!;
        flow.Y = -40;
        UiClips.Lay(Window, element => element is NpcPortraitView);

        (target, shown) = portrait.DrawArea(new Point(64, 64));

        Assert.True(shown.Height < target.Height);
        Assert.Equal(target.Bottom, shown.Bottom);
    }

    //an option is a bordered label: the button fills, and 1 px shorter than the row pitch, so two borders do not touch
    [Fact]
    public void AnOptionRowLooksLikeAButtonAndShowsTheHoverFill()
    {
        Show(Dialog(DialogType.DialogMenu, new OptionsDialog { Options = ["Yes"] }));
        var row = Window.FindChild<DialogueChoiceRow>("option_0")!;

        Assert.Equal(DialogueWindowControl.ROW_H - 1, row.Height);
        Assert.Equal(DialogPalette.ButtonIdleFill, row.DrawnBackgroundColor);
        Assert.Equal(DialogPalette.ForRole(ThemeRoles.Border), row.DrawnBorderColor);

        row.OnMouseEnter();

        Assert.True(row.ShowsHover);
        Assert.Equal(DialogPalette.ButtonHoverFill, row.DrawnBackgroundColor);

        row.OnMouseLeave();

        Assert.Equal(DialogPalette.ButtonIdleFill, row.DrawnBackgroundColor);
    }

    [Fact]
    public void TabGoesBetweenTheIdAndThePasswordFields()
    {
        Show(Dialog(DialogType.Protected));

        Assert.True(Window.ProtectedPrompt.IdField.IsTabStop);
        Assert.True(Window.ProtectedPrompt.PasswordField.IsTabStop);
    }

    //a text that flows around a picture takes a width for each line by its index, over the paragraphs, and an inline
    //colour code continues onto a line of another width
    [Fact]
    public void AWrapWithAWidthForEachLineCountsTheLinesOverTheParagraphs()
    {
        var narrow = TextRenderer.MeasureWidth("word word");
        var lines = TextRenderer.WrapText("word word word\nword word word word", line => line < 2 ? narrow : 1000);

        Assert.Equal(["word word", "word", "word word word word"], lines);

        var coloured = TextRenderer.WrapText("{=bword word word", line => line == 0 ? narrow : 1000);

        Assert.Equal("{=bword word", coloured[0]);
        Assert.StartsWith("{=b", coloured[1]);
    }

    [Fact]
    public void TheTextFlowsAroundThePortrait()
    {
        const int width = 284;
        var text = string.Join(" ", Enumerable.Repeat("word", 120));

        var (beside, under) = DialogueTextView.Split(text, width, portrait: true);

        Assert.Equal(DialogueTextView.BESIDE_LINES, beside.Count);
        Assert.NotEmpty(under);
        Assert.All(beside, line => Assert.True(TextRenderer.MeasureWidth(line) <= width - DialogueTextView.PORTRAIT - 6));
        Assert.All(under, line => Assert.True(TextRenderer.MeasureWidth(line) <= width));

        //a line under the portrait is wider than a line beside it
        Assert.True(TextRenderer.MeasureWidth(under[0]) > TextRenderer.MeasureWidth(beside[0]));

        var (none, all) = DialogueTextView.Split(text, width, portrait: false);

        Assert.Empty(none);
        Assert.Equal(TextRenderer.WrapText(text, width), all);
    }

    [Fact]
    public void AShortTextBesideThePortraitHasNoLinesUnderIt()
    {
        var (beside, under) = DialogueTextView.Split("Hello.", 284, portrait: true);

        Assert.Equal(["Hello."], beside);
        Assert.Empty(under);
    }

    [Theory]
    [InlineData(32, 32, 0, 0, 16, 16, 32, 32)]
    [InlineData(128, 256, 0, 0, 16, 0, 32, 64)]
    [InlineData(40, 30, 4, 2, 10, 16, 40, 30)]
    public void APortraitFitsItsSquareAndCentres(int w, int h, int offsetX, int offsetY, int x, int y, int width, int height)
        => Assert.Equal(
            new Rectangle(x, y, width, height),
            NpcPortraitView.Fit(new Point(w, h), new Point(offsetX, offsetY), new Rectangle(0, 0, 64, 64)));

    // the puzzle (BRIG-201 outcome 3)

    private static readonly DialoguePuzzle TestPuzzle = new("The Door", "Which stone opens the door?", ["Red", "Blue", "Green"]);

    private void ClickOption(int index)
    {
        var options = Window.FindChild<UIPanel>("options")!;
        options.OnClick(new ClickEvent { Button = MouseButton.Left, ScreenX = options.ScreenX + 5, ScreenY = options.ScreenY + index * DialogueWindowControl.ROW_H + 3 });
    }

    //the wireframe: the title, the image at the top, the text under it, the options at the bottom, and OK and Cancel
    [Fact]
    public void APuzzleShowsItsImageTextAndOptionsWithOkAndCancel()
    {
        Window.ShowPuzzle(TestPuzzle, null, ownsImage: false);

        var content = Window.ContentBounds;
        var image = Window.FindChild<UIElement>("image")!;
        var text = Window.FindChild<UIPanel>("text")!;
        var options = Window.FindChild<UIPanel>("options")!;

        Assert.True(Window.Visible);
        Assert.True(Window.ShowsPuzzle);
        Assert.Equal("The Door", Window.TitleText);
        Assert.Equal(["Red", "Blue", "Green"], Window.ShownChoices.Select(choice => choice.Text));
        Assert.True(image.Visible);
        Assert.Equal(new Rectangle(content.X, content.Y, content.Width, DialogueWindowControl.PUZZLE_IMAGE_H), new Rectangle(image.X, image.Y, image.Width, image.Height));
        Assert.Equal(image.Y + image.Height + 4, text.Y);
        Assert.Equal(text.Y + text.Height + 4, options.Y);
        Assert.Equal(content.Bottom, options.Y + options.Height);
        Assert.True(Button("ok").Visible);
        Assert.False(Button("ok").Enabled);
        Assert.True(Button("cancel").Visible);
        Assert.True(Button("ok").X < Button("cancel").X);
        Assert.False(Button("close_dialogue").Visible);
        Assert.False(Button("previous").Visible);
        Assert.False(Button("next").Visible);
    }

    //a click selects an option and enables OK; OK answers with it and closes the window with no close event
    [Fact]
    public void AClickSelectsAnOptionAndOkAnswersWithIt()
    {
        var answers = new List<int?>();
        var closes = 0;
        var picks = 0;
        Window.PuzzleAnswered += answers.Add;
        Window.CloseRequested += () => closes++;
        Window.OptionPicked += _ => picks++;
        Window.ShowPuzzle(TestPuzzle, null, ownsImage: false);

        ClickOption(1);

        Assert.True(Button("ok").Enabled);
        Assert.Equal(1, OptionList.SelectedIndex);
        Assert.Empty(answers);

        Button("ok").PerformClick();

        Assert.Equal([1], answers);
        Assert.False(Window.Visible);
        Assert.False(Window.ShowsPuzzle);
        Assert.Equal(0, closes);
        Assert.Equal(0, picks);
    }

    //the selected row (a puzzle's option) shows the pressed fill over the hover fill
    [Fact]
    public void ASelectedRowShowsTheSelectedFill()
    {
        var row = new DialogueChoiceRow(100);

        row.Bind(new VirtualRow<DialogueChoice> { Kind = VirtualRowKind.Item, Item = new DialogueChoice("Red"), Selected = true }, inPuzzle: true);
        row.OnMouseEnter();

        Assert.True(row.ShowsSelected);
        Assert.Equal(DialogPalette.ButtonPressFill, row.DrawnBackgroundColor);

        row.Bind(new VirtualRow<DialogueChoice> { Kind = VirtualRowKind.Item, Item = new DialogueChoice("Red") }, inPuzzle: true);

        Assert.False(row.ShowsSelected);
        Assert.Equal(DialogPalette.ButtonHoverFill, row.DrawnBackgroundColor);
    }

    [Fact]
    public void EnterAnswersWithTheSelectedOptionAndDoesNothingWithNone()
    {
        var answers = new List<int?>();
        Window.PuzzleAnswered += answers.Add;
        Window.ShowPuzzle(TestPuzzle, null, ownsImage: false);

        var none = new KeyDownEvent { Key = Keys.Enter };
        Window.OnKeyDown(none);

        Assert.True(none.Handled);
        Assert.True(Window.Visible);
        Assert.Empty(answers);

        ClickOption(2);
        Window.OnKeyDown(new KeyDownEvent { Key = Keys.Enter });

        Assert.Equal([2], answers);
        Assert.False(Window.Visible);
    }

    //Cancel, X and Escape answer with no option, and send no close of a dialogue
    [Theory]
    [InlineData("cancel")]
    [InlineData("close")]
    [InlineData("escape")]
    public void ACancelAnswersWithNoOption(string how)
    {
        var answers = new List<int?>();
        var closes = 0;
        Window.PuzzleAnswered += answers.Add;
        Window.CloseRequested += () => closes++;
        Window.ShowPuzzle(TestPuzzle, null, ownsImage: false);
        ClickOption(0);

        if (how == "escape")
            Window.OnKeyDown(new KeyDownEvent { Key = Keys.Escape });
        else
            Button(how).PerformClick();

        Assert.Equal([(int?)null], answers);
        Assert.False(Window.Visible);
        Assert.Equal(0, closes);
    }

    //a puzzle has no packet, so a reply that waits does not stop its options
    [Fact]
    public void APuzzleOptionTakesAClickWhileADialogueReplyWaits()
    {
        Dialogue.Show(Dialog(DialogType.Normal));
        Dialogue.TryBeginReply();
        Window.ShowPuzzle(TestPuzzle, null, ownsImage: false);

        ClickOption(0);

        Assert.True(Button("ok").Enabled);
    }

    //a dialogue that comes ends the puzzle with no answer, and shows as it does with no puzzle
    [Fact]
    public void ADialogueEndsThePuzzle()
    {
        var answers = 0;
        Window.PuzzleAnswered += _ => answers++;
        Window.ShowPuzzle(TestPuzzle, null, ownsImage: false);
        ClickOption(0);

        Show(Dialog(DialogType.DialogMenu, new OptionsDialog { Options = ["Yes", "No"] }));

        var options = Window.FindChild<UIPanel>("options")!;
        var text = Window.FindChild<UIPanel>("text")!;

        Assert.False(Window.ShowsPuzzle);
        Assert.Equal(0, answers);
        Assert.Equal("Aingeal", Window.TitleText);
        Assert.False(Window.FindChild<UIElement>("image")!.Visible);
        Assert.Equal(0, OptionList.SelectedIndex);
        Assert.Equal(Window.ContentBounds.Y, text.Y);
        Assert.Equal(text.Y + text.Height + 4, options.Y);

        Show(Dialog(DialogType.TextEntry, new TextInputDialog { TopCaption = "", InputLength = 8, BottomCaption = "" }));

        Assert.True(Button("ok").Enabled);
    }

    //a prompt after a puzzle that had no answer has OK enabled again
    [Fact]
    public void APromptAfterAPuzzleHasOk()
    {
        Window.ShowPuzzle(TestPuzzle, null, ownsImage: false);
        Assert.False(Button("ok").Enabled);

        Show(Dialog(DialogType.TextEntry, new TextInputDialog { TopCaption = "", InputLength = 8, BottomCaption = "" }));

        Assert.True(Button("ok").Enabled);
    }

    //a puzzle over a prompt takes the focus from the prompt's field, which hides
    [Fact]
    public void APuzzleOverAPromptUnfocusesItsField()
    {
        Show(Dialog(DialogType.TextEntry, new TextInputDialog { TopCaption = "", InputLength = 8, BottomCaption = "" }));
        Assert.True(Window.Prompt.Field.IsFocused);

        Window.ShowPuzzle(TestPuzzle, null, ownsImage: false);

        Assert.False(Window.Prompt.Visible);
        Assert.False(Window.Prompt.Field.IsFocused);
    }

    [Fact]
    public void HideEndsThePuzzleWithNoAnswer()
    {
        var answers = 0;
        Window.PuzzleAnswered += _ => answers++;
        Window.ShowPuzzle(TestPuzzle, null, ownsImage: false);

        Window.Hide();

        Assert.False(Window.Visible);
        Assert.False(Window.ShowsPuzzle);
        Assert.Equal(0, answers);
    }

    private static void TypeIn(UITextBox box, string text)
    {
        box.IsFocused = true;

        foreach (var c in text)
            box.OnTextInput(new TextInputEvent { Character = c });
    }

    private void ShowPrompt(byte length = 20)
        => Show(Dialog(DialogType.TextEntry, new TextInputDialog { TopCaption = "Name:", InputLength = length, BottomCaption = "" }));

    //the classic panels trim the text and send nothing when it is empty; Enter pressed once too often as a prompt
    //arrives sends nothing
    [Fact]
    public void APromptSendsItsTextTrimmedAndNothingWhenEmpty()
    {
        ShowPrompt();
        var submitted = new List<string>();
        Window.TextSubmitted += submitted.Add;

        Window.OnKeyDown(new KeyDownEvent { Key = Keys.Enter });
        TypeIn(Window.Prompt.Field, "   ");
        Button("ok").PerformClick();
        TypeIn(Window.Prompt.Field, "ab  ");
        Window.OnKeyDown(new KeyDownEvent { Key = Keys.Enter });

        Assert.Equal(["ab"], submitted);
    }

    [Theory]
    [InlineData("", "secret")]
    [InlineData("brigid", "")]
    [InlineData("  ", "secret")]
    public void TheProtectedPromptSendsNothingWhenAFieldIsEmpty(string id, string password)
    {
        Show(Dialog(DialogType.Protected));
        var submitted = 0;
        Window.ProtectedSubmitted += (_, _) => submitted++;

        TypeIn(Window.ProtectedPrompt.IdField, id);
        TypeIn(Window.ProtectedPrompt.PasswordField, password);
        Button("ok").PerformClick();

        Assert.Equal(0, submitted);
    }

    [Fact]
    public void TheProtectedPromptTrimsBothFields()
    {
        Show(Dialog(DialogType.Protected));
        (string Id, string Password)? submitted = null;
        Window.ProtectedSubmitted += (id, password) => submitted = (id, password);

        TypeIn(Window.ProtectedPrompt.IdField, " brigid ");
        TypeIn(Window.ProtectedPrompt.PasswordField, "secret ");
        Window.OnKeyDown(new KeyDownEvent { Key = Keys.Enter });

        Assert.Equal(("brigid", "secret"), submitted);
    }

    //the ID and the password take 50 characters, as the classic fields do; an input length of 0 takes 255
    [Fact]
    public void TheFieldsTakeTheClassicLengths()
    {
        Show(Dialog(DialogType.Protected));

        Assert.Equal(50, Window.ProtectedPrompt.IdField.MaxLength);
        Assert.Equal(50, Window.ProtectedPrompt.PasswordField.MaxLength);

        TypeIn(Window.ProtectedPrompt.PasswordField, new string('p', 60));

        Assert.Equal(50, Window.ProtectedPrompt.PasswordField.Text.Length);

        ShowPrompt(length: 0);

        Assert.Equal(255, Window.Prompt.Field.MaxLength);
    }

    //a password does not stay for the next prompt: the fields are new, and an undo does not bring the last text back
    [Fact]
    public void APasswordIsNotKeptForTheNextPrompt()
    {
        Show(Dialog(DialogType.Protected));
        TypeIn(Window.ProtectedPrompt.IdField, "brigid");
        TypeIn(Window.ProtectedPrompt.PasswordField, "secret");
        Button("ok").PerformClick();

        Show(Dialog(DialogType.Protected));

        Assert.Equal("", Window.ProtectedPrompt.IdField.Text);
        Assert.Equal("", Window.ProtectedPrompt.PasswordField.Text);

        Window.ProtectedPrompt.PasswordField.Undo();
        Window.ProtectedPrompt.IdField.Undo();

        Assert.Equal("", Window.ProtectedPrompt.IdField.Text);
        Assert.Equal("", Window.ProtectedPrompt.PasswordField.Text);

        ShowPrompt();
        TypeIn(Window.Prompt.Field, "first");
        Window.Prompt.Field.SelectAll();
        ShowPrompt();

        Assert.Equal("", Window.Prompt.Field.Text);

        TypeIn(Window.Prompt.Field, "X");

        Assert.Equal("X", Window.Prompt.Field.Text);

        Window.Prompt.Field.Undo();

        Assert.Equal("", Window.Prompt.Field.Text);

        Window.Prompt.Field.Undo();

        Assert.Equal("", Window.Prompt.Field.Text);
    }

    private VirtualizedListView<DialogueChoice, DialogueChoiceRow> OptionList
        => Window.FindChild<VirtualizedListView<DialogueChoice, DialogueChoiceRow>>("options")!;

    private KeyDownEvent Press(Keys key, KeyModifiers modifiers = KeyModifiers.None, bool heldFromElsewhere = false, bool repeat = false)
    {
        var e = new KeyDownEvent { Key = key, Modifiers = modifiers, IsHeldFromElsewhere = heldFromElsewhere, IsRepeat = repeat };
        Window.OnKeyDown(e);

        return e;
    }

    private List<int> ShowMenu(params string[] options)
    {
        Show(Dialog(DialogType.DialogMenu, new OptionsDialog { Options = [.. options] }));
        var picks = new List<int>();
        Window.OptionPicked += picks.Add;

        return picks;
    }

    //the rows that show the key focus, as a frame binds them
    private IEnumerable<string> FocusedRows()
    {
        OptionList.BindRowsNow();

        return Enumerable.Range(0, DialogueWindowControl.OPTION_ROWS)
                         .Select(i => Window.FindChild<DialogueChoiceRow>($"option_{i}")!)
                         .Where(row => row.HasKeyFocus)
                         .Select(row => row.Text);
    }

    [Fact]
    public void UpAndDownMoveTheOptionThatEnterPicks()
    {
        var picks = ShowMenu("Buy", "Sell", "Repair");

        Assert.Equal(["Buy"], FocusedRows());

        Assert.True(Press(Keys.Down).Handled);
        Press(Keys.Down);
        Assert.True(Press(Keys.Up).Handled);

        Assert.Equal(["Sell"], FocusedRows());
        Assert.Empty(picks);

        Press(Keys.Enter);

        Assert.Equal([1], picks);
    }

    [Fact]
    public void TheOptionsWrapAtTheEndsAndStayInView()
    {
        ShowMenu("1", "2", "3", "4", "5", "6", "7");

        Press(Keys.Up);
        Assert.Equal(["7"], FocusedRows());

        Press(Keys.Down);
        Assert.Equal(["1"], FocusedRows());

        for (var i = 0; i < 5; i++)
            Press(Keys.Down);

        Assert.Equal(["6"], FocusedRows());
    }

    [Fact]
    public void ANewMenuStartsOnItsFirstOption()
    {
        ShowMenu("1", "2", "3", "4", "5", "6", "7");
        Press(Keys.Up);

        ShowMenu("Yes", "No");

        Assert.Equal(["Yes"], FocusedRows());
    }

    //the player does not walk with the key either
    [Fact]
    public void TheKeysDoNotMoveWhileAReplyWaits()
    {
        ShowMenu("Yes", "No");
        Dialogue.TryBeginReply();

        Assert.True(Press(Keys.Down).Handled);
        Assert.Equal(0, OptionList.SelectedIndex);
    }

    [Fact]
    public void AKeyThatThePlayerHoldsToWalkDoesNotMoveThroughAMenuThatComes()
    {
        ShowMenu("Yes", "No");

        Assert.True(Press(Keys.Down, heldFromElsewhere: true, repeat: true).Handled);
        Assert.Equal(0, OptionList.SelectedIndex);
    }

    //the press went to this window, at the menu before, so the dispatcher does not mark the repeats
    [Fact]
    public void AnArrowHeldSinceTheMenuBeforeDoesNotMoveThroughTheNext()
    {
        ShowMenu("1", "2", "3");
        Press(Keys.Down);
        Press(Keys.Down, repeat: true);
        Assert.Equal(2, OptionList.SelectedIndex);

        ShowMenu("Yes", "No");

        Assert.True(Press(Keys.Down, repeat: true).Handled);
        Assert.Equal(0, OptionList.SelectedIndex);

        Press(Keys.Down);
        Assert.Equal(1, OptionList.SelectedIndex);
    }

    //the player presses the other arrow while the first one is still down
    [Fact]
    public void APressOfOneArrowDoesNotLetTheRepeatsOfTheOtherIn()
    {
        ShowMenu("1", "2", "3", "4");

        Press(Keys.Down);
        Assert.True(Press(Keys.Up, repeat: true).Handled);
        Assert.Equal(1, OptionList.SelectedIndex);

        Press(Keys.Down, repeat: true);
        Assert.Equal(2, OptionList.SelectedIndex);
    }

    //the dispatcher marks a repeat whose press went to another panel, also after a press here
    [Fact]
    public void AKeyHeldFromElsewhereDoesNotMove_AlsoAfterAPress()
    {
        ShowMenu("1", "2", "3");
        Press(Keys.Down);

        Assert.True(Press(Keys.Down, heldFromElsewhere: true, repeat: true).Handled);
        Assert.Equal(1, OptionList.SelectedIndex);
    }

    [Fact]
    public void SpacePicksTheOptionWithTheKeyFocus()
    {
        var picks = ShowMenu("Buy", "Sell", "Repair");
        Press(Keys.Down);
        Press(Keys.Down);

        Press(Keys.Space);

        Assert.Equal([2], picks);
    }

    [Theory]
    [InlineData(KeyModifiers.Ctrl)]
    [InlineData(KeyModifiers.Shift)]
    [InlineData(KeyModifiers.Alt)]
    [InlineData(KeyModifiers.Meta)]
    public void TheArrowsGoOnWithNoOptionsOrWithAModifier(KeyModifiers modifier)
    {
        Show(Dialog(DialogType.Normal));
        Assert.False(Press(Keys.Down).Handled);

        ShowMenu("Yes", "No");
        Assert.False(Press(Keys.Down, modifier).Handled);
        Assert.Equal(0, OptionList.SelectedIndex);
    }

    //Enter after a click whose reply got no answer picks the same option again
    [Fact]
    public void AClickMovesTheKeyFocus()
    {
        var picks = ShowMenu("Yes", "No");

        ClickOption(1);

        Assert.Equal([1], picks);
        Assert.Equal(["No"], FocusedRows());
    }

    [Fact]
    public void UpAndDownSelectAPuzzleOptionAndEnableOk()
    {
        var answers = new List<int?>();
        Window.PuzzleAnswered += answers.Add;
        Window.ShowPuzzle(TestPuzzle, null, ownsImage: false);

        Assert.True(Press(Keys.Up).Handled);
        Assert.True(Button("ok").Enabled);
        OptionList.BindRowsNow();
        Assert.True(Window.FindChild<DialogueChoiceRow>("option_2")!.ShowsSelected);
        Assert.Empty(FocusedRows());

        Press(Keys.Down);
        Press(Keys.Enter);

        Assert.Equal([0], answers);
    }

    //the look of a button with the keyboard focus: the hover fill, and a border that the pointer does not give
    [Fact]
    public void TheRowWithTheKeyFocusShowsTheHoverFillAndABorder()
    {
        ShowMenu("Yes", "No");
        OptionList.BindRowsNow();
        var row = Window.FindChild<DialogueChoiceRow>("option_0")!;

        Assert.Equal(DialogPalette.ButtonHoverFill, row.DrawnBackgroundColor);
        Assert.Equal(DialogPalette.ForRole(ThemeRoles.TextSelected), row.DrawnBorderColor);
    }

    //with no key before them, Enter and Space pick the first option; while a reply waits they do nothing
    [Theory]
    [InlineData(Keys.Enter)]
    [InlineData(Keys.Space)]
    public void EnterAndSpacePickTheFirstOption(Keys key)
    {
        var picks = ShowMenu("Yes", "No");

        Assert.True(Press(key).Handled);
        Assert.Equal([0], picks);

        Dialogue.TryBeginReply();

        Assert.True(Press(key).Handled);
        Assert.Equal([0], picks);
    }

    //Space is the assail key, and the options can come while the player holds it for the pages before them
    [Theory]
    [InlineData(Keys.Enter)]
    [InlineData(Keys.Space)]
    public void AHeldKeyPicksNoOption(Keys key)
    {
        Show(Dialog(DialogType.DialogMenu, new OptionsDialog { Options = ["Yes", "No"] }));
        var picks = 0;
        Window.OptionPicked += _ => picks++;

        var repeat = new KeyDownEvent { Key = key, IsRepeat = true };
        Window.OnKeyDown(repeat);
        Window.OnKeyDown(new KeyDownEvent { Key = key, IsRepeat = true, IsHeldFromElsewhere = true });

        Assert.True(repeat.Handled);
        Assert.Equal(0, picks);
    }

    //a HUD switch takes the answer that the player typed, and puts it in the prompt of the other window
    [Fact]
    public void ATypedAnswerGoesBackInThePrompt()
    {
        ShowPrompt();
        TypeIn(Window.Prompt.Field, "half");

        Assert.Equal([Window.Prompt.Field], Window.AnswerFields);

        var typed = Window.Prompt.Field.Text;
        Window.Hide();
        ShowPrompt();
        Window.Prompt.Field.TakeTypedText(typed);

        Assert.Equal("half", Window.Prompt.Field.Text);
        Assert.Equal(4, Window.Prompt.Field.CursorPosition);

        Show(Dialog(DialogType.Protected));

        Assert.Equal([Window.ProtectedPrompt.IdField, Window.ProtectedPrompt.PasswordField], Window.AnswerFields);

        Show(Dialog(DialogType.Normal));

        Assert.Empty(Window.AnswerFields);
    }

    //the Gold modal takes digits only, and a field no more than its length
    [Fact]
    public void ATypedAnswerFitsTheFieldItGoesTo()
    {
        var digits = new UITextBox { DigitsOnly = true, MaxLength = 3 };
        digits.TakeTypedText("1a2b3c4");

        Assert.Equal("123", digits.Text);
        Assert.Equal(3, digits.CursorPosition);
    }

    //the cut at the most length kept half of an emoji, which a save writes as U+FFFD
    [Fact]
    public void ATypedAnswerIsNotCutInsideAnEmoji()
    {
        var box = new UITextBox { MaxLength = 3 };
        box.TakeTypedText("ab\U0001F600");

        Assert.Equal("ab", box.Text);
    }

    private (InputDispatcher Dispatcher, int X, int Y) PressFirstOption(string[] options)
    {
        Show(Dialog(DialogType.DialogMenu, new OptionsDialog { Options = options }));
        var list = LayOptions();

        var x = list.ScreenX + 5;
        var y = list.ScreenY + 3;
        var dispatcher = new InputDispatcher(registerAsInstance: false);
        dispatcher.DispatchMouseButton(Window, x, y, 0, KeyModifiers.None, MouseButton.Left, isPress: true);

        return (dispatcher, x, y);
    }

    //a press on the first option, a wheel turn, and the release: another option is under the pointer, and nothing goes
    [Fact]
    public void AWheelTurnDuringAClickPicksNothing()
    {
        var picks = new List<int>();
        Window.OptionPicked += picks.Add;
        var (dispatcher, x, y) = PressFirstOption(["1", "2", "3", "4", "5", "6", "7"]);

        using (dispatcher)
        {
            Window.FindChild<UIPanel>("options")!.OnMouseScroll(new MouseScrollEvent { Delta = -1 });
            dispatcher.DispatchMouseButton(Window, x, y, 0, KeyModifiers.None, MouseButton.Left, isPress: false);
        }

        Assert.Empty(picks);
    }

    //a new menu that comes during the click: its first option is not the option that the player pressed, also when it has
    //the same text
    [Theory]
    [InlineData("Buy", "Sell")]
    [InlineData("Yes", "No")]
    public void ANewMenuDuringAClickPicksNothing(string first, string second)
    {
        var picks = new List<int>();
        Window.OptionPicked += picks.Add;
        var (dispatcher, x, y) = PressFirstOption(["Yes", "No"]);

        using (dispatcher)
        {
            Show(Dialog(DialogType.DialogMenu, new OptionsDialog { Options = [first, second] }));
            dispatcher.DispatchMouseButton(Window, x, y, 0, KeyModifiers.None, MouseButton.Left, isPress: false);
        }

        Assert.Empty(picks);

        //the next click, after a draw, picks as before
        OptionList.BindRowsNow();
        using var next = new InputDispatcher(registerAsInstance: false);
        next.DispatchMouseButton(Window, x, y, 0, KeyModifiers.None, MouseButton.Left, isPress: true);
        next.DispatchMouseButton(Window, x, y, 0, KeyModifiers.None, MouseButton.Left, isPress: false);

        Assert.Equal([0], picks);
    }
}
