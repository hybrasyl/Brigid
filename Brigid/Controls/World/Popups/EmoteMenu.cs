#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Systems.Keybinds;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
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

    //the group whose emotes show with their keys, or null while the groups show
    private EmoteGroup? GroupShown;
    private readonly KeyLabelStamp KeysNamed = new();

    public EmoteMenu()
        : base(EmoteKeys.Groups.Max(static group => group.Emotes.Count)) => Name = "emote_menu";

    /// <summary>Shows the groups above <paramref name="anchor" />; a pick of an emote calls <paramref name="play" />.</summary>
    public void ShowGroups(UIElement anchor, Action<BodyAnimation> play)
    {
        Anchor = anchor;
        Play = play;
        GroupShown = null;
        ShowAbove("Emotes", EmoteKeys.Groups.Select(group => (group.Name, (Action)(() => ShowEmotes(group)))).ToList());
    }

    //the emotes of a group, with the key of each; the menu hides before it runs a pick, so it opens again here
    private void ShowEmotes(EmoteGroup group)
    {
        GroupShown = group;
        KeysNamed.Mark();

        ShowAbove(
            group.Name,
            group.Emotes.Select(emote => (LabelOf(emote), (Action)(() => Play?.Invoke(emote.Emote)))).ToList());
    }

    //the name and the key; an emote with no key shows its name
    private static string LabelOf(EmoteCommand emote) => KeybindCatalog.KeyText(emote.Id) is { } key ? $"{emote.Name}   {key}" : emote.Name;

    public override void Update(GameTime gameTime)
    {
        //a change of the keyboard layout or of a key names the keys of the open menu again
        if (Visible && GroupShown is { } group && KeysNamed.Changed)
        {
            var selected = SelectedIndex;
            ShowEmotes(group);
            SelectedIndex = selected;
        }

        base.Update(gameTime);
    }

    private void ShowAbove(string title, IReadOnlyList<(string Label, Action Callback)> entries)
    {
        if (Anchor is not { } anchor)
            return;

        //the menu is a child of the root, so its place is a screen place
        Show(anchor.ScreenX, anchor.ScreenY, title, entries);
        (X, Y) = TooltipPlacement.Above(anchor.ScreenBounds, Width, Height, 0);
    }
}
