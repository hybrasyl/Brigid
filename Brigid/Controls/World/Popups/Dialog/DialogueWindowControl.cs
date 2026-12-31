#region
using Brigid.Collections;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Controls.World.Hud.Main;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Systems;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.World.Popups.Dialog;

/// <summary>An option row of the Dialogue window: its text.</summary>
internal sealed record DialogueChoice(string Text);

/// <summary>A puzzle of a script (BRIG-201): the title, the text and the options. The image goes beside it.</summary>
internal sealed record DialoguePuzzle(string Title, string Text, IReadOnlyList<string> Options);

/// <summary>
///     The Dialogue window of the new HUD (BRIG-201): a <see cref="CenteredModalPanel" /> with the
///     <see cref="ModalFrame.TitleRow" /> frame, 312 by 339, at the centre of the world. It shows the state of an
///     <see cref="NpcDialogue" />, which the world screen gives it, and raises an event for each step of the player; the
///     world screen sends the reply. The title is the NPC's name. The text flows around the portrait
///     (<see cref="DialogueTextView" />), and the rest of the window changes with the state:
///     <list type="bullet">
///         <item>Text: the text fills the window; &lt; and &gt; at the bottom left, Close at the bottom right.</item>
///         <item>
///             Options: a list of the options under the text, and Cancel. Up and Down move the key focus, which starts on
///             the first option and wraps at the ends.
///         </item>
///         <item>
///             Prompt (<see cref="DialoguePrompt" />): the caption that the script gives, the text field and its epilog, and
///             OK and Close. The Protected prompt (<see cref="DialogueProtectedPrompt" />) has an ID field and a masked
///             password field.
///         </item>
///         <item>
///             Puzzle (<see cref="ShowPuzzle" />): the image at the top, the text under it, the options at the bottom,
///             and OK and Cancel. A click, Up or Down selects an option, and OK (or Enter) answers with it
///             (<see cref="PuzzleAnswered" />); Cancel, X and Escape answer with no option. A puzzle has no packet: it
///             does not touch the <see cref="NpcDialogue" />, and a dialogue that comes or a hide ends it with no answer.
///         </item>
///     </list>
///     While a reply waits (<see cref="NpcDialogue.Waiting" />), &lt; and &gt; are disabled and the options take no click
///     and no key. Escape, X, Close and Cancel close the dialogue (<see cref="CloseRequested" />); Enter is OK in a
///     prompt, Enter and Space are Next, else Close, in a text, and pick the option of a menu that has the key focus. A
///     prompt sends its text trimmed, and nothing when it is empty (the ID and the password both must have text), as the
///     classic panels do. A key that the window does not use goes on to the world screen. <see cref="Hide" /> hides the
///     window with no close event, for a dialogue that the server ended or that another window takes.
/// </summary>
internal sealed class DialogueWindowControl : CenteredModalPanel
{
    public const int WIDTH = 312;
    public const int HEIGHT = 339;

    private const int GAP = 4;
    private const int PAGE_W = 40;
    private const int ACTION_W = 44;
    //an option is a button 1 px shorter than the pitch, so the borders of two rows do not touch
    internal const int ROW_H = ButtonTiers.NORMAL + 1;

    internal const int OPTION_ROWS = 5;

    private const int PAGE_H = ButtonTiers.SMALL;

    /// <summary>The height of the puzzle's image (the wireframe); the image fits in it with no change of aspect.</summary>
    public const int PUZZLE_IMAGE_H = 124;

    /// <summary>The most characters of the ID and the password, as in the classic panel.</summary>
    public const int PROTECTED_FIELD_LENGTH = 50;

    private readonly NpcDialogue Dialogue;
    private readonly DialogueTextView Text;
    private readonly VirtualizedListView<DialogueChoice, DialogueChoiceRow> Options;
    private readonly TextButton Previous;
    private readonly TextButton Next;
    private readonly TextButton OkButton;
    private readonly TextButton CancelButton;
    private readonly TextButton CloseAction;
    private readonly NpcPortraitView PuzzleImage = new() { Name = "image", IsHitTestVisible = false, Visible = false };
    private IReadOnlyList<DialogueChoice> Choices = [];
    private DialoguePuzzle? Puzzle;

    //the arrow keys that went down since these options came: only their repeats move the focus
    private readonly HashSet<Keys> ArrowsPressed = [];

    public DialogueWindowControl(NpcDialogue dialogue)
        : base(string.Empty, WIDTH, HEIGHT, ModalFrame.TitleRow)
    {
        Name = "dialogue";
        Dialogue = dialogue;

        Text = new DialogueTextView();
        AddChild(Text.Scroll);

        var content = ContentBounds;

        Options = new VirtualizedListView<DialogueChoice, DialogueChoiceRow>(
            new Rectangle(content.X, 0, content.Width, OPTION_ROWS * ROW_H),
            ROW_H,
            (width, index) => new DialogueChoiceRow(width) { Name = $"option_{index}" },
            (row, slot) => row.Bind(slot, Puzzle is not null))
        {
            Name = "options",
            Selectable = true,
            InteractionGate = () => TakesOption
        };
        Options.SelectionChanged += PickChoice;
        AddChild(Options);

        Prompt = new DialoguePrompt { Name = "prompt" };
        AddChild(Prompt);

        ProtectedPrompt = new DialogueProtectedPrompt { Name = "protected" };
        AddChild(ProtectedPrompt);

        AddChild(PuzzleImage);

        CloseAction = AddBottomBarButton("Close", ACTION_W, CloseByPlayer, "close_dialogue");
        CancelButton = AddBottomBarButton("Cancel", ACTION_W, CloseByPlayer, "cancel");
        OkButton = AddBottomBarButton("OK", ACTION_W, Submit, "ok");

        Previous = new TextButton("<", PAGE_W, ButtonTier.Small) { Name = "previous" };
        Previous.Clicked += () => PreviousRequested?.Invoke();
        AddChild(Previous);

        Next = new TextButton(">", PAGE_W, ButtonTier.Small) { Name = "next" };
        Next.Clicked += () => NextRequested?.Invoke();
        AddChild(Next);

        LayoutContent();
    }

    /// <summary>The prompt and the Protected prompt. Internal for the tests.</summary>
    internal DialoguePrompt Prompt { get; }

    internal DialogueProtectedPrompt ProtectedPrompt { get; }

    /// <summary>The portrait of the NPC.</summary>
    public INpcPortraitHost Portrait => Text.Portrait;

    /// <summary>The options that show. Internal for the tests.</summary>
    internal IReadOnlyList<DialogueChoice> ShownChoices => Choices;

    public event Action? CloseRequested;
    public event Action? PreviousRequested;
    public event Action? NextRequested;

    /// <summary>The player picked the option of this index, from 0.</summary>
    public event Action<int>? OptionPicked;

    public event Action<string>? TextSubmitted;
    public event Action<string, string>? ProtectedSubmitted;

    /// <summary>The player answered the puzzle: the index of the option, from 0, or null for Cancel, X or Escape.</summary>
    public event Action<int?>? PuzzleAnswered;

    /// <summary>True while the window shows a puzzle. Internal for the tests.</summary>
    internal bool ShowsPuzzle => Puzzle is not null;

    /// <summary>
    ///     The fields of the prompt that shows, in order (the text, or the ID and the password); none while no prompt shows.
    ///     A HUD switch moves what the player typed in them to the fields of the other window.
    /// </summary>
    public IReadOnlyList<UITextBox> AnswerFields
        => !Visible || (Puzzle is not null)
            ? []
            : Dialogue.State switch
            {
                NpcDialogueState.Prompt    => [Prompt.Field],
                NpcDialogueState.Protected => [ProtectedPrompt.IdField, ProtectedPrompt.PasswordField],
                _                          => []
            };

    //the options take a click or a key; a puzzle has no packet, so a reply that waits does not lock it
    private bool TakesOption => (Puzzle is not null) || !Dialogue.Waiting;

    /// <summary>The window gives each key that it does not use to the world screen, as the classic session does.</summary>
    protected override bool LetsKeysThrough => true;

    /// <summary>Shows the state of the dialogue, and opens the window when it is closed.</summary>
    public void ShowDialogue()
    {
        EndPuzzle();
        SetTitle(Dialogue.Name);

        var state = Dialogue.State;
        var options = state == NpcDialogueState.Options;
        var prompt = state == NpcDialogueState.Prompt;
        var protectedPrompt = state == NpcDialogueState.Protected;

        Choices = Dialogue.Choices.Select(choice => new DialogueChoice(choice.Text)).ToList();

        Options.Visible = options;
        Options.SetItems(Choices);
        Options.SetSelectedIndex(0);
        ArrowsPressed.Clear();

        Prompt.Visible = prompt;
        Prompt.Show(Dialogue.PromptTop, Dialogue.PromptBottom, Dialogue.PromptLength);
        ProtectedPrompt.Visible = protectedPrompt;
        ProtectedPrompt.Clear();

        var pages = !prompt && !protectedPrompt;
        Previous.Visible = pages;
        Next.Visible = pages;

        if (prompt || protectedPrompt)
            SetBottomBarActions(OkButton, CloseAction);
        else if (options)
            SetBottomBarActions(CancelButton);
        else
            SetBottomBarActions(CloseAction);

        LayoutContent();
        Text.Show(Dialogue.Text);
        RefreshPages();

        ShowOrRaise();

        if (prompt)
            Prompt.Field.IsFocused = true;
        else if (protectedPrompt)
            ProtectedPrompt.IdField.IsFocused = true;
    }

    /// <summary>
    ///     Shows <paramref name="puzzle" /> with <paramref name="image" /> (none for null), and opens the window when it is
    ///     closed. The window disposes an image that it owns when the puzzle ends.
    /// </summary>
    public void ShowPuzzle(DialoguePuzzle puzzle, Texture2D? image, bool ownsImage)
    {
        Unfocus();
        Puzzle = puzzle;
        SetTitle(puzzle.Title);
        Text.Portrait.SetPortrait(null, false);
        PuzzleImage.SetPortrait(image, ownsImage);
        PuzzleImage.Visible = true;

        Choices = puzzle.Options.Select(option => new DialogueChoice(option)).ToList();
        Options.Visible = true;
        Options.SetItems(Choices);
        Options.SetSelectedIndex(-1);
        ArrowsPressed.Clear();

        Prompt.Visible = false;
        ProtectedPrompt.Visible = false;
        Previous.Visible = false;
        Next.Visible = false;

        OkButton.SetEnabled(false);
        SetBottomBarActions(OkButton, CancelButton);

        LayoutContent();
        Text.Show(puzzle.Text);

        ShowOrRaise();
    }

    /// <summary>Hides the window with no close event: the server ended the dialogue, or another window takes it.</summary>
    public override void Hide()
    {
        if (!Visible)
            return;

        Unfocus();
        Text.Portrait.SetPortrait(null, false);
        EndPuzzle();
        base.Hide();
    }

    //X, Escape, Close and Cancel: the player closes the dialogue, or answers the puzzle with no option
    protected override void CloseByPlayer()
    {
        if (!Visible)
            return;

        var puzzle = Puzzle is not null;
        Hide();

        if (puzzle)
            PuzzleAnswered?.Invoke(null);
        else
            CloseRequested?.Invoke();
    }

    public override void Dispose()
    {
        Unfocus();
        EndPuzzle();
        base.Dispose();
    }

    //the text takes the height that the state leaves; the options, the prompt or the Protected prompt are under it, and
    //the puzzle's image is over it
    protected override void LayoutContent()
    {
        var content = ContentBounds;
        UIElement? under = Options.Visible ? Options : Prompt.Visible ? Prompt : ProtectedPrompt.Visible ? ProtectedPrompt : null;
        var underTop = under is { } shown ? content.Bottom - shown.Height : content.Bottom + GAP;
        var textTop = Puzzle is not null ? content.Y + PUZZLE_IMAGE_H + GAP : content.Y;

        PuzzleImage.SetBounds(new Rectangle(content.X, content.Y, content.Width, PUZZLE_IMAGE_H));
        Text.Layout(new Rectangle(content.X, textTop, content.Width, Math.Max(0, underTop - GAP - textTop)));

        Options.X = content.X;
        Options.Y = underTop;
        Prompt.SetBounds(new Rectangle(content.X, underTop, content.Width, DialoguePrompt.HEIGHT));
        ProtectedPrompt.SetBounds(new Rectangle(content.X, underTop, content.Width, DialogueProtectedPrompt.HEIGHT));

        Previous.X = content.X;
        Previous.Y = BarButtonY + (BAR_BUTTON_H - PAGE_H) / 2;
        Next.X = Previous.X + PAGE_W + GAP;
        Next.Y = Previous.Y;
    }

    public override void Update(GameTime gameTime)
    {
        if (Visible)
        {
            Text.Rewrap();
            RefreshPages();
        }

        base.Update(gameTime);
    }

    public override void OnKeyDown(KeyDownEvent e)
    {
        //Alt+Enter changes the window size
        var enter = (e.Key == Keys.Enter) && !e.Alt;

        //Space is the assail key: a key that was down before the dialogue came, or before its options, answers nothing
        if ((enter || (e.Key == Keys.Space)) && (e.IsHeldFromElsewhere || (e.IsRepeat && (Dialogue.State == NpcDialogueState.Options))))
        {
            e.Handled = true;

            return;
        }

        if (e.Key is Keys.Up or Keys.Down && (e.Modifiers == KeyModifiers.None) && Options.Visible && (Choices.Count > 0))
        {
            //a key that was down before these options came does not move through them
            if (!e.IsRepeat)
                ArrowsPressed.Add(e.Key);

            if (ArrowsPressed.Contains(e.Key) && !e.IsHeldFromElsewhere)
                MoveOption(e.Key == Keys.Up ? -1 : 1);

            e.Handled = true;

            return;
        }

        if (Puzzle is not null)
        {
            if (enter)
            {
                AnswerPuzzle();
                e.Handled = true;

                return;
            }

            //Escape answers with no option; every other key goes on
            base.OnKeyDown(e);

            return;
        }

        if ((Dialogue.State is NpcDialogueState.Prompt or NpcDialogueState.Protected) && enter)
        {
            Submit();
            e.Handled = true;

            return;
        }

        if ((Dialogue.State == NpcDialogueState.Text) && (enter || (e.Key == Keys.Space)))
        {
            if (Next.Enabled)
                NextRequested?.Invoke();
            else if (!Dialogue.Waiting)
                CloseByPlayer();

            e.Handled = true;

            return;
        }

        //Enter and Space pick the option with the key focus; while a reply waits they do nothing
        if ((Dialogue.State == NpcDialogueState.Options) && (enter || (e.Key == Keys.Space)))
        {
            if (TakesOption)
                PickChoice(Options.SelectedIndex);

            e.Handled = true;

            return;
        }

        //Escape closes; every other key goes on
        base.OnKeyDown(e);
    }

    //the wheel scrolls the options under the pointer, else the text
    public override void OnMouseScroll(MouseScrollEvent e)
    {
        if (Options.Visible && Options.ContainsPoint(e.ScreenX, e.ScreenY))
            Options.OnMouseScroll(e);
        else
            Text.Scroll.OnMouseScroll(e);

        e.Handled = true;
    }

    private void Unfocus()
    {
        Prompt.Field.IsFocused = false;
        ProtectedPrompt.IdField.IsFocused = false;
        ProtectedPrompt.PasswordField.IsFocused = false;
    }

    //runs each frame, so a button changes only when its state changes: a change sets its label colour again
    private void RefreshPages()
    {
        SetEnabledIfChanged(Previous, Dialogue.HasPrevious && !Dialogue.Waiting);
        SetEnabledIfChanged(Next, Dialogue.HasNext && !Dialogue.Waiting);
    }

    private static void SetEnabledIfChanged(TextButton button, bool enabled)
    {
        if (button.Enabled != enabled)
            button.SetEnabled(enabled);
    }

    //the puzzle ends: its image goes, and OK is enabled again for the prompts
    private void EndPuzzle()
    {
        if (Puzzle is null)
            return;

        Puzzle = null;
        PuzzleImage.SetPortrait(null, false);
        PuzzleImage.Visible = false;
        OkButton.SetEnabled(true);
    }

    //OK of the puzzle: the selected option answers it
    private void AnswerPuzzle()
    {
        var index = Options.SelectedIndex;

        if ((Puzzle is null) || (index < 0) || (index >= Choices.Count))
            return;

        Hide();
        PuzzleAnswered?.Invoke(index);
    }

    //the options wrap at the ends, as the entries of a PopupMenu
    private void MoveOption(int step)
    {
        if (!TakesOption)
            return;

        var from = (Options.SelectedIndex < 0) && (step < 0) ? 0 : Options.SelectedIndex;
        var index = (from + step + Choices.Count) % Choices.Count;
        Options.SetSelectedIndex(index);
        Options.EnsureVisible(index);

        if (Puzzle is not null)
            OkButton.SetEnabled(true);
    }

    private void PickChoice(int index)
    {
        //a click on a puzzle's option selects it, and OK answers
        if (Puzzle is not null)
        {
            OkButton.SetEnabled((index >= 0) && (index < Choices.Count));

            return;
        }

        if ((index >= 0) && (index < Choices.Count))
            OptionPicked?.Invoke(index);
    }

    //the text goes trimmed, and an empty answer does not go: the field stays for the player
    private void Submit()
    {
        if (Puzzle is not null)
        {
            AnswerPuzzle();

            return;
        }

        if (Dialogue.State == NpcDialogueState.Protected)
        {
            var id = ProtectedPrompt.IdField.Text.Trim();
            var password = ProtectedPrompt.PasswordField.Text.Trim();

            if ((id.Length > 0) && (password.Length > 0))
                ProtectedSubmitted?.Invoke(id, password);
        } else if (Dialogue.State == NpcDialogueState.Prompt)
        {
            var text = Prompt.Field.Text.Trim();

            if (text.Length > 0)
                TextSubmitted?.Invoke(text);
        }
    }

    /// <summary>A text field of the Dialogue window on an <see cref="InputSlotPane" />, in the theme's input roles.</summary>
    internal static (InputSlotPane Pane, UITextBox Field) NewField(string name, bool masked = false, int maxLength = byte.MaxValue)
    {
        var field = new UITextBox
        {
            Name = name,
            IsMasked = masked,
            MaxLength = maxLength,
            IsTabStop = true,
            FocusedBackgroundColor = DialogPalette.InputFocus
        };
        field.SetForegroundRole(ThemeRoles.InputText);

        var pane = new InputSlotPane { Name = $"{name}_field" };
        pane.AddChild(field);

        return (pane, field);
    }
}

/// <summary>
///     The prompt of the Dialogue window: the caption that the script gives, the text field, and the epilog at the right of
///     the field (a Speak dialogue says the caption, the text and the epilog).
/// </summary>
internal sealed class DialoguePrompt : UIPanel
{
    public const int HEIGHT = CAPTION_H + GAP + FIELD_H;

    private const int CAPTION_H = 14;
    private const int FIELD_H = 18;
    private const int GAP = 2;
    private const int EPILOG_GAP = 4;

    private readonly UILabel Caption = HudText.Label("caption", ThemeRoles.Text);
    private readonly UILabel Epilog = HudText.Label("epilog", ThemeRoles.Text);
    private readonly InputSlotPane FieldPane;

    public DialoguePrompt()
    {
        (FieldPane, Field) = DialogueWindowControl.NewField("text");
        AddChild(Caption);
        AddChild(FieldPane);
        AddChild(Epilog);
    }

    /// <summary>The text field.</summary>
    public UITextBox Field { get; }

    /// <summary>The caption that shows. Internal for the tests.</summary>
    internal string CaptionText => Caption.Text;

    /// <summary>
    ///     Shows the caption and the epilog, and a new empty field that takes <paramref name="maxLength" /> characters; 0
    ///     takes 255, as in the classic panel.
    /// </summary>
    public void Show(string caption, string epilog, int maxLength)
    {
        Caption.Text = caption;
        Epilog.Text = epilog;
        Field.ResetText();
        Field.MaxLength = maxLength > 0 ? maxLength : byte.MaxValue;
        Layout();
    }

    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);
        Layout();
    }

    //the epilog takes its width at the right of the field, at most a third of the prompt
    private void Layout()
    {
        var epilogWidth = Epilog.Text.Length > 0 ? Math.Min(Width / 3, Epilog.MeasureText(Epilog.Text) + EPILOG_GAP) : 0;

        Caption.SetBounds(new Rectangle(0, 0, Width, CAPTION_H));
        FieldPane.SetBounds(new Rectangle(0, CAPTION_H + GAP, Width - epilogWidth, FIELD_H));
        Field.SetBounds(new Rectangle(0, 0, FieldPane.Width, FIELD_H));
        Epilog.SetBounds(new Rectangle(Width - epilogWidth + EPILOG_GAP, CAPTION_H + GAP, Math.Max(0, epilogWidth - EPILOG_GAP), FIELD_H));
    }
}

/// <summary>The Protected prompt of the Dialogue window: an ID field and a masked password field. Tab goes between them.</summary>
internal sealed class DialogueProtectedPrompt : UIPanel
{
    public const int HEIGHT = 2 * FIELD_H + GAP;

    private const int FIELD_H = 18;
    private const int GAP = 4;
    private const int LABEL_W = 60;

    private readonly UILabel IdLabel = HudText.Label("id_label", ThemeRoles.Text);
    private readonly UILabel PasswordLabel = HudText.Label("password_label", ThemeRoles.Text);
    private readonly InputSlotPane IdPane;
    private readonly InputSlotPane PasswordPane;

    public DialogueProtectedPrompt()
    {
        IdLabel.Text = "ID";
        PasswordLabel.Text = "Password";
        (IdPane, IdField) = DialogueWindowControl.NewField("id", maxLength: DialogueWindowControl.PROTECTED_FIELD_LENGTH);
        (PasswordPane, PasswordField) = DialogueWindowControl.NewField("password", masked: true, DialogueWindowControl.PROTECTED_FIELD_LENGTH);

        AddChild(IdLabel);
        AddChild(IdPane);
        AddChild(PasswordLabel);
        AddChild(PasswordPane);
    }

    public UITextBox IdField { get; }
    public UITextBox PasswordField { get; }

    /// <summary>Empties both fields, as new fields: no undo to the last text, and no selection.</summary>
    public void Clear()
    {
        IdField.ResetText();
        PasswordField.ResetText();
    }

    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);

        PlaceRow(IdLabel, IdPane, IdField, 0);
        PlaceRow(PasswordLabel, PasswordPane, PasswordField, FIELD_H + GAP);
    }

    private void PlaceRow(UILabel label, InputSlotPane pane, UITextBox field, int y)
    {
        label.SetBounds(new Rectangle(0, y, LABEL_W, FIELD_H));
        pane.SetBounds(new Rectangle(LABEL_W, y, Math.Max(0, Width - LABEL_W), FIELD_H));
        field.SetBounds(new Rectangle(0, 0, pane.Width, FIELD_H));
    }
}

/// <summary>
///     A row of the options of the Dialogue window: a <see cref="BorderedLabel" />, so it looks like a button, and its
///     clicks go on to the list, which selects and picks. The selected row shows the pressed look in a puzzle, and the key
///     focus in a menu. It is 1 px shorter than the row pitch, so the borders of two rows do not touch.
/// </summary>
internal sealed class DialogueChoiceRow : BorderedLabel
{
    public DialogueChoiceRow(int width)
        : base(ButtonTier.Normal)
    {
        Width = width;
        Visible = false;
    }

    /// <summary>True while the pointer is on the row. Internal for the tests.</summary>
    internal bool ShowsHover => Hovered;

    /// <summary>True while the row is selected. Internal for the tests.</summary>
    internal bool ShowsSelected => Selected;

    public void Bind(VirtualRow<DialogueChoice> row, bool inPuzzle)
    {
        Visible = row.Kind == VirtualRowKind.Item;
        var selected = Visible && row.Selected;
        Selected = selected && inPuzzle;
        HasKeyFocus = selected && !inPuzzle;
        Text = Visible ? row.Item.Text : string.Empty;
    }
}
