#region
using Brigid.Controls.Components;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     A primitive, asset-free stepper: a previous button, a centred value and a next button, in one row. The host owns the
///     value: it handles <see cref="Previous" /> and <see cref="Next" />, and shows the result with <see cref="SetValue" />.
///     The children are named <c>previous</c>, <c>value</c> and <c>next</c>, so a <c>ui_panels</c> pack can address them
///     under the stepper's own name.
/// </summary>
public sealed class Stepper : UIPanel
{
    private readonly UILabel Value;
    private readonly TextButton Back;
    private readonly TextButton Forward;

    /// <summary>Raised when the player presses the previous button.</summary>
    public event Action? Previous;

    /// <summary>Raised when the player presses the next button.</summary>
    public event Action? Next;

    /// <summary>The text between the buttons.</summary>
    public string ValueText => Value.Text;

    /// <param name="width">Width of the whole stepper.</param>
    /// <param name="tier">The height of the row and the size of its text. The buttons are square.</param>
    public Stepper(int width, ButtonTier tier)
        : this(width, tier.Height, tier.TextSize) { }

    /// <summary>
    ///     A stepper with a free height, for a panel that does not use the tiers yet. Do not add a caller.
    /// </summary>
    internal Stepper(int width, int height, TextSize textSize = TextSize.Normal)
    {
        Width = width;
        Height = height;

        Back = new TextButton("<", height, height, textSize) { Name = "previous", X = 0, Y = 0 };
        Back.Clicked += () => Previous?.Invoke();

        Forward = new TextButton(">", height, height, textSize) { Name = "next", X = width - height, Y = 0 };
        Forward.Clicked += () => Next?.Invoke();

        Value = new UILabel
        {
            Name = "value",
            X = height,
            Y = 0,
            Width = width - 2 * height,
            Height = height,
            TextSize = textSize,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };

        AddChild(Back);
        AddChild(Value);
        AddChild(Forward);
    }

    public void SetValue(string text) => Value.Text = text;

    /// <summary>
    ///     Enables or disables the two buttons. A host whose value stops at an end, not wraps, disables the button that points
    ///     past it.
    /// </summary>
    public void SetEnds(bool canPrevious, bool canNext)
    {
        if (Back.Enabled != canPrevious)
            Back.SetEnabled(canPrevious);

        if (Forward.Enabled != canNext)
            Forward.SetEnabled(canNext);
    }

    public override void Draw(SpriteBatch spriteBatch)
    {
        //the theme can come from a parent, which can change after construction, so the colour is resolved per draw
        Value.ForegroundColor = ThemeColor(ThemeRoles.Text);

        base.Draw(spriteBatch);
    }
}
