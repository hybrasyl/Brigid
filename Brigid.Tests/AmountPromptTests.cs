#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Popups;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The BRIG-122 amount prompts: every child has a lowercase name, the field takes digits only, OK is disabled while
///     the field is empty, Enter confirms an amount more than 0, and each close raises <c>OnClose</c> once.
/// </summary>
[Collection("FontEngine")]
public class AmountPromptTests
{
    public AmountPromptTests() => FontEngine.Initialize(0);

    private static void Type(UITextBox box, string text)
    {
        foreach (var c in text)
            box.OnTextInput(new TextInputEvent { Character = c });
    }

    [Fact]
    public void EveryChildHasAUniqueName()
    {
        UiAssert.NamedTree(new ItemAmountControl());
        UiAssert.NamedTree(new GoldAmountControl());
    }

    //BRIG-203: the wireframe is 210 by 84, with X at the left of the title row and OK and Cancel of 44 by 16 at the bottom
    //right
    [Fact]
    public void ThePromptHasTheWireframeLayout()
    {
        var prompt = new GoldAmountControl();
        var close = prompt.FindChild<TextButton>("close")!;
        var ok = prompt.OkButton;
        var cancel = prompt.CancelButton;

        Assert.Equal(new Point(210, 84), new Point(prompt.Width, prompt.Height));
        Assert.Equal(new Point(6, 7), new Point(close.X, close.Y));
        Assert.Equal(new Rectangle(210 - 6 - 44, 84 - 6 - 16, 44, 16), new Rectangle(cancel.X, cancel.Y, cancel.Width, cancel.Height));
        Assert.Equal(new Rectangle(cancel.X - 6 - 44, cancel.Y, 44, 16), new Rectangle(ok.X, ok.Y, ok.Width, ok.Height));
        Assert.True(prompt.AmountTextBox.Parent!.Y + prompt.AmountTextBox.Parent.Height <= ok.Y);
    }

    [Fact]
    public void TheGoldPromptShowsTheTextOfItsUse()
    {
        var prompt = new GoldAmountControl();

        prompt.ShowForExchange();

        Assert.Equal(GoldAction.Trade, prompt.Action);
        Assert.True(prompt.ForExchange);
        Assert.Equal("Trade Gold", prompt.TitleText);
        Assert.Equal("Trade how much gold?", prompt.PromptText);

        prompt.Hide();
        prompt.ShowForTarget(9, 3, 4);

        Assert.Equal(GoldAction.Drop, prompt.Action);
        Assert.False(prompt.ForExchange);
        Assert.Equal(9u, prompt.TargetEntityId);
        Assert.Equal("Drop Gold", prompt.TitleText);
        Assert.Equal("Drop how much gold?", prompt.PromptText);
    }

    [Fact]
    public void XClosesThePromptAsCancelDoes()
    {
        var prompt = new GoldAmountControl();
        var closes = 0;
        var confirms = 0;
        prompt.OnClose += () => closes++;
        prompt.OnConfirm += _ => confirms++;
        prompt.Show();
        Type(prompt.AmountTextBox, "5");

        prompt.FindChild<TextButton>("close")!.PerformClick();

        Assert.False(prompt.Visible);
        Assert.Equal(1, closes);
        Assert.Equal(0, confirms);
    }

    [Fact]
    public void TheFieldTakesDigitsOnly()
    {
        var prompt = new GoldAmountControl();
        prompt.Show();

        Type(prompt.AmountTextBox, "1a2-3 4");

        Assert.Equal("1234", prompt.AmountTextBox.Text);
    }

    [Fact]
    public void TheFieldKeepsItsLimit()
    {
        var prompt = new ItemAmountControl();
        prompt.ShowForSlot(5);

        Type(prompt.AmountTextBox, "12345");

        Assert.Equal("123", prompt.AmountTextBox.Text);
        Assert.Equal(5, prompt.ItemSlot);
    }

    [Fact]
    public void OkIsDisabledWhileTheFieldIsEmpty()
    {
        var prompt = new ItemAmountControl();
        prompt.ShowForSlot(1);
        prompt.Update(new GameTime());

        Assert.False(prompt.OkButton.Enabled);

        Type(prompt.AmountTextBox, "7");
        prompt.Update(new GameTime());

        Assert.True(prompt.OkButton.Enabled);
    }

    [Theory]
    [InlineData("250", 250u)]
    [InlineData("0", null)]
    [InlineData("9999999999", uint.MaxValue)]
    public void EnterConfirmsAnAmountMoreThanZero(string typed, uint? expected)
    {
        var prompt = new GoldAmountControl();
        uint? confirmed = null;
        var closes = 0;
        prompt.OnConfirm += amount => confirmed = amount;
        prompt.OnClose += () => closes++;
        prompt.ShowForTarget(42, 3, 4);
        Type(prompt.AmountTextBox, typed);

        var e = new KeyDownEvent { Key = Keys.Enter };
        prompt.OnKeyDown(e);

        Assert.True(e.Handled);
        Assert.False(prompt.Visible);
        Assert.Equal(expected, confirmed);
        Assert.Equal(1, closes);
        Assert.Equal(42u, prompt.TargetEntityId);
        Assert.Equal(3, prompt.TargetTileX);
        Assert.Equal(4, prompt.TargetTileY);
    }

    [Fact]
    public void TheExchangeTargetReplacesADropTargetAndBack()
    {
        var prompt = new GoldAmountControl();

        prompt.ShowForTarget(42, 3, 4);
        Assert.False(prompt.ForExchange);

        prompt.Hide();
        prompt.ShowForExchange();

        Assert.True(prompt.ForExchange);
        Assert.Null(prompt.TargetEntityId);

        prompt.Hide();
        prompt.ShowForTarget(null, 5, 6);

        Assert.False(prompt.ForExchange);
        Assert.Equal(5, prompt.TargetTileX);
    }

    [Fact]
    public void EnterDoesNothingWhileTheFieldIsEmpty()
    {
        var prompt = new GoldAmountControl();
        var confirms = 0;
        prompt.OnConfirm += _ => confirms++;
        prompt.Show();

        var e = new KeyDownEvent { Key = Keys.Enter };
        prompt.OnKeyDown(e);

        Assert.True(e.Handled);
        Assert.True(prompt.Visible);
        Assert.Equal(0, confirms);
    }

    [Fact]
    public void AltEnterDoesNotConfirm()
    {
        var prompt = new GoldAmountControl();
        var confirms = 0;
        prompt.OnConfirm += _ => confirms++;
        prompt.Show();
        Type(prompt.AmountTextBox, "5");

        prompt.OnKeyDown(new KeyDownEvent { Key = Keys.Enter, Modifiers = KeyModifiers.Alt });

        Assert.True(prompt.Visible);
        Assert.Equal(0, confirms);
    }

    [Fact]
    public void EscapeAndCancelCloseOnce()
    {
        var prompt = new ItemAmountControl();
        var closes = 0;
        prompt.OnClose += () => closes++;

        prompt.ShowForSlot(1);
        prompt.OnKeyDown(new KeyDownEvent { Key = Keys.Escape });
        prompt.Hide();

        Assert.False(prompt.Visible);
        Assert.Equal(1, closes);

        prompt.ShowForSlot(1);
        Type(prompt.AmountTextBox, "9");
        prompt.CancelButton.OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.False(prompt.Visible);
        Assert.Equal(2, closes);
    }

    [Fact]
    public void ShowClearsTheFieldAndCentresInTheViewport()
    {
        var prompt = new ItemAmountControl();
        prompt.ShowForSlot(1);
        Type(prompt.AmountTextBox, "8");
        prompt.Hide();

        var exchange = new Rectangle(100, 50, 300, 200);
        prompt.SetViewportBounds(exchange);
        prompt.ShowForSlot(2);

        Assert.Equal(string.Empty, prompt.AmountTextBox.Text);
        Assert.Equal(exchange.X + (exchange.Width - prompt.Width) / 2, prompt.X);
        Assert.Equal(exchange.Y + (exchange.Height - prompt.Height) / 2, prompt.Y);
    }
}
