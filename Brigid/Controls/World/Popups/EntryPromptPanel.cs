#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.World.Popups;

/// <summary>
///     Base for the prompts of one field (BRIG-122, the layout of BRIG-203): a <see cref="CenteredModalPanel" /> with the
///     <see cref="ModalFrame.TitleRow" /> frame, a question, one text field on an <see cref="InputSlotPane" />, and OK and
///     Cancel at the bottom right. It has one size under any theme. <see cref="AmountPromptPanel" /> asks for an amount and
///     <see cref="SpellPromptControl" /> for the text of a spell.
///     <para>
///         OK is disabled, and Enter does nothing, while the prompt does not take the text of the field
///         (<see cref="Takes" />). Cancel, X and Escape hide the prompt and raise <see cref="OnCancel" />;
///         <see cref="Hide" /> hides it with no cancel. Each close raises the base <see cref="CenteredModalPanel.OnClose" />
///         once. A caller centres the prompt with <see cref="CenteredModalPanel.SetViewportBounds" /> before it shows it.
///     </para>
///     <para>
///         A question of one line keeps the 84 px height. A longer question (a text of the server) wraps, and the prompt
///         grows to fit it, up to the height of its viewport. A question that is still longer shows a scroll bar, and the
///         wheel scrolls it.
///     </para>
/// </summary>
public abstract class EntryPromptPanel : CenteredModalPanel
{
    private const int ACTION_W = 44;
    private const int GAP = 4;
    private const int PROMPT_H = 14;
    private const int FIELD_H = 18;

    private readonly ScrollView Question;
    private readonly UILabel Prompt;
    private readonly InputSlotPane FieldPane;
    private readonly FontGenerationStamp Fitted = new();

    /// <summary>The text field. Internal for the tests.</summary>
    protected internal UITextBox Field { get; }

    public TextButton OkButton { get; }
    public TextButton CancelButton { get; }

    /// <summary>Raised when the player closes the prompt with no answer.</summary>
    public event Action? OnCancel;

    /// <param name="name">The panel name, <c>[a-z0-9_]</c>.</param>
    /// <param name="title">The text of the title row.</param>
    /// <param name="prompt">The question above the field.</param>
    /// <param name="width">The width of the prompt.</param>
    /// <param name="fieldName">The name of the field, <c>[a-z0-9_]</c>.</param>
    protected EntryPromptPanel(string name, string title, string prompt, int width, string fieldName)
        //SetContentHeight sets the height
        : base(title, width, 0, ModalFrame.TitleRow)
    {
        Name = name;
        IsModal = true;

        //X closes as Cancel does; OK sits left of Cancel
        CancelButton = AddBottomBarButton("Cancel", ACTION_W, CloseByPlayer, "cancel");
        OkButton = AddBottomBarButton("OK", ACTION_W, TryConfirm, "ok");
        OkButton.SetEnabled(false);

        Prompt = new UILabel
        {
            Name = "prompt",
            Text = prompt,
            Height = PROMPT_H,
            WordWrap = true,
            IsHitTestVisible = false
        };
        Prompt.SetForegroundRole(ThemeRoles.Text);

        Question = new ScrollView { Name = "question" };
        Question.AddChild(Prompt);
        Question.SetSource(new LabelScrollSource(Prompt));
        AddChild(Question);

        FieldPane = new InputSlotPane { Name = "field" };

        Field = new UITextBox
        {
            Name = fieldName,
            X = 0,
            Y = 0,
            Height = FIELD_H,
            FocusedBackgroundColor = DialogPalette.InputFocus
        };
        Field.SetForegroundRole(ThemeRoles.InputText);
        FieldPane.AddChild(Field);
        AddChild(FieldPane);

        LayoutContent();
    }

    /// <summary>The question above the field. Internal for the tests.</summary>
    internal string PromptText => Prompt.Text;

    /// <summary>Sets the title and the question, for a prompt whose text names its action.</summary>
    protected void SetText(string title, string prompt)
    {
        SetTitle(title);
        Prompt.Text = prompt;
        LayoutContent();
    }

    //the question above the field, both the width of the content area; the height fits the wrapped question, up to the
    //room that the viewport leaves, and a longer question scrolls beside its bar
    protected override void LayoutContent()
    {
        var content = ContentBounds;
        var chrome = ContentTop + (Height - BottomBarTop);
        var maxLines = Math.Max(1, (ViewportBounds.Height - chrome - GAP - FIELD_H) / TextRenderer.CHAR_HEIGHT);

        var lines = WrapQuestion(content.Width);
        Question.Bar.Visible = lines > maxLines;

        if (Question.Bar.Visible)
            WrapQuestion(content.Width - ScrollBarControl.DEFAULT_WIDTH);

        Fitted.Mark();

        //a wrapped label draws from its top, so one line sits at the centre of its 14 px row by its place
        var textHeight = Math.Min(lines, maxLines) * TextRenderer.CHAR_HEIGHT;
        var promptHeight = Math.Max(PROMPT_H, textHeight);
        Question.SetBounds(new Rectangle(content.X, content.Y + (promptHeight - textHeight) / 2, content.Width, textHeight));
        Prompt.SetBounds(new Rectangle(0, 0, Question.ContentWidth, textHeight));
        Question.Sync();
        Question.ScrollToStart();
        SetContentHeight(promptHeight + GAP + FIELD_H);

        FieldPane.X = content.X;
        FieldPane.Y = content.Y + promptHeight + GAP;
        FieldPane.Width = content.Width;
        FieldPane.Height = FIELD_H;
        Field.Width = content.Width;
    }

    //wraps the question at width, for a new width or a new FontEngine generation; returns its number of lines
    private int WrapQuestion(int width)
    {
        Prompt.Width = width;
        Prompt.Text = Prompt.Text;

        return Math.Max(1, Prompt.ContentHeight / TextRenderer.CHAR_HEIGHT);
    }

    protected override void OnViewportChanged() => LayoutContent();

    //the wheel scrolls a question that is longer than the prompt, from anywhere on the prompt
    public override void OnMouseScroll(MouseScrollEvent e)
    {
        Question.OnMouseScroll(e);
        e.Handled = true;
    }

    /// <summary>Shows the prompt with an empty field and the cursor in it.</summary>
    public override void Show()
    {
        if (Visible)
            return;

        Field.ResetText();
        OkButton.SetEnabled(false);

        base.Show();
        Field.IsFocused = true;
    }

    public override void Hide()
    {
        if (!Visible)
            return;

        base.Hide();
        Field.IsFocused = false;
    }

    //Cancel, X and Escape: the player gives no answer
    protected override void CloseByPlayer()
    {
        if (!Visible)
            return;

        Cancel();
    }

    public override void Update(GameTime gameTime)
    {
        if (Visible)
        {
            if (Fitted.Changed)
                LayoutContent();

            var takes = Takes(Field.Text);

            if (OkButton.Enabled != takes)
                OkButton.SetEnabled(takes);
        }

        base.Update(gameTime);
    }

    /// <summary>True when the prompt can confirm <paramref name="text" />: OK is enabled.</summary>
    protected abstract bool Takes(string text);

    /// <summary>The player confirms the text of the field, which the prompt takes. The prompt hides itself here.</summary>
    protected abstract void Confirm(string text);

    /// <summary>Hides the prompt and raises <see cref="OnCancel" />.</summary>
    protected void Cancel()
    {
        Hide();
        OnCancel?.Invoke();
    }

    private void TryConfirm()
    {
        if (Takes(Field.Text))
            Confirm(Field.Text);
    }

    /// <summary>
    ///     The keys that the prompt and its field pass on to the screen (<see cref="UITextBox.PassesKey" />): true passes
    ///     the key. Null takes every key.
    /// </summary>
    public Func<KeyDownEvent, bool>? PassesKey
    {
        get => Field.PassesKey;
        set => Field.PassesKey = value;
    }

    public override void OnKeyDown(KeyDownEvent e)
    {
        if (PassesKey?.Invoke(e) == true)
            return;

        //Alt+Enter changes the window size; it must not confirm the prompt
        if ((e.Key == Keys.Enter) && !e.Alt)
        {
            //a held Enter acts once: a repeat would cast a refused spell when its cooldown ends
            if (!e.IsRepeat)
                TryConfirm();

            e.Handled = true;

            return;
        }

        //Escape hides the prompt, and the base takes every other key
        base.OnKeyDown(e);
    }
}
