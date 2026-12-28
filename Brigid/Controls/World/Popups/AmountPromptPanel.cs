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
///     Base for the amount prompts (BRIG-122, the layout of BRIG-203): a <see cref="CenteredModalPanel" /> of 210 by 84
///     with the <see cref="ModalFrame.TitleRow" /> frame, with a question, one number field on an <see cref="InputSlotPane" />, and OK and Cancel at the
///     bottom right. It has one size under any theme. <see cref="ItemAmountControl" /> and
///     <see cref="GoldAmountControl" /> derive from it.
///     <para>
///         The field takes digits only. OK is disabled, and Enter does nothing, while the field is empty. OK and Enter hide
///         the prompt and raise <see cref="OnConfirm" /> with the amount, when the amount is more than 0. A prompt can have a
///         largest amount (the item amount of a trade goes in one byte): a larger amount that the player types shows as the
///         largest amount in the field, so the player sees what goes. An amount larger than <see cref="uint.MaxValue" />
///         becomes <see cref="uint.MaxValue" />. Cancel, X, Escape and an amount of 0 hide it and raise
///         <see cref="OnCancel" />; <see cref="Hide" /> hides it with no cancel. Each close raises the base
///         <see cref="CenteredModalPanel.OnClose" /> once. A caller centres the prompt with
///         <see cref="CenteredModalPanel.SetViewportBounds" /> before it shows it.
///     </para>
///     <para>
///         A question of one line keeps the 84 px height. A longer question (the server's text of a gold entry) wraps, and
///         the prompt grows to fit it, up to the height of its viewport. A question that is still longer shows a scroll bar,
///         and the wheel scrolls it.
///     </para>
/// </summary>
public abstract class AmountPromptPanel : CenteredModalPanel
{
    public const int PANEL_W = 210;
    private const int ACTION_W = 44;
    private const int GAP = 4;
    private const int PROMPT_H = 14;
    private const int FIELD_H = 18;

    private readonly ScrollView Question;
    private readonly UILabel Prompt;
    private readonly InputSlotPane FieldPane;
    private readonly FontGenerationStamp Fitted = new();
    private readonly uint MaxAmount;

    /// <summary>The number field.</summary>
    public UITextBox AmountTextBox { get; }

    public TextButton OkButton { get; }
    public TextButton CancelButton { get; }

    /// <summary>Raised when the player confirms an amount more than 0. The parameter is the amount.</summary>
    public event AmountConfirmedHandler? OnConfirm;

    /// <summary>Raised when the player closes the prompt with no amount: Cancel, X, Escape, or OK with an amount of 0.</summary>
    public event Action? OnCancel;

    /// <param name="name">The panel name, <c>[a-z0-9_]</c>.</param>
    /// <param name="title">The text of the title row.</param>
    /// <param name="prompt">The question above the field.</param>
    /// <param name="maxLength">The most digits that the field takes.</param>
    /// <param name="maxAmount">The largest amount that the prompt confirms.</param>
    protected AmountPromptPanel(string name, string title, string prompt, int maxLength, uint maxAmount = uint.MaxValue)
        //SetContentHeight sets the height
        : base(title, PANEL_W, 0, ModalFrame.TitleRow)
    {
        Name = name;
        MaxAmount = maxAmount;
        IsModal = true;

        //X closes as Cancel does; OK sits left of Cancel
        CancelButton = AddBottomBarButton("Cancel", ACTION_W, CloseByPlayer, "cancel");
        OkButton = AddBottomBarButton("OK", ACTION_W, Confirm, "ok");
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

        AmountTextBox = new UITextBox
        {
            Name = "amount",
            X = 0,
            Y = 0,
            Height = FIELD_H,
            MaxLength = maxLength,
            DigitsOnly = true,
            FocusedBackgroundColor = DialogPalette.InputFocus
        };
        AmountTextBox.SetForegroundRole(ThemeRoles.InputText);
        FieldPane.AddChild(AmountTextBox);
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
        AmountTextBox.Width = content.Width;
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

        AmountTextBox.ResetText();
        OkButton.SetEnabled(false);

        base.Show();
        AmountTextBox.IsFocused = true;
    }

    public override void Hide()
    {
        if (!Visible)
            return;

        base.Hide();
        AmountTextBox.IsFocused = false;
    }

    //Cancel, X and Escape: the player gives no amount
    protected override void CloseByPlayer()
    {
        if (!Visible)
            return;

        Hide();
        OnCancel?.Invoke();
    }

    public override void Update(GameTime gameTime)
    {
        if (Visible)
        {
            if (Fitted.Changed)
                LayoutContent();

            //a larger amount than the prompt takes shows as the largest amount
            if ((MaxAmount < uint.MaxValue) && ulong.TryParse(AmountTextBox.Text, out var typed) && (typed > MaxAmount))
                AmountTextBox.ResetText(MaxAmount.ToString(), cursorAtEnd: true);

            var hasText = AmountTextBox.Text.Length > 0;

            if (OkButton.Enabled != hasText)
                OkButton.SetEnabled(hasText);
        }

        base.Update(gameTime);
    }

    private void Confirm()
    {
        var text = AmountTextBox.Text;

        //an empty field has nothing to confirm, as OK is disabled
        if (text.Length == 0)
            return;

        Hide();

        //the field takes digits only, so the parse fails only when the number is too large for a ulong
        var amount = ulong.TryParse(text, out var parsed) ? (uint)Math.Min(parsed, MaxAmount) : MaxAmount;

        //an amount of 0 asks for nothing, so it is a cancel: an NPC's text entry then ends, and does not wait
        if (amount > 0)
            OnConfirm?.Invoke(amount);
        else
            OnCancel?.Invoke();
    }

    /// <summary>
    ///     The keys that the prompt and its field pass on to the screen (<see cref="UITextBox.PassesKey" />): true passes
    ///     the key. Null takes every key.
    /// </summary>
    public Func<KeyDownEvent, bool>? PassesKey
    {
        get => AmountTextBox.PassesKey;
        set => AmountTextBox.PassesKey = value;
    }

    public override void OnKeyDown(KeyDownEvent e)
    {
        if (PassesKey?.Invoke(e) == true)
            return;

        //Alt+Enter changes the window size; it must not confirm the prompt
        if ((e.Key == Keys.Enter) && !e.Alt)
        {
            Confirm();
            e.Handled = true;

            return;
        }

        //Escape hides the prompt, and the base takes every other key
        base.OnKeyDown(e);
    }
}
