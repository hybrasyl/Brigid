#region
using Brigid.Controls.Components;
using Brigid.Networking;
using Brigid.Systems;
using Chaos.DarkAges.Definitions;
#endregion

namespace Brigid.Controls.World.Popups;

/// <summary>
///     The prompt of a spell that asks for a text or for numbers (BRIG-195), on every HUD: the title is the spell, and the
///     question is the prompt text of its book slot. OK and Enter hide it and raise <see cref="OnConfirm" /> with the bytes
///     of <see cref="SpellArgs" />. A text that cannot go now stays in the field, and a line under the question says why: a
///     letter that the wire cannot send, a text that is too long on the wire, or a cooldown that started or a spell that
///     left its slot since the prompt opened (<see cref="BlockOf" />). A cancel casts nothing.
/// </summary>
public sealed class SpellPromptControl : EntryPromptPanel
{
    private const int PANEL_W = 300;

    internal const string COOLDOWN_NOTICE = "The spell is on cooldown.";
    internal const string GONE_NOTICE = "The spell is not in its slot now.";

    private SpellCast? Spell;

    /// <param name="blockOf">Why the spell cannot cast now.</param>
    public SpellPromptControl(Func<SpellCast, CastBlock> blockOf)
        : base("spellprompt", string.Empty, string.Empty, PANEL_W, "text")
    {
        BlockOf = blockOf;
        Field.MaxLength = SpellArgs.MAX_TEXT;
        Field.PasteMaxLength = UITextBox.WHOLE_PASTE;

        //a color code goes to the server as it is, so the field shows it
        Field.ColorCodesEnabled = false;
    }

    private readonly Func<SpellCast, CastBlock> BlockOf;

    /// <summary>Raised when the player confirms. The parameters are the spell and the bytes that it sends after its slot.</summary>
    public event Action<SpellCast, byte[]>? OnConfirm;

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
            0         => question ?? "Enter the text.",
            1         => question ?? "Enter a number.",
            var count => $"{question ?? "Enter the numbers."}\n({count} numbers, with a comma between them)"
        };
    }

    //a text that cannot be sent keeps OK enabled, because OK then says why
    protected override bool Takes(string text)
        => (text.Length > 0)
           && Spell is { } spell
           && ((spell.SpellType == SpellType.Prompt) || SpellArgs.Of(spell.SpellType, text) is not null);

    protected override void Confirm(string text)
    {
        if (Spell is not { } spell)
            return;

        if (SpellArgs.Of(spell.SpellType, text) is not { } args)
        {
            Refuse(spell, WireText.Unsendable(text) is { Count: > 0 } letters
                ? WireText.UnsendableMessage(letters)
                : WireText.TooLongMessage(WireText.ExcessOf(text, SpellArgs.MAX_TEXT), text.Contains('…'), Field.IsPasteFull));

            return;
        }

        switch (BlockOf(spell))
        {
            case CastBlock.Cooldown:
                Refuse(spell, COOLDOWN_NOTICE);

                break;
            case CastBlock.Gone:
                Refuse(spell, GONE_NOTICE);

                break;
            default:
                Hide();
                OnConfirm?.Invoke(spell, args);

                break;
        }
    }

    //the prompt stays with its text, and says why under the question
    private void Refuse(SpellCast spell, string reason) => SetText(spell.AbilityName, $"{QuestionOf(spell)}\n{reason}");
}
