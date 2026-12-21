#region
using System.Text.RegularExpressions;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Systems.Keybinds;

/// <summary>A group of the emote keys: its name, its modifiers, and the emote of each key of <see cref="EmoteKeys.NumberKeys" />.</summary>
public sealed record EmoteGroup(string Name, ChordMods Mods, IReadOnlyList<BodyAnimation> Emotes);

/// <summary>
///     The emotes of the emote keys: Ctrl, Ctrl+Alt and Alt with the number row but = (1 to 0 and −), 11 emotes in each of
///     the three groups. The world screen plays the emote of a key, and the Emotes menu of focused chat (BRIG-216) lists the
///     same emotes with their names and keys.
/// </summary>
public static partial class EmoteKeys
{
    /// <summary>The number row but =, which has no emote.</summary>
    public static readonly Keys[] NumberKeys = Keybinds.NumberRowKeys.Take(Keybinds.NumberRowKeys.Length - 1).ToArray();

    //the Ctrl keys: 9-17 then 21-22 (BodyAnimation has no 18-20); the Ctrl+Alt keys are 23-33 and the Alt keys 34-44
    private const int CTRL_ALT_FIRST = 23;
    private const int ALT_FIRST = 34;

    /// <summary>The groups of the emote keys, in the order of the Emotes menu.</summary>
    public static readonly EmoteGroup[] Groups =
    [
        new(
            "Ctrl",
            ChordMods.Ctrl,
            [
                BodyAnimation.Smile,
                BodyAnimation.Cry,
                BodyAnimation.Frown,
                BodyAnimation.Wink,
                BodyAnimation.Surprise,
                BodyAnimation.Tongue,
                BodyAnimation.Pleasant,
                BodyAnimation.Snore,
                BodyAnimation.Mouth,
                BodyAnimation.BlowKiss,
                BodyAnimation.Wave
            ]),
        new("Ctrl+Alt", ChordMods.Ctrl | ChordMods.Alt, Run(CTRL_ALT_FIRST)),
        new("Alt", ChordMods.Alt, Run(ALT_FIRST))
    ];

    /// <summary>
    ///     The emote of a key with Ctrl, Ctrl+Alt or Alt, or null for a key that is not an emote key. Another modifier (Shift,
    ///     Cmd) does not change the emote, as before.
    /// </summary>
    public static BodyAnimation? Of(Keys key, bool ctrl, bool alt)
    {
        var index = Array.IndexOf(NumberKeys, key);

        if ((index < 0) || (!ctrl && !alt))
            return null;

        var mods = (ctrl ? ChordMods.Ctrl : ChordMods.None) | (alt ? ChordMods.Alt : ChordMods.None);

        return Groups.Single(group => group.Mods == mods).Emotes[index];
    }

    /// <summary>The key of emote <paramref name="index" /> of <paramref name="group" />, for example <c>Ctrl+Alt+3</c>.</summary>
    public static string KeyTextOf(EmoteGroup group, int index) => KeybindCatalog.Format(new KeyChord(NumberKeys[index], group.Mods), KeyMatch.Position);

    /// <summary>The name of an emote: the words of its name, for example "Blow Kiss".</summary>
    public static string NameOf(BodyAnimation emote) => WordStart().Replace(emote.ToString(), " $1");

    //the emotes of a group whose values follow one another
    private static BodyAnimation[] Run(int first) => Enumerable.Range(first, NumberKeys.Length).Select(value => (BodyAnimation)value).ToArray();

    [GeneratedRegex("(?<=[a-z])([A-Z])")]
    private static partial Regex WordStart();
}
