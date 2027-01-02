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
                new EmoteCommand(CommandId.Emote_Smile, BodyAnimation.Smile),
                new EmoteCommand(CommandId.Emote_Cry, BodyAnimation.Cry),
                new EmoteCommand(CommandId.Emote_Frown, BodyAnimation.Frown),
                new EmoteCommand(CommandId.Emote_Wink, BodyAnimation.Wink),
                new EmoteCommand(CommandId.Emote_Surprise, BodyAnimation.Surprise),
                new EmoteCommand(CommandId.Emote_Tongue, BodyAnimation.Tongue),
                new EmoteCommand(CommandId.Emote_Pleasant, BodyAnimation.Pleasant),
                new EmoteCommand(CommandId.Emote_Snore, BodyAnimation.Snore),
                new EmoteCommand(CommandId.Emote_Mouth, BodyAnimation.Mouth),
                new EmoteCommand(CommandId.Emote_BlowKiss, BodyAnimation.BlowKiss),
                new EmoteCommand(CommandId.Emote_Wave, BodyAnimation.Wave)
            ]),
        new(
            "Ctrl+Alt",
            [
                new EmoteCommand(CommandId.Emote_RockOn, BodyAnimation.RockOn),
                new EmoteCommand(CommandId.Emote_Peace, BodyAnimation.Peace),
                new EmoteCommand(CommandId.Emote_Stop, BodyAnimation.Stop),
                new EmoteCommand(CommandId.Emote_Ouch, BodyAnimation.Ouch),
                new EmoteCommand(CommandId.Emote_Impatient, BodyAnimation.Impatient),
                new EmoteCommand(CommandId.Emote_Shock, BodyAnimation.Shock),
                new EmoteCommand(CommandId.Emote_Pleasure, BodyAnimation.Pleasure),
                new EmoteCommand(CommandId.Emote_Love, BodyAnimation.Love),
                new EmoteCommand(CommandId.Emote_SweatDrop, BodyAnimation.SweatDrop),
                new EmoteCommand(CommandId.Emote_Whistle, BodyAnimation.Whistle),
                new EmoteCommand(CommandId.Emote_Irritation, BodyAnimation.Irritation)
            ]),
        new(
            "Alt",
            [
                new EmoteCommand(CommandId.Emote_Silly, BodyAnimation.Silly),
                new EmoteCommand(CommandId.Emote_Cute, BodyAnimation.Cute),
                new EmoteCommand(CommandId.Emote_Yelling, BodyAnimation.Yelling),
                new EmoteCommand(CommandId.Emote_Mischievous, BodyAnimation.Mischievous),
                new EmoteCommand(CommandId.Emote_Evil, BodyAnimation.Evil),
                new EmoteCommand(CommandId.Emote_Horror, BodyAnimation.Horror),
                new EmoteCommand(CommandId.Emote_PuppyDog, BodyAnimation.PuppyDog),
                new EmoteCommand(CommandId.Emote_StoneFaced, BodyAnimation.StoneFaced),
                new EmoteCommand(CommandId.Emote_Tears, BodyAnimation.Tears),
                new EmoteCommand(CommandId.Emote_FiredUp, BodyAnimation.FiredUp),
                new EmoteCommand(CommandId.Emote_Confused, BodyAnimation.Confused)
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
