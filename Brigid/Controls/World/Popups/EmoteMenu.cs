#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Systems.Keybinds;
using Chaos.DarkAges.Definitions;
#endregion

namespace Brigid.Controls.World.Popups;

/// <summary>
///     The Emotes menu of focused chat (BRIG-216): the three groups of the emote keys (<see cref="EmoteKeys.Groups" />), and
///     a pick of a group shows the 11 emotes of the group, each with its key. A pick of an emote plays it as its key does. One
///     menu of all 33 emotes would not fit the height of the screen. The menu opens above its button, at the bottom of the
///     screen.
/// </summary>
public sealed class EmoteMenu : PopupMenu
{
    private UIElement? Anchor;
    private Action<BodyAnimation>? Play;

    public EmoteMenu()
        : base(EmoteKeys.NumberKeys.Length) => Name = "emote_menu";

    /// <summary>Shows the groups above <paramref name="anchor" />; a pick of an emote calls <paramref name="play" />.</summary>
    public void ShowGroups(UIElement anchor, Action<BodyAnimation> play)
    {
        Anchor = anchor;
        Play = play;
        ShowAbove("Emotes", EmoteKeys.Groups.Select(group => (group.Name, (Action)(() => ShowEmotes(group)))).ToList());
    }

    //the emotes of a group, with the key of each; the menu hides before it runs a pick, so it opens again here
    private void ShowEmotes(EmoteGroup group)
        => ShowAbove(
            group.Name,
            group.Emotes.Select((emote, index) => ($"{EmoteKeys.NameOf(emote)}   {EmoteKeys.KeyTextOf(group, index)}", (Action)(() => Play?.Invoke(emote)))).ToList());

    private void ShowAbove(string title, IReadOnlyList<(string Label, Action Callback)> entries)
    {
        if (Anchor is not { } anchor)
            return;

        //the menu is a child of the root, so its place is a screen place
        Show(anchor.ScreenX, anchor.ScreenY, title, entries);
        (X, Y) = TooltipPlacement.Above(anchor.ScreenBounds, Width, Height, 0);
    }
}
