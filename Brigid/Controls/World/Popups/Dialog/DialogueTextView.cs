#region
using Brigid.Controls.Components;
using Brigid.Controls.Scrolling;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Popups.Dialog;

/// <summary>
///     The text of the Dialogue window (BRIG-201) in a scroll view: the portrait at the top left, and the text that flows
///     around it, beside the portrait for its first lines and the full width under it. With no portrait the text has the
///     full width. The portrait scrolls with the text. A new face or window size wraps the text again
///     (<see cref="Rewrap" />).
/// </summary>
internal sealed class DialogueTextView : IScrollSource
{
    public const int PORTRAIT = 64;
    private const int GAP = 6;

    /// <summary>The lines beside the portrait: the portrait is 64 px high, so 6 lines of 12 px clear it.</summary>
    internal const int BESIDE_LINES = (PORTRAIT + TextRenderer.CHAR_HEIGHT - 1) / TextRenderer.CHAR_HEIGHT;

    private readonly UIPanel Flow;
    private readonly UILabel Beside;
    private readonly UILabel Under;
    private readonly FontGenerationStamp Wrapped = new();
    private string Text = string.Empty;
    private int Lines;

    //the text wraps around the portrait only when one shows
    private bool WrappedAroundPortrait;

    public DialogueTextView()
    {
        Scroll = new ScrollView { Name = "text" };
        Flow = new UIPanel { Name = "flow", IsPassThrough = true };

        Portrait = new NpcPortraitView { Name = "portrait" };
        Portrait.SetBounds(new Rectangle(0, 0, PORTRAIT, PORTRAIT));
        Flow.AddChild(Portrait);

        Beside = NewLabel("beside");
        Under = NewLabel("under");
        Flow.AddChild(Beside);
        Flow.AddChild(Under);

        Scroll.AddChild(Flow);
        Scroll.SetSource(this);
    }

    public ScrollView Scroll { get; }

    public NpcPortraitView Portrait { get; }

    /// <summary>The lines beside the portrait and under it. Internal for the tests.</summary>
    internal (string Beside, string Under) ShownLines => (Beside.Text, Under.Text);

    //the width of the text beside the bar, and beside the portrait
    private int FullWidth => Math.Max(0, Scroll.ContentWidth);
    private int NarrowWidth => Math.Max(0, FullWidth - PORTRAIT - GAP);

    public int ContentExtent => Portrait.HasPortrait ? Math.Max(Lines, BESIDE_LINES) : Lines;

    public int ViewportExtent => Math.Max(1, Scroll.Height / TextRenderer.CHAR_HEIGHT);

    public int Step => 1;

    public void ApplyOffset(int offset) => Flow.Y = -offset * TextRenderer.CHAR_HEIGHT;

    /// <summary>Puts the view at <paramref name="bounds" /> and wraps the text again.</summary>
    public void Layout(Rectangle bounds)
    {
        Scroll.SetBounds(bounds);
        Scroll.Layout();
        Fill();
    }

    /// <summary>Shows <paramref name="text" /> around the portrait that shows, scrolled to the top.</summary>
    public void Show(string text)
    {
        Text = text;
        Fill();
        Scroll.ScrollToStart();
    }

    /// <summary>Wraps the text again when the face, the window size or the portrait changed.</summary>
    public void Rewrap()
    {
        if (Wrapped.Changed || (Portrait.HasPortrait != WrappedAroundPortrait))
            Fill();
    }

    private void Fill()
    {
        var portrait = Portrait.HasPortrait;
        Portrait.Visible = portrait;
        WrappedAroundPortrait = portrait;

        var (besideLines, underLines) = Split(Text, FullWidth, portrait);
        var beside = besideLines.Count;
        var under = underLines.Count;
        Lines = beside + under;

        Beside.Visible = beside > 0;
        Beside.SetBounds(new Rectangle(PORTRAIT + GAP, 0, NarrowWidth, beside * TextRenderer.CHAR_HEIGHT));
        Beside.Text = string.Join("\n", besideLines);

        var underTop = portrait ? BESIDE_LINES * TextRenderer.CHAR_HEIGHT : 0;
        Under.Visible = under > 0;
        Under.SetBounds(new Rectangle(0, underTop, FullWidth, under * TextRenderer.CHAR_HEIGHT));
        Under.Text = string.Join("\n", underLines);

        Flow.SetBounds(new Rectangle(0, Flow.Y, FullWidth, Math.Max(underTop + under * TextRenderer.CHAR_HEIGHT, portrait ? PORTRAIT : 0)));
        Scroll.Sync();
        Wrapped.Mark();
    }

    /// <summary>
    ///     The lines of <paramref name="text" /> in a view <paramref name="fullWidth" /> wide: with a portrait, the first lines
    ///     are beside it, as wide as the view less the portrait, and the rest are under it at the full width.
    /// </summary>
    internal static (IReadOnlyList<string> Beside, IReadOnlyList<string> Under) Split(string text, int fullWidth, bool portrait)
    {
        if (!portrait)
            return ([], TextRenderer.WrapText(text, fullWidth));

        var narrow = Math.Max(0, fullWidth - PORTRAIT - GAP);
        var lines = TextRenderer.WrapText(text, line => line < BESIDE_LINES ? narrow : fullWidth);
        var beside = Math.Min(BESIDE_LINES, lines.Count);

        return (lines.Take(beside).ToList(), lines.Skip(beside).ToList());
    }

    private static UILabel NewLabel(string name)
    {
        var label = new UILabel
        {
            Name = name,
            WordWrap = true,
            IsHitTestVisible = false
        };
        label.SetForegroundRole(ThemeRoles.Text);

        return label;
    }
}
