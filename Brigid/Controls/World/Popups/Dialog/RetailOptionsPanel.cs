#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Rendering;
using Brigid.Systems;
#endregion

namespace Brigid.Controls.World.Popups.Dialog;

/// <summary>
///     The options of the retail NPC dialogue: a row for each option, in a frame that fits them. A click on a row picks it.
///     One row has the key focus and shows as selected: Enter picks it, and Up and Down move it. More options than the
///     screen holds scroll.
/// </summary>
internal sealed class RetailOptionsPanel : FramePanel
{
    private readonly ScrollModel Model = new();
    private readonly HudScrollBar Bar;
    private readonly HudTextRow<NpcChoice>[] Rows = new HudTextRow<NpcChoice>[RetailDialogueLayout.OPTIONS_MAX_ROWS];
    private readonly FontGenerationStamp Fitted = new();
    private IReadOnlyList<NpcChoice> Choices = [];
    private bool Dimmed;

    public RetailOptionsPanel()
    {
        Name = "options";
        Visible = false;
        SetBounds(RetailDialogueLayout.OptionsOf(0, 0));

        for (var i = 0; i < Rows.Length; i++)
        {
            var place = RetailDialogueLayout.OptionAt(i, Width);
            var index = i;
            var row = new HudTextRow<NpcChoice>(place.Width, place.Height) { Name = $"option_{i}" };
            row.Clicked += _ => Click(Model.Offset + index);
            Rows[i] = row;
            AddChild(row);
        }

        Bar = HudScrollBar.ForWindow(Model, "scroll_bar");
        AddChild(Bar);
        Model.Changed += _ => Bind();
    }

    /// <summary>The player picked the option of this index, from 0.</summary>
    public event Action<int>? Picked;

    /// <summary>The option with the key focus, from 0.</summary>
    public int Focused { get; private set; }

    /// <summary>Shows <paramref name="choices" /> from the first one.</summary>
    public void Show(IReadOnlyList<NpcChoice> choices)
    {
        Choices = choices;
        Focused = 0;
        Fit();
        Model.ScrollToStart();
        Visible = choices.Count > 0;
    }

    /// <summary>Shows the rows in the disabled colour while a reply waits, and fits the panel again after a font change.</summary>
    public void Refresh(bool waiting)
    {
        if (Fitted.Changed)
            Fit();

        if (Dimmed == waiting)
            return;

        Dimmed = waiting;
        Bind();
    }

    public void Wheel(int delta) => Model.WheelNotch(delta);

    /// <summary>Moves the key focus by one option, with a wrap at the ends, and scrolls it into view.</summary>
    public void MoveFocus(int step)
    {
        if (Choices.Count == 0)
            return;

        Focused = OptionArrows.Move(Focused, step, Choices.Count);
        Model.ScrollTo(Math.Clamp(Model.Offset, Focused - Rows.Length + 1, Focused));
        Bind();
    }

    private void Click(int index)
    {
        if (!Dimmed)
        {
            Focused = index;
            Bind();
        }

        Picked?.Invoke(index);
    }

    private void Fit()
    {
        var widest = Choices.Count == 0 ? 0 : Choices.Max(choice => TextRenderer.MeasureWidth(choice.Text));
        SetBounds(RetailDialogueLayout.OptionsOf(Choices.Count, widest + 2 * HudTextRow<NpcChoice>.PAD));
        Bar.SetBounds(RetailDialogueLayout.OptionsBar(Bounds));

        for (var i = 0; i < Rows.Length; i++)
            Rows[i].SetBounds(RetailDialogueLayout.OptionAt(i, Width));

        Model.SetMetrics(Choices.Count, Rows.Length);
        Bar.Visible = Model.CanScroll;
        Bind();
        Fitted.Mark();
    }

    private void Bind()
    {
        for (var i = 0; i < Rows.Length; i++)
        {
            var choice = Model.Offset + i < Choices.Count ? Choices[Model.Offset + i] : null;
            Rows[i].Bind(choice, choice?.Text ?? string.Empty, selected: Model.Offset + i == Focused, Dimmed);
        }
    }
}
