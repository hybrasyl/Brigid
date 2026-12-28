#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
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

    //BRIG-203: the wireframe is 210 by 84, with X at the left of the title row and OK and Cancel of 44 by 18 (the Normal
    //tier) at the bottom right
    [Fact]
    public void ThePromptHasTheWireframeLayout()
    {
        var prompt = new GoldAmountControl();
        var close = prompt.FindChild<TextButton>("close")!;
        var ok = prompt.OkButton;
        var cancel = prompt.CancelButton;

        Assert.Equal(new Point(210, 84), new Point(prompt.Width, prompt.Height));
        Assert.Equal(new Point(6, 7), new Point(close.X, close.Y));
        Assert.Equal(new Rectangle(210 - 6 - 44, 84 - 6 - ButtonTiers.NORMAL, 44, ButtonTiers.NORMAL), new Rectangle(cancel.X, cancel.Y, cancel.Width, cancel.Height));
        Assert.Equal(new Rectangle(cancel.X - 6 - 44, cancel.Y, 44, ButtonTiers.NORMAL), new Rectangle(ok.X, ok.Y, ok.Width, ok.Height));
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

    //the item amount of a trade goes in one byte: a larger amount shows as 255 in the field, and 255 goes
    [Fact]
    public void TheItemAmountShowsAndConfirmsAtMost255()
    {
        var prompt = new ItemAmountControl();
        uint? confirmed = null;
        prompt.OnConfirm += amount => confirmed = amount;
        prompt.ShowForSlot(5);

        Type(prompt.AmountTextBox, "300");
        prompt.Update(new GameTime());

        Assert.Equal("255", prompt.AmountTextBox.Text);

        prompt.OnKeyDown(new KeyDownEvent { Key = Keys.Enter });

        Assert.Equal(255u, confirmed);
    }

    //a request for another item while the prompt shows starts it again: the half-typed amount does not go to that item
    [Fact]
    public void ARequestForAnotherItemClearsTheTypedAmount()
    {
        var prompt = new ItemAmountControl();
        prompt.ShowForSlot(5);
        Type(prompt.AmountTextBox, "12");

        prompt.ShowForSlot(5);

        Assert.Equal("12", prompt.AmountTextBox.Text);

        prompt.ShowForSlot(9);

        Assert.Equal(string.Empty, prompt.AmountTextBox.Text);
        Assert.Equal(9, prompt.ItemSlot);
        Assert.True(prompt.Visible);
    }

    [Fact]
    public void TheItemAmountNamesTheItem()
    {
        var prompt = new ItemAmountControl();

        prompt.ShowForSlot(5, "Apple[ 3 ]");
        Assert.Contains("Apple[ 3 ]", prompt.FindChild<ScrollView>("question")!.Children.OfType<UILabel>().Single().Text);

        prompt.Hide();
        prompt.ShowForSlot(6);
        Assert.DoesNotContain("Apple", prompt.FindChild<ScrollView>("question")!.Children.OfType<UILabel>().Single().Text);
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

    // the NPC's gold entry (BRIG-203)

    //a deposit or a withdraw answers an NPC's text entry: the title names it, and the question is the NPC's text
    [Theory]
    [InlineData(GoldAction.Deposit, "Deposit Gold")]
    [InlineData(GoldAction.Withdraw, "Withdraw Gold")]
    public void TheNpcGoldPromptShowsTheNpcText(GoldAction action, string title)
    {
        var prompt = new GoldAmountControl();

        prompt.ShowForNpc(action, "You have 5 coins.");

        Assert.Equal(action, prompt.Action);
        Assert.False(prompt.ForExchange);
        Assert.Equal(title, prompt.TitleText);
        Assert.Equal("You have 5 coins.", prompt.PromptText);
        Assert.Equal(84, prompt.Height);
    }

    [Fact]
    public void AnNpcGoldPromptWithNoTextAsksTheQuestionOfItsAction()
    {
        var prompt = new GoldAmountControl();

        prompt.ShowForNpc(GoldAction.Deposit, "  ");

        Assert.Equal("Deposit how much gold?", prompt.PromptText);
    }

    [Fact]
    public void AnNpcGoldPromptTakesOnlyADepositOrAWithdraw()
        => Assert.Throws<ArgumentOutOfRangeException>(() => new GoldAmountControl().ShowForNpc(GoldAction.Trade, null));

    //one line of question sits at the centre of its 14 px row, as the label of one line drew it before the wrap
    [Fact]
    public void AQuestionOfOneLineIsCentredInItsRow()
    {
        var prompt = new GoldAmountControl();
        var question = prompt.FindChild<ScrollView>("question")!;

        prompt.ShowForExchange();

        Assert.Equal(prompt.ContentBounds.Y + 1, question.Y);
        Assert.Equal(TextRenderer.CHAR_HEIGHT, question.Height);
        Assert.False(question.Bar.Visible);
        Assert.Equal(prompt.ContentBounds.Y + 14 + 4, prompt.AmountTextBox.Parent!.Y);
    }

    //the NPC's text wraps and the prompt grows to fit it; the field and the buttons stay under it
    [Fact]
    public void ALongQuestionWrapsAndThePromptGrows()
    {
        var prompt = new GoldAmountControl();
        var text = "Lessee... I've got 1234 coins of yours. How much more you going to put in today?";

        prompt.ShowForNpc(GoldAction.Deposit, text);

        var question = prompt.FindChild<ScrollView>("question")!;
        var lines = question.Height / TextRenderer.CHAR_HEIGHT;
        var field = prompt.AmountTextBox.Parent!;

        Assert.True(lines >= 2);
        Assert.Equal(prompt.ContentBounds.Y, question.Y);
        Assert.Equal(84 - 14 + lines * TextRenderer.CHAR_HEIGHT, prompt.Height);
        Assert.Equal(210, prompt.Width);
        Assert.Equal(question.Y + question.Height + 4, field.Y);
        Assert.True(field.Y + field.Height <= prompt.OkButton.Y);

        //the next use of one line has the 84 px height again
        prompt.Hide();
        prompt.ShowForExchange();

        Assert.Equal(84, prompt.Height);
    }

    //a question of many lines is not cut: the prompt grows to fit all of it while the viewport has room
    [Fact]
    public void AQuestionOfManyLinesShowsWhole()
    {
        var prompt = new GoldAmountControl();

        prompt.ShowForNpc(GoldAction.Withdraw, string.Join(" ", Enumerable.Repeat("You have many coins in the vault.", 8)));

        var question = prompt.FindChild<ScrollView>("question")!;
        var label = prompt.FindChild<UILabel>("prompt")!;
        var lines = label.ContentHeight / TextRenderer.CHAR_HEIGHT;

        Assert.True(lines > 4);
        Assert.False(question.Bar.Visible);
        Assert.Equal(lines * TextRenderer.CHAR_HEIGHT, question.Height);
        Assert.Equal(84 - 14 + lines * TextRenderer.CHAR_HEIGHT, prompt.Height);
    }

    //a question longer than the viewport has room for fills the viewport, shows a bar beside it, and the wheel scrolls it
    [Fact]
    public void AQuestionLongerThanTheViewportScrolls()
    {
        var prompt = new GoldAmountControl();
        prompt.SetViewportBounds(new Rectangle(0, 0, 640, 160));

        prompt.ShowForNpc(GoldAction.Withdraw, string.Join(" ", Enumerable.Repeat("You have many coins in the vault.", 40)));

        var question = prompt.FindChild<ScrollView>("question")!;
        var label = prompt.FindChild<UILabel>("prompt")!;

        Assert.True(question.Bar.Visible);
        Assert.True(prompt.Height <= 160);
        Assert.True(prompt.Height > 160 - TextRenderer.CHAR_HEIGHT);
        Assert.Equal(question.Width - ScrollBarControl.DEFAULT_WIDTH, label.Width);
        Assert.Equal(0, question.Model.Offset);

        prompt.OnMouseScroll(new MouseScrollEvent { Delta = -1 });

        Assert.True(question.Model.Offset > 0);

        //a larger viewport shows the whole question again, with no bar
        prompt.SetViewportBounds(new Rectangle(0, 0, 640, 2000));

        Assert.False(question.Bar.Visible);
        Assert.Equal(label.ContentHeight, question.Height);
    }

    //Cancel, X, Escape and OK with an amount of 0 raise OnCancel; OK with an amount and Hide do not
    [Fact]
    public void OnlyACloseWithNoAmountIsACancel()
    {
        var prompt = new GoldAmountControl();
        var cancels = 0;
        var confirms = 0;
        prompt.OnCancel += () => cancels++;
        prompt.OnConfirm += _ => confirms++;

        prompt.ShowForNpc(GoldAction.Deposit, null);
        prompt.CancelButton.OnClick(new ClickEvent { Button = MouseButton.Left });
        Assert.Equal(1, cancels);

        prompt.ShowForNpc(GoldAction.Deposit, null);
        prompt.FindChild<TextButton>("close")!.PerformClick();
        Assert.Equal(2, cancels);

        prompt.ShowForNpc(GoldAction.Deposit, null);
        prompt.OnKeyDown(new KeyDownEvent { Key = Keys.Escape });
        Assert.Equal(3, cancels);

        prompt.ShowForNpc(GoldAction.Deposit, null);
        Type(prompt.AmountTextBox, "000");
        prompt.OnKeyDown(new KeyDownEvent { Key = Keys.Enter });
        Assert.False(prompt.Visible);
        Assert.Equal(4, cancels);
        Assert.Equal(0, confirms);

        prompt.ShowForNpc(GoldAction.Deposit, null);
        Type(prompt.AmountTextBox, "5");
        prompt.OnKeyDown(new KeyDownEvent { Key = Keys.Enter });
        Assert.False(prompt.Visible);
        Assert.Equal(4, cancels);
        Assert.Equal(1, confirms);

        prompt.ShowForNpc(GoldAction.Deposit, null);
        prompt.Hide();
        Assert.False(prompt.Visible);
        Assert.Equal(4, cancels);
    }

    //the NPC's Gold prompt passes the hud keys on to the screen, from its field and from the modal; other keys stay in it
    [Fact]
    public void APassedKeyGoesOnFromTheFieldAndThePrompt()
    {
        var prompt = new GoldAmountControl { PassesKey = e => e.Key == Keys.OemQuestion };
        prompt.ShowForNpc(GoldAction.Deposit, "How much?");

        var passed = new KeyDownEvent { Key = Keys.OemQuestion };
        prompt.AmountTextBox.OnKeyDown(passed);
        prompt.OnKeyDown(passed);

        Assert.True(prompt.AmountTextBox.IsFocused);
        Assert.False(passed.Handled);

        var other = new KeyDownEvent { Key = Keys.Q };
        prompt.OnKeyDown(other);

        Assert.True(other.Handled);
    }
}
