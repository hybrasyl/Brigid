#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Popups;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Systems.Keybinds;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>BRIG-156 E4: the hotkey help of the retail layouts, with the keys that the player has now.</summary>
[Collection("Keybinds")]
public sealed class HotkeyHelpControlTests : IDisposable
{
    private readonly HotkeyHelpControl Help;

    public HotkeyHelpControlTests()
    {
        Keybinds.ResetAll();
        FontEngine.Initialize(0);
        Help = new HotkeyHelpControl();
    }

    public void Dispose()
    {
        Help.Dispose();
        KeyLabels.SetLayoutForTests(null);
        Keybinds.ResetAll();
    }

    private static BoardKey On(Keys key) => KeyBoardHelp.Board.Single(board => board.Key == key);

    private BorderedLabel Label(Keys key) => Help.FindChild<UIPanel>("keyboard")!.FindChild<BorderedLabel>($"key_{key.ToString().ToLowerInvariant()}")!;

    private void Point(Keys key) => Label(key).SetPointerOn(true);

    [Fact]
    public void ThePartsAreAtThePlacesOfTheControlFiles()
    {
        Assert.Equal(new Rectangle(0, 0, 640, 480), Help.Bounds);
        Assert.Equal(new Rectangle(36, 43, 536, 225), Help.FindChild<UIPanel>("explanation")!.Bounds);
        Assert.Equal(new Rectangle(34, 279, 536, 172), Help.FindChild<UIPanel>("keyboard")!.Bounds);
        UiAssert.NamedTree(Help);
        UiAssert.NoOverlap(KeyBoardHelp.Board.Select(key => (key.Key.ToString(), key.Bounds)));
    }

    //the outer edges of the key groups of _nhotkey (C00 to C13); C03 and C04 also cover parts of other keys there
    [Theory]
    [InlineData(Keys.A, 62, 87, 229, 114)]
    [InlineData(Keys.Q, 54, 59, 221, 86)]
    [InlineData(Keys.F1, 67, 0, 178, 27)]
    [InlineData(Keys.F5, 193, 0, 304, 27)]
    [InlineData(Keys.F9, 319, 0, 430, 27)]
    [InlineData(Keys.PageUp, 500, 31, 527, 86)]
    [InlineData(Keys.Space, 111, 143, 302, 170)]
    [InlineData(Keys.B, 187, 115, 214, 142)]
    [InlineData(Keys.OemQuestion, 327, 115, 354, 142)]
    public void AKeyGroupIsWhereTheRetailPictureHasIt(Keys key, int left, int top, int right, int bottom)
    {
        var bounds = KeyBoardHelp.GroupOf(On(key)).Select(member => member.Bounds).Aggregate(Rectangle.Union);

        Assert.InRange(bounds.Left, left - 1, left + 1);
        Assert.InRange(bounds.Top, top - 1, top + 1);
        Assert.InRange(bounds.Right, right - 1, right + 1);
        Assert.InRange(bounds.Bottom, bottom - 1, bottom + 1);
    }

    [Fact]
    public void APointedKeyExplainsItsGroup()
    {
        Help.Show();
        Assert.True(Help.FindChild<UIPanel>("explanation")!.FindChild<UILabel>("hint")!.Visible);

        Point(Keys.T);

        Assert.Contains(new KeyHelpLine("T", "Town Map"), Help.ShownLines);
        Assert.Contains(new KeyHelpLine("Q", "Menu / Pause"), Help.ShownLines);
        Assert.True(Label(Keys.Q).Selected);
        Assert.False(Label(Keys.A).Selected);
        Assert.False(Help.FindChild<UIPanel>("explanation")!.FindChild<UILabel>("hint")!.Visible);

        Label(Keys.T).SetPointerOn(false);

        Assert.Empty(Help.ShownLines);
        Assert.False(Label(Keys.Q).Selected);
    }

    [Fact]
    public void AKeyThatThePlayerChangedShowsAtItsNewPlace()
    {
        Keybinds.SetBinding(CommandId.World_TownMap, new KeyChord(Keys.K));
        Help.Show();

        Assert.DoesNotContain(Keys.N, KeyBoardHelp.UsedKeys());
        Assert.False(Label(Keys.N).Enabled);
        Assert.False(Label(Keys.T).Enabled);
        Assert.True(Label(Keys.K).Enabled);
        Point(Keys.K);
        Assert.Equal([new KeyHelpLine("K", "Town Map")], Help.ShownLines);
    }

    //each world command with a key shows on the keyboard or under the hint
    [Fact]
    public void EachCommandShows()
    {
        Keybinds.SetBinding(CommandId.World_ToggleHelp, new KeyChord(Keys.NumPad5));

        var texts = KeyBoardHelp.Board.SelectMany(key => KeyBoardHelp.LinesOf([key])).Concat(KeyBoardHelp.OtherKeys()).Select(line => line.Text).ToHashSet();

        Assert.All(
            KeybindCatalog.Entries.Where(entry => (entry.Section != KeybindCatalog.KeybindSection.TextEditing) && Keybinds.Effective(entry.Id).IsBound),
            entry => Assert.Contains(entry.DisplayName, texts));
        Assert.Equal("Help Window", Assert.Single(KeyBoardHelp.OtherKeys()).Text);
    }

    //the slots, Shout and the 33 emotes are the longest group
    [Fact]
    public void TheNumberRowShowsTheSlotsAndTheEmotesInsideTheBox()
    {
        Help.Show();
        Point(Keys.D1);

        Assert.Equal(new KeyHelpLine("1 to =", "Use the slot"), Help.ShownLines[0]);
        Assert.Contains(new KeyHelpLine("Shift+1", "Shout"), Help.ShownLines);
        Assert.Equal(35, Help.ShownLines.Count);
        AssertLinesFit();
    }

    [Fact]
    public void AnEmoteOnAnotherKeyLeavesTheNumberRow()
    {
        Keybinds.SetBinding(CommandId.Emote_Smile, new KeyChord(Keys.K));
        Help.Show();

        Point(Keys.D2);
        Assert.DoesNotContain(Help.ShownLines, line => line.Text == "Smile");
        Assert.Contains(new KeyHelpLine("Ctrl+2", "Cry"), Help.ShownLines);
        Label(Keys.D2).SetPointerOn(false);

        Point(Keys.K);
        Assert.Equal([new KeyHelpLine("K", "Smile")], Help.ShownLines);
    }

    //one line for the 12 slots is not true after the player moved a slot
    [Fact]
    public void AMovedSlotMakesEachNumberKeyExplainItself()
    {
        Keybinds.SetBinding(CommandId.World_Slot2, new KeyChord(Keys.K));
        Help.Show();

        Point(Keys.D1);
        Assert.Equal(new KeyHelpLine("1", "Slot 1"), Help.ShownLines[0]);
        Assert.Contains(new KeyHelpLine("Ctrl+1", "Smile"), Help.ShownLines);
        Assert.False(Label(Keys.D3).Selected);
        AssertLinesFit();
        Label(Keys.D1).SetPointerOn(false);

        Point(Keys.K);
        Assert.Equal([new KeyHelpLine("K", "Slot 2")], Help.ShownLines);
    }

    [Fact]
    public void EachLineOfEachGroupFits()
    {
        Help.Show();

        foreach (var key in KeyBoardHelp.Board.Where(key => KeyBoardHelp.UsedKeys().Contains(key.Key)))
        {
            Point(key.Key);
            AssertLinesFit();
        }
    }

    private void AssertLinesFit()
    {
        var box = Help.FindChild<UIPanel>("explanation")!;

        foreach (var label in box.Children.OfType<UILabel>().Where(label => label.Visible))
        {
            Assert.True(TextRenderer.MeasureWidth(label.Text) <= label.Width, label.Text);
            Assert.True(new Rectangle(0, 0, box.Width, box.Height).Contains(label.Bounds), label.Text);
        }
    }

    [Fact]
    public void EachKeyNameFitsItsKey()
        => Assert.All(KeyBoardHelp.Board, key => Assert.True(TextRenderer.MeasureWidth(key.Label) <= key.Bounds.Width - 2, $"{key.Label} {TextRenderer.MeasureWidth(key.Label)}"));

    //AZERTY: the key at the place of Q has the label A
    [Fact]
    public void TheKeysHaveTheNamesOfTheLayout()
    {
        KeyLabels.SetLayoutForTests(static key => key switch
        {
            Keys.Q => 'a',
            Keys.A => 'q',
            _      => KeyLabels.UsKeycode(key)
        });

        Help.Show();
        Point(Keys.A);

        Assert.Equal("A", Label(Keys.Q).Text);
        Assert.Contains(new KeyHelpLine("Q", "Inventory"), Help.ShownLines);
    }

    [Theory]
    [InlineData(Keys.Escape, false)]
    [InlineData(Keys.Enter, false)]
    [InlineData(Keys.F1, false)]
    [InlineData(Keys.T, true)]
    public void TheCloseKeysCloseIt(Keys key, bool stays)
    {
        Help.Show();

        Help.OnKeyDown(new KeyDownEvent { Key = key });

        Assert.Equal(stays, Help.Visible);
    }
}
