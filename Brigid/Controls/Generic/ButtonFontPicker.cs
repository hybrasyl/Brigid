#region
using Brigid.Rendering;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     The choice of the font of the buttons and the tabs (BRIG-251): a <see cref="ChoicePicker" /> with the theme's font
///     first, then each of <see cref="FontEngine.ButtonFontNames" />, and a sample button at the right end of the row. The
///     sample is a button like each other one, so it shows a choice at once.
/// </summary>
public sealed class ButtonFontPicker : ChoicePicker
{
    internal const string THEME_DEFAULT = "Theme default";

    private const int SAMPLE_GAP = 6;
    private const int SAMPLE_MAX_W = 90;

    /// <summary>Raised when the player chooses an entry: the name of the font, or null for the theme's font.</summary>
    public event Action<string?>? FontChosen;

    /// <param name="width">Width of the row, with the sample.</param>
    /// <param name="stored">The stored name. Null, or a name that is not a choice, selects the theme's font.</param>
    public ButtonFontPicker(int width, string? stored)
        : base("Buttons", width, ButtonTiers.NORMAL, FontEngine.ButtonFontNames.Prepend(THEME_DEFAULT))
    {
        var sampleX = LABEL_W + CHOICE_W + SAMPLE_GAP;
        AddChild(new TextButton("Sample", Math.Min(SAMPLE_MAX_W, width - sampleX), ButtonTier.Normal) { Name = "sample", X = sampleX });
        ShowStored(stored);
    }

    /// <summary>Shows the entry of the stored name, and raises no event.</summary>
    public void ShowStored(string? stored) => Choice.SetSelected(FontEngine.IndexOfButtonFont(stored) + 1);

    protected override void OnChosen(int index) => FontChosen?.Invoke(index == 0 ? null : FontEngine.ButtonFontNames[index - 1]);
}
