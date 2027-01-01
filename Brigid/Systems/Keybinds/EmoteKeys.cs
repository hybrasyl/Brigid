#region
using System.Text.RegularExpressions;
using Chaos.DarkAges.Definitions;
#endregion

namespace Brigid.Systems.Keybinds;

/// <summary>An emote and the command that plays it.</summary>
public readonly record struct EmoteCommand(CommandId Id, BodyAnimation Emote)
{
    /// <summary>The words of the emote's name, for example "Blow Kiss".</summary>
    public string Name => EmoteKeys.NameOf(Emote);
}

/// <summary>A group of the emotes, named by the modifiers of its default keys.</summary>
public sealed record EmoteGroup(string Name, IReadOnlyList<EmoteCommand> Emotes);

/// <summary>
///     The emotes and their commands: 11 in each of the three groups. The default keys are Ctrl, Ctrl+Alt and Alt with the
///     number row but = (<see cref="Keybinds.Defaults" />), and the player can change each one (BRIG-42). The world screen
///     plays the emote of a key, and the Emotes menu of focused chat (BRIG-216) lists the same emotes with their names and
///     keys.
/// </summary>
public static partial class EmoteKeys
{
    /// <summary>The groups, in the order of the Emotes menu.</summary>
    public static readonly EmoteGroup[] Groups =
    [
        new(
            "Ctrl",
            [
                new(CommandId.Emote_Smile, BodyAnimation.Smile),
                new(CommandId.Emote_Cry, BodyAnimation.Cry),
                new(CommandId.Emote_Frown, BodyAnimation.Frown),
                new(CommandId.Emote_Wink, BodyAnimation.Wink),
                new(CommandId.Emote_Surprise, BodyAnimation.Surprise),
                new(CommandId.Emote_Tongue, BodyAnimation.Tongue),
                new(CommandId.Emote_Pleasant, BodyAnimation.Pleasant),
                new(CommandId.Emote_Snore, BodyAnimation.Snore),
                new(CommandId.Emote_Mouth, BodyAnimation.Mouth),
                new(CommandId.Emote_BlowKiss, BodyAnimation.BlowKiss),
                new(CommandId.Emote_Wave, BodyAnimation.Wave)
            ]),
        new(
            "Ctrl+Alt",
            [
                new(CommandId.Emote_RockOn, BodyAnimation.RockOn),
                new(CommandId.Emote_Peace, BodyAnimation.Peace),
                new(CommandId.Emote_Stop, BodyAnimation.Stop),
                new(CommandId.Emote_Ouch, BodyAnimation.Ouch),
                new(CommandId.Emote_Impatient, BodyAnimation.Impatient),
                new(CommandId.Emote_Shock, BodyAnimation.Shock),
                new(CommandId.Emote_Pleasure, BodyAnimation.Pleasure),
                new(CommandId.Emote_Love, BodyAnimation.Love),
                new(CommandId.Emote_SweatDrop, BodyAnimation.SweatDrop),
                new(CommandId.Emote_Whistle, BodyAnimation.Whistle),
                new(CommandId.Emote_Irritation, BodyAnimation.Irritation)
            ]),
        new(
            "Alt",
            [
                new(CommandId.Emote_Silly, BodyAnimation.Silly),
                new(CommandId.Emote_Cute, BodyAnimation.Cute),
                new(CommandId.Emote_Yelling, BodyAnimation.Yelling),
                new(CommandId.Emote_Mischievous, BodyAnimation.Mischievous),
                new(CommandId.Emote_Evil, BodyAnimation.Evil),
                new(CommandId.Emote_Horror, BodyAnimation.Horror),
                new(CommandId.Emote_PuppyDog, BodyAnimation.PuppyDog),
                new(CommandId.Emote_StoneFaced, BodyAnimation.StoneFaced),
                new(CommandId.Emote_Tears, BodyAnimation.Tears),
                new(CommandId.Emote_FiredUp, BodyAnimation.FiredUp),
                new(CommandId.Emote_Confused, BodyAnimation.Confused)
            ])
    ];

    /// <summary>Every emote, in the order of the groups.</summary>
    public static readonly EmoteCommand[] All = [.. Groups.SelectMany(static group => group.Emotes)];

    /// <summary>The emote whose key <paramref name="e" /> is, or null.</summary>
    public static BodyAnimation? Of(KeyEvent e)
    {
        foreach (var (id, emote) in All)
            if (Keybinds.Matches(e, id))
                return emote;

        return null;
    }

    /// <summary>The name of an emote: the words of its name, for example "Blow Kiss".</summary>
    public static string NameOf(BodyAnimation emote) => WordStart().Replace(emote.ToString(), " $1");

    [GeneratedRegex("(?<=[a-z])([A-Z])")]
    private static partial Regex WordStart();
}
