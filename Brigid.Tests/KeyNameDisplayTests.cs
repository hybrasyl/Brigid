using Brigid.Controls.Components;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Controls.World.Popups;
using Brigid.Controls.World.Popups.Options;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Systems;
using Brigid.Systems.Keybinds;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace Brigid.Tests;

// An open display that names keys names them again when the player changes the keyboard layout (BRIG-83) or a key (BRIG-42).
[Collection("FontEngine")]
public sealed class KeyNameDisplayTests : IDisposable
{
    private readonly List<UIElement> Owned = [];

    public KeyNameDisplayTests()
    {
        FontEngine.Initialize(0);
        Keybinds.ResetAll();
    }

    public void Dispose()
    {
        KeyLabels.SetLayoutForTests(null);
        Keybinds.ResetAll();

        foreach (var owned in Owned)
            owned.Dispose();
    }

    private T Own<T>(T element) where T : UIElement
    {
        Owned.Add(element);

        return element;
    }

    //Y and Z change places, and the key of minus shows ß
    private static void ChangeToQwertz()
        => KeyLabels.SetLayoutForTests(
            key => key switch
            {
                Keys.Y        => 'z',
                Keys.Z        => 'y',
                Keys.OemMinus => 0xDF,
                _             => KeyLabels.UsKeycode(key)
            });

    private static IEnumerable<UIElement> All(UIElement element)
        => element is UIPanel panel ? panel.Children.SelectMany(All).Prepend(element) : [element];

    private static List<string> TextsOf(UIElement element)
        => All(element).OfType<UILabel>().Where(label => label.Visible).Select(label => label.Text).ToList();

    //the Emotes menu on its first group, Ctrl
    private EmoteMenu OpenCtrlEmotes(out UIPanel anchor)
    {
        var root = Own(new UIPanel { Name = "root", Width = 640, Height = 480 });
        anchor = new UIPanel { Name = "anchor", X = 100, Y = 400, Width = 20, Height = 16 };
        var menu = new EmoteMenu();
        root.AddChild(anchor);
        root.AddChild(menu);

        menu.ShowGroups(anchor, _ => { });
        menu.OnKeyDown(new KeyDownEvent { Key = Keys.Down });
        menu.OnKeyDown(new KeyDownEvent { Key = Keys.Enter });

        return menu;
    }

    [Fact]
    public void TheEmoteMenuShowsAChangedKey()
    {
        var menu = OpenCtrlEmotes(out _);
        Assert.Contains("Smile   Ctrl+1", TextsOf(menu));

        Keybinds.SetBinding(CommandId.Emote_Smile, new KeyChord(Keys.U));
        Keybinds.SetBinding(CommandId.Emote_Cry, new KeyChord(Keys.None));
        menu.Update(new GameTime());

        Assert.Contains("Smile   U", TextsOf(menu));
        Assert.Contains("Cry", TextsOf(menu));
        menu.Hide();
    }

    [Fact]
    public void TheEmoteMenuNamesItsKeysAgain()
    {
        var menu = OpenCtrlEmotes(out var anchor);
        Assert.Contains(TextsOf(menu), text => text.EndsWith("Ctrl+-", StringComparison.Ordinal));

        menu.OnKeyDown(new KeyDownEvent { Key = Keys.Down });
        menu.OnKeyDown(new KeyDownEvent { Key = Keys.Down });
        ChangeToQwertz();
        menu.Update(new GameTime());

        Assert.True(menu.Visible);
        Assert.Equal(1, menu.SelectedIndex);
        Assert.Contains(TextsOf(menu), text => text.EndsWith("Ctrl+ß", StringComparison.Ordinal));

        //the groups name no key of the layout, so they stay
        menu.Hide();
        menu.ShowGroups(anchor, _ => { });
        KeyLabels.SetLayoutForTests(null);
        menu.Update(new GameTime());
        Assert.Contains("Emotes", TextsOf(menu));
    }

    [Fact]
    public void TheCapturedKeyIsNamedAgain()
    {
        var capture = Own(new KeybindCaptureControl());
        capture.Show(CommandId.World_GroupPanel, ChordSlot.Primary);
        capture.OnKeyDown(new KeyDownEvent { Key = Keys.Z });
        Assert.Contains("Z", TextsOf(capture));

        ChangeToQwertz();
        capture.Update(new GameTime());

        Assert.Contains("Y", TextsOf(capture));
        Assert.DoesNotContain("Z", TextsOf(capture));
        capture.Hide();
    }

    //review of #97: a text command on a bare letter takes that letter from the player's typing, also in a password
    [Theory]
    [InlineData(CommandId.Editor_Cut, Keys.K, KeyModifiers.None, true)]
    [InlineData(CommandId.Editor_Cut, Keys.K, KeyModifiers.Shift, true)]
    [InlineData(CommandId.Editor_Cut, Keys.Space, KeyModifiers.None, true)]
    [InlineData(CommandId.Editor_Cut, Keys.OemComma, KeyModifiers.None, true)]
    [InlineData(CommandId.Editor_Cut, Keys.K, KeyModifiers.Ctrl | KeyModifiers.Meta, false)]
    [InlineData(CommandId.Editor_Cut, Keys.F8, KeyModifiers.None, false)]
    [InlineData(CommandId.World_GroupPanel, Keys.K, KeyModifiers.None, false)]
    public void ACaptureWarnsOfALetterThatCanNotBeTyped(CommandId command, Keys key, KeyModifiers modifiers, bool warns)
    {
        var capture = Own(new KeybindCaptureControl());
        capture.Show(command, ChordSlot.Primary);
        capture.OnKeyDown(new KeyDownEvent { Key = key, LabelKey = key, Modifiers = modifiers });

        Assert.Equal(warns, TextsOf(capture).Any(text => text.Contains("not type this key", StringComparison.Ordinal)));
        capture.Hide();
    }

    [Fact]
    public void TheKeybindRowsNameTheirKeysAgain()
    {
        var tab = Own(new KeybindsTabControl(new Rectangle(0, 0, 400, 2000)));
        tab.BindRowsNow();
        var before = ButtonTexts(tab);

        ChangeToQwertz();
        tab.Update(new GameTime());
        tab.BindRowsNow();
        var after = ButtonTexts(tab);

        //the group key (the place of Y) and the alternate of a step to the left (the place of Z) change their names
        Assert.Equal(before.Count(text => text == "Y"), after.Count(text => text == "Z"));
        Assert.Equal(before.Count(text => text == "Z"), after.Count(text => text == "Y"));
        Assert.Contains("Y", before);
        Assert.NotEqual(before, after);
    }

    private static List<string> ButtonTexts(UIElement element) => All(element).OfType<Controls.Generic.TextButton>().Select(button => button.Text).ToList();

    [Fact]
    public void TheHelpTopicNamesItsKeysAgainAtThePlaceOfTheReader()
    {
        var topic = new HelpTopic(
            "Controls",
            "Keys",
            () => string.Join("\n\n", Enumerable.Repeat($"Group is {KeybindCatalog.KeyText(CommandId.World_GroupPanel)}.", 60)));

        var window = Own(new HelpWindowControl([topic]));
        window.SetBounds(new Rectangle(0, 0, 500, 200));
        window.ShowAgain();
        window.TopicView.ScrollByKey(Keys.PageDown);
        var place = window.TopicView.ScrollY;
        Assert.True(place > 0);

        window.Search.Text = "Group is Z";
        window.Update(new GameTime());
        Assert.True(window.NoMatchShown);

        ChangeToQwertz();
        window.Update(new GameTime());

        Assert.False(window.NoMatchShown);
        Assert.Contains(window.TopicView.Block.Layout!.Spans, span => span.Text.Contains('Z'));
        Assert.Equal(place, window.TopicView.ScrollY);
    }
}
