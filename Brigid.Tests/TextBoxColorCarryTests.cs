using Brigid.Controls.Components;
using Brigid.Data;
using Brigid.Rendering;
using DALib.Drawing;
using Microsoft.Xna.Framework;
using SkiaSharp;
using Xunit;

namespace Brigid.Tests;

// BRIG-243: a multi-line text box draws each line on its own, and each line started in the color of the box, so a {=x} code
// colored only the line that it is on. The text after a selection, which is also drawn on its own, had the same defect.
[Collection("FontEngine")]
public sealed class TextBoxColorCarryTests : IDisposable
{
    private const string Words = "one two three four five six seven eight nine ten";
    private readonly Color Code;
    private readonly Color Later;

    //a palette with a color of its own at each index, in place of legend.pal
    public TextBoxColorCarryTests()
    {
        LegendPalette.SetForTests(new Palette(Enumerable.Range(0, 256).Select(i => new SKColor((byte)i, 1, 2))));
        Code = TextRenderer.GetColorCode('b')!.Value;
        Later = TextRenderer.GetColorCode('c')!.Value;
        Assert.NotEqual(Code, Later);
    }

    public void Dispose() => LegendPalette.SetForTests(null);

    private static UITextBox LaidOutBox(string text, bool codes = true)
    {
        FontEngine.Initialize(0);

        var box = new UITextBox
        {
            Width = 90,
            Height = 100,
            MaxLength = 1000,
            IsMultiLine = true,
            ColorCodesEnabled = codes,
            ForegroundColor = Color.White,
            Text = text
        };

        box.Update(new GameTime());
        Assert.True(box.LineCount > 2, "the text must wrap onto three or more lines");

        return box;
    }

    [Fact]
    public void EachWrappedLineStartsInTheColorOfTheLastCode()
    {
        var box = LaidOutBox("{=b" + Words);

        for (var line = 1; line < box.LineCount; line++)
            Assert.Equal(Code, box.LineColor(line));
    }

    [Fact]
    public void ALaterCodeAndANewlineKeepTheRule()
    {
        var box = LaidOutBox("plain\n{=bfirst\nsecond {=cthird\nfourth");

        Assert.Equal([Color.White, Color.White, Code, Later], Enumerable.Range(0, box.LineCount).Select(box.LineColor));
    }

    [Fact]
    public void TheTextAfterASelectionKeepsTheColor()
    {
        var box = LaidOutBox("{=b" + Words);
        Assert.Equal(Code, box.ColorAt(8));

        var label = new UILabel { Width = 200, Height = 12, ForegroundColor = Color.White, Text = "one {=btwo three" };
        Assert.Equal(Color.White, label.ColorAfter(label.Text, 3));
        Assert.Equal(Code, label.ColorAfter(label.Text, 10));
    }

    //a Diary note shows its codes as text, and a password shows stars
    [Fact]
    public void ACodeThatIsTextGivesNoColor()
    {
        Assert.Equal(Color.White, LaidOutBox("{=b" + Words, codes: false).LineColor(1));

        var masked = new UITextBox { IsMasked = true, ForegroundColor = Color.White, Text = "{=bsecret" };
        Assert.Equal(Color.White, masked.ColorAt(5));
    }
}
