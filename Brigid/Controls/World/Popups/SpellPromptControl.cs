#region
using Brigid.Controls.Components;
using Brigid.Controls.World.Popups.Boards;
using Brigid.Networking;
using Brigid.Systems;
#endregion

namespace Brigid.Controls.World.Popups;

/// <summary>
///     The prompt of a spell that asks for a text or for numbers (BRIG-195), on every HUD: the title is the spell, and the
///     question is the prompt text of its book slot. OK and Enter hide it and raise <see cref="OnConfirm" /> with the bytes
///     of <see cref="SpellArgs" />. A text with a letter that the wire cannot send stays in the field, and a line under the
///     question names the letter. A cancel casts nothing.
/// </summary>
public sealed class SpellPromptControl : EntryPromptPanel
{
    private const int PANEL_W = 300;
    private const string QUESTION = "Enter the text.";

    private SpellCast? Spell;

    public SpellPromptControl()
        : base("spellprompt", string.Empty, QUESTION, PANEL_W, "text")
        => Field.MaxLength = SpellArgs.MAX_TEXT;

    /// <summary>Raised when the player confirms. The parameters are the spell and the bytes that it sends after its slot.</summary>
    public event Action<SpellCast, byte[]>? OnConfirm;

    /// <summary>The text field. Internal for the tests.</summary>
    internal UITextBox TextField => Field;

    /// <summary>Shows the prompt of <paramref name="spell" /> with an empty field, also while it shows for another spell.</summary>
    public void ShowFor(SpellCast spell)
    {
        Hide();
        Spell = spell;
        SetText(spell.AbilityName, QuestionOf(spell));
        Show();
    }

    private static string QuestionOf(SpellCast spell)
    {
        var question = string.IsNullOrWhiteSpace(spell.Prompt) ? null : spell.Prompt;

        return SpellArgs.NumbersOf(spell.SpellType) switch
        {
            0         => question ?? QUESTION,
            1         => question ?? "Enter a number.",
            var count => $"{question ?? "Enter the numbers."}\n({count} numbers, with a comma between them)"
        };
    }

    //a text with a letter that cannot be sent keeps OK enabled, because OK then names the letter
    protected override bool Takes(string text)
        => Spell is { } spell && (SpellArgs.NumbersOf(spell.SpellType) > 0 ? SpellArgs.Of(spell.SpellType, text) is not null : text.Length > 0);

    protected override void Confirm(string text)
    {
        if (Spell is not { } spell)
            return;

        if (SpellArgs.Of(spell.SpellType, text) is not { } args)
        {
            SetText(spell.AbilityName, $"{QuestionOf(spell)}\n{BoardText.UnsendableMessage(WireText.Unsendable(text))}");

            return;
        }

        Hide();
        OnConfirm?.Invoke(spell, args);
    }
}
