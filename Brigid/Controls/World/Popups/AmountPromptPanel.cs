#region
using Brigid.Controls.Components;
using Brigid.Definitions;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Popups;

/// <summary>
///     Base for the amount prompts: an <see cref="EntryPromptPanel" /> of 210 by 84 with a number field.
///     <see cref="ItemAmountControl" /> and <see cref="GoldAmountControl" /> derive from it.
///     <para>
///         The field takes digits only. OK and Enter hide the prompt and raise <see cref="OnConfirm" /> with the amount,
///         when the amount is more than 0; an amount of 0 is a cancel. A prompt can have a largest amount (the item amount
///         of a trade goes in one byte): a larger amount that the player types shows as the largest amount in the field, so
///         the player sees what goes. An amount larger than <see cref="uint.MaxValue" /> becomes
///         <see cref="uint.MaxValue" />.
///     </para>
/// </summary>
public abstract class AmountPromptPanel : EntryPromptPanel
{
    public const int PANEL_W = 210;
    private readonly uint MaxAmount;

    /// <summary>The number field.</summary>
    public UITextBox AmountTextBox => Field;

    /// <summary>Raised when the player confirms an amount more than 0. The parameter is the amount.</summary>
    public event AmountConfirmedHandler? OnConfirm;

    /// <param name="name">The panel name, <c>[a-z0-9_]</c>.</param>
    /// <param name="title">The text of the title row.</param>
    /// <param name="prompt">The question above the field.</param>
    /// <param name="maxLength">The most digits that the field takes.</param>
    /// <param name="maxAmount">The largest amount that the prompt confirms.</param>
    protected AmountPromptPanel(string name, string title, string prompt, int maxLength, uint maxAmount = uint.MaxValue)
        : base(name, title, prompt, PANEL_W, "amount")
    {
        MaxAmount = maxAmount;
        Field.MaxLength = maxLength;
        Field.DigitsOnly = true;
    }

    protected override bool Takes(string text) => text.Length > 0;

    public override void Update(GameTime gameTime)
    {
        //a larger amount than the prompt takes shows as the largest amount
        if (Visible && (MaxAmount < uint.MaxValue) && ulong.TryParse(Field.Text, out var typed) && (typed > MaxAmount))
            Field.ResetText(MaxAmount.ToString(), cursorAtEnd: true);

        base.Update(gameTime);
    }

    protected override void Confirm(string text)
    {
        //the field takes digits only, so the parse fails only when the number is too large for a ulong
        var amount = ulong.TryParse(text, out var parsed) ? (uint)Math.Min(parsed, MaxAmount) : MaxAmount;

        //an amount of 0 asks for nothing, so it is a cancel: an NPC's text entry then ends, and does not wait
        if (amount == 0)
        {
            Cancel();

            return;
        }

        Hide();
        OnConfirm?.Invoke(amount);
    }
}
