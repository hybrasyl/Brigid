#region
using Brigid.Controls.Components;
using Brigid.Controls.World.Popups;
using Brigid.Definitions;
using Brigid.Networking;
using Brigid.Rendering;
using Brigid.Systems;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>BRIG-195: the bytes of a prompt spell.</summary>
public class SpellArgsTests
{
    [Theory]
    [InlineData("one", "6F6E65")]
    [InlineData(" a ", "206120")]
    [InlineData("caf\u00E9", "636166E9")]
    //a typographic quote goes as its plain form
    [InlineData("it\u2019s", "69742773")]
    public void ATextGoesInLatin1WithNoLength(string typed, string bytes)
        => Assert.Equal(bytes, Convert.ToHexString(SpellArgs.Of(SpellType.Prompt, typed)!));

    [Theory]
    [InlineData("")]
    [InlineData("\u6F22")]
    public void ATextThatCannotGoGivesNoBytes(string typed)
        => Assert.Null(SpellArgs.Of(SpellType.Prompt, typed));

    //an ellipsis goes as three points, so a full field can become longer than retail takes: a cut would lose its end
    [Fact]
    public void ATextThatIsTooLongOnTheWireGivesNoBytes()
    {
        var text = new string('a', SpellArgs.MAX_TEXT - 3);

        Assert.Equal(SpellArgs.MAX_TEXT, SpellArgs.Of(SpellType.Prompt, text + "\u2026")!.Length);
        Assert.Null(SpellArgs.Of(SpellType.Prompt, text + "a\u2026"));
        Assert.Equal(1, WireText.ExcessOf(text + "a\u2026", SpellArgs.MAX_TEXT));
    }

    [Theory]
    [InlineData(SpellType.Prompt1Num, "258", "0102")]
    [InlineData(SpellType.Prompt2Nums, "1, 65535", "0001FFFF")]
    [InlineData(SpellType.Prompt3Nums, "1,2,3", "000100020003")]
    [InlineData(SpellType.Prompt4Nums, "0,0,0,9", "0000000000000009")]
    public void EachNumberGoesInTwoBytesTheHighByteFirst(SpellType type, string typed, string bytes)
        => Assert.Equal(bytes, Convert.ToHexString(SpellArgs.Of(type, typed)!));

    [Theory]
    [InlineData(SpellType.Prompt1Num, "")]
    [InlineData(SpellType.Prompt1Num, "65536")]
    [InlineData(SpellType.Prompt1Num, "-1")]
    [InlineData(SpellType.Prompt1Num, "1,2")]
    [InlineData(SpellType.Prompt2Nums, "1")]
    [InlineData(SpellType.Prompt2Nums, "1,")]
    [InlineData(SpellType.Prompt2Nums, "1,a")]
    public void NumbersThatDoNotFitTheSpellGiveNoBytes(SpellType type, string typed)
        => Assert.Null(SpellArgs.Of(type, typed));
}

/// <summary>BRIG-195: the prompt window of a spell.</summary>
[Collection("FontEngine")]
public class SpellPromptTests
{
    private readonly SpellPromptControl Prompt;
    private readonly List<string> Sent = [];
    private bool OnCooldown;

    public SpellPromptTests()
    {
        FontEngine.Initialize(0);
        Prompt = new SpellPromptControl { IsOnCooldown = _ => OnCooldown };
        Prompt.SetViewportBounds(new Rectangle(0, 0, 640, 347));
        Prompt.OnConfirm += (spell, args) => Sent.Add($"{spell.Slot} {Convert.ToHexString(args)}");
    }

    private static SpellCast Spell(SpellType type, string prompt, byte slot = 3) => new(slot, "sgrios", type, 0, [], prompt);

    private void Type(string text)
    {
        foreach (var c in text)
            Prompt.Field.OnTextInput(new TextInputEvent { Character = c });

        Prompt.Update(new GameTime());
    }

    private void Press(Keys key) => Prompt.OnKeyDown(new KeyDownEvent { Key = key });

    [Fact]
    public void EveryChildHasAUniqueName() => UiAssert.NamedTree(new SpellPromptControl());

    [Fact]
    public void ThePromptShowsTheSpellAndItsQuestionAndSendsTheText()
    {
        Prompt.ShowFor(Spell(SpellType.Prompt, "Which one?"));

        Assert.Equal(("sgrios", "Which one?"), (Prompt.TitleText, Prompt.PromptText));
        Assert.True(Prompt.Field.IsFocused);
        Assert.False(Prompt.OkButton.Enabled);

        Type("one");
        Assert.True(Prompt.OkButton.Enabled);
        Press(Keys.Enter);

        Assert.False(Prompt.Visible);
        Assert.Equal(["3 6F6E65"], Sent);
    }

    [Fact]
    public void AnEmptyTextAndACancelSendNothing()
    {
        Prompt.ShowFor(Spell(SpellType.Prompt, "Which one?"));
        Press(Keys.Enter);
        Assert.True(Prompt.Visible);

        Type("one");
        Press(Keys.Escape);

        Assert.False(Prompt.Visible);
        Assert.Empty(Sent);
    }

    [Fact]
    public void ALetterThatCannotBeSentKeepsTheTextAndIsNamed()
    {
        Prompt.ShowFor(Spell(SpellType.Prompt, "Which one?"));
        var height = Prompt.Height;
        Type("a\u6F22");
        Press(Keys.Enter);

        Assert.True(Prompt.Visible);
        Assert.Empty(Sent);
        Assert.Equal("a\u6F22", Prompt.Field.Text);
        Assert.StartsWith("Which one?", Prompt.PromptText);
        Assert.Contains("\u6F22", Prompt.PromptText);
        Assert.True(Prompt.Height > height);
    }

    //the cooldown can start while the player types: the text was lost
    [Fact]
    public void ACooldownKeepsTheText()
    {
        Prompt.ShowFor(Spell(SpellType.Prompt, "Which one?"));
        Type("one");
        OnCooldown = true;
        Press(Keys.Enter);

        Assert.True(Prompt.Visible);
        Assert.Empty(Sent);
        Assert.Equal("one", Prompt.Field.Text);
        Assert.EndsWith(SpellPromptControl.COOLDOWN_NOTICE, Prompt.PromptText);

        OnCooldown = false;
        Press(Keys.Enter);

        Assert.False(Prompt.Visible);
        Assert.Equal(["3 6F6E65"], Sent);
    }

    [Fact]
    public void ATextThatIsTooLongOnTheWireStaysAndSaysHowMuch()
    {
        Prompt.ShowFor(Spell(SpellType.Prompt, "Which one?"));
        Type(new string('a', SpellArgs.MAX_TEXT - 1) + "\u2026");
        Press(Keys.Enter);

        Assert.True(Prompt.Visible);
        Assert.Empty(Sent);
        Assert.Contains("Too long by 2.", Prompt.PromptText);
    }

    //a cut would lose the end of the paste with no notice
    [Fact]
    public void APasteGoesInWhole_AndEnterSaysHowMuchIsTooLong()
    {
        Prompt.ShowFor(Spell(SpellType.Prompt, "Which one?"));
        TestClipboard.Instance.SetText(new string('a', SpellArgs.MAX_TEXT + 7));
        Prompt.Field.OnKeyDown(new KeyDownEvent { Key = Keys.V, Modifiers = KeyModifiers.Ctrl | KeyModifiers.Meta });
        Press(Keys.Enter);

        Assert.True(Prompt.Visible);
        Assert.Empty(Sent);
        Assert.Equal(SpellArgs.MAX_TEXT + 7, Prompt.Field.Text.Length);
        Assert.EndsWith("Too long by 7.", Prompt.PromptText);
    }

    //the server gets a color code as it is
    [Fact]
    public void TheFieldShowsAColorCodeAsText() => Assert.False(Prompt.Field.ColorCodesEnabled);

    [Fact]
    public void ANumberSpellTakesOnlyItsCountOfNumbers()
    {
        Prompt.ShowFor(Spell(SpellType.Prompt2Nums, "Where?"));
        Assert.Contains("2 numbers", Prompt.PromptText);

        Type("5");
        Assert.False(Prompt.OkButton.Enabled);

        Type(",6");
        Assert.True(Prompt.OkButton.Enabled);
        Press(Keys.Enter);

        Assert.Equal(["3 00050006"], Sent);
    }

    [Fact]
    public void ASpellWithNoPromptTextStillAsks()
    {
        Prompt.ShowFor(Spell(SpellType.Prompt, " "));

        Assert.False(string.IsNullOrWhiteSpace(Prompt.PromptText));
    }

    //a click on another slot of the hotbar while the prompt shows
    [Fact]
    public void AnotherSpellStartsThePromptAgain()
    {
        Prompt.ShowFor(Spell(SpellType.Prompt, "Which one?"));
        Type("one");
        Prompt.ShowFor(Spell(SpellType.Prompt, "Who?", 4));

        Assert.Equal("Who?", Prompt.PromptText);
        Assert.Equal(string.Empty, Prompt.Field.Text);

        Type("x");
        Press(Keys.Enter);

        Assert.Equal(["4 78"], Sent);
    }
}
