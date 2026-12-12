#region
using Brigid.Controls.Components;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     The three volume rows of the client (BRIG-55, BRIG-218): Sound, Music and Ambience, each a label and a
///     <see cref="SliderControl" /> from 0 to 10. The world's pause menu and the lobby's Config panel show them. The host
///     owns the values: it sets them with <see cref="SetVolumes" />, which raises no event, and handles the three events.
///     The children are named <c>sound</c>, <c>music</c> and <c>ambience</c>, each with its <c>_label</c>.
/// </summary>
public sealed class VolumeSliders : UIPanel
{
    private const int LABEL_W = 64;
    private const int SLIDER_W = 146;
    private const int SLIDER_H = 14;
    private const int LABEL_H = 16;

    /// <summary>The distance from the top of one row to the top of the next.</summary>
    public const int ROW_STRIDE = 24;

    /// <summary>The width of a row: the label and the slider.</summary>
    public const int ROW_WIDTH = LABEL_W + SLIDER_W;

    private readonly SliderControl SoundSlider;
    private readonly SliderControl MusicSlider;
    private readonly SliderControl AmbienceSlider;

    public event Action<int>? SoundChanged;
    public event Action<int>? MusicChanged;
    public event Action<int>? AmbienceChanged;

    /// <param name="rowStride">The distance from the top of one row to the top of the next.</param>
    public VolumeSliders(int rowStride = ROW_STRIDE)
    {
        Name = "volumes";
        Width = ROW_WIDTH;
        Height = 2 * rowStride + SLIDER_H;

        //each control is created here with a literal name, so that the primitives report can read it
        SoundSlider = new SliderControl(SLIDER_W, SLIDER_H) { Name = "sound" };
        AddRow(ThemedText.Label("sound_label", ThemeRoles.Text), "Sound", SoundSlider, 0);
        SoundSlider.ValueChanged += volume => SoundChanged?.Invoke(volume);

        MusicSlider = new SliderControl(SLIDER_W, SLIDER_H) { Name = "music" };
        AddRow(ThemedText.Label("music_label", ThemeRoles.Text), "Music", MusicSlider, rowStride);
        MusicSlider.ValueChanged += volume => MusicChanged?.Invoke(volume);

        AmbienceSlider = new SliderControl(SLIDER_W, SLIDER_H) { Name = "ambience" };
        AddRow(ThemedText.Label("ambience_label", ThemeRoles.Text), "Ambience", AmbienceSlider, 2 * rowStride);
        AmbienceSlider.ValueChanged += volume => AmbienceChanged?.Invoke(volume);
    }

    public int Sound => SoundSlider.Value;
    public int Music => MusicSlider.Value;
    public int Ambience => AmbienceSlider.Value;

    /// <summary>Sets the three sliders, with no event. A value outside 0 to 10 goes to the nearest end.</summary>
    public void SetVolumes(int sound, int music, int ambience)
    {
        SoundSlider.SetValue(sound);
        MusicSlider.SetValue(music);
        AmbienceSlider.SetValue(ambience);
    }

    //the label at the left and the slider beside it, the label centred on the slider
    private void AddRow(UILabel label, string text, SliderControl slider, int y)
    {
        label.Text = text;
        label.SetBounds(new Rectangle(0, y + (SLIDER_H - LABEL_H) / 2, LABEL_W, LABEL_H));
        AddChild(label);

        slider.X = LABEL_W;
        slider.Y = y;
        AddChild(slider);
    }
}
