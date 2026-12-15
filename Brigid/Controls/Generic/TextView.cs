#region
using Brigid.Controls.Components;
using Brigid.Controls.Scrolling;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     Word-wrapped text in a <see cref="ScrollView" />, in the <see cref="ThemeRoles.Text" /> role: the text of
///     <see cref="TextPopupControl" /> and of the read-only <see cref="PaperControl" />. A new face or window size wraps the
///     text again at the next <see cref="Rewrap" />.
/// </summary>
internal sealed class TextView
{
    //the FontEngine generation the scroll range was read at
    private readonly FontGenerationStamp Wrapped = new();

    public TextView()
    {
        Scroll = new ScrollView { Name = "text" };

        Label = new UILabel
        {
            Name = "message",
            WordWrap = true,
            VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false
        };
        Label.SetForegroundRole(ThemeRoles.Text);

        Scroll.AddChild(Label);
        Scroll.SetSource(new LabelScrollSource(Label));
    }

    public ScrollView Scroll { get; }
    public UILabel Label { get; }

    /// <summary>Shows <paramref name="text" />, scrolled to the top; <paramref name="centered" /> centres each line.</summary>
    public void Show(string text, bool centered)
    {
        Label.HorizontalAlignment = centered ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        Label.Text = text;
        Scroll.Sync();
        Scroll.ScrollToStart();
        Wrapped.Mark();
    }

    /// <summary>Puts the view at <paramref name="bounds" />; the label fills it beside the bar, and the text wraps again.</summary>
    public void Layout(Rectangle bounds)
    {
        Scroll.SetBounds(bounds);
        Label.SetBounds(new Rectangle(0, 0, Scroll.ContentWidth, Scroll.ContentHeight));
        Label.Text = Label.Text;
        Scroll.Sync();
    }

    /// <summary>Wraps the text again, and reads the scroll range again, when the face or the window size changed.</summary>
    public void Rewrap()
    {
        if (!Wrapped.Changed)
            return;

        Label.Text = Label.Text;
        Scroll.Sync();
        Wrapped.Mark();
    }
}
