#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Systems;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>
///     One toast of the new HUD (BRIG-162), in a <see cref="ThemeRoles.FramePopup" /> frame, else the flat frame: the icon
///     at the left and one or two lines of text. A longer text ends in an ellipsis on the second line. The toast keeps
///     its size under any theme. A click asks to open the source of the toast; a right-click asks to close it.
/// </summary>
internal sealed class ToastControl : FramePanel
{
    private const int MAX_LINES = 2;

    private readonly UILabel[] Lines = new UILabel[MAX_LINES];
    private readonly FontGenerationStamp Fitted = new();

    //the toast that showed when the button went down: a click acts only on that toast
    private ShownToast? Pressed;

    public ToastControl()
    {
        Visible = false;
        Width = MainHudLayout.Toast.Width;
        Height = MainHudLayout.Toast.Height;

        //an icon is content: its new art shows on any host, themed or not
        Icon = new RoleIcon { Name = "icon" };
        Icon.SetBounds(MainHudLayout.ToastIcon);
        AddChild(Icon);

        for (var i = 0; i < MAX_LINES; i++)
        {
            var line = HudText.Label($"line_{i + 1}", ThemeRoles.Text);
            line.ShrinkToFit = false;
            line.X = MainHudLayout.ToastText.X;
            line.Width = MainHudLayout.ToastText.Width;
            line.Height = TextRenderer.CHAR_HEIGHT;
            Lines[i] = line;
            AddChild(line);
        }
    }

    protected override string FrameRole => ThemeRoles.FramePopup;

    /// <summary>The icon of the toast. Internal for the tests.</summary>
    internal RoleIcon Icon { get; }

    /// <summary>The toast that shows, or null.</summary>
    public ShownToast? Shown { get; private set; }

    /// <summary>The text of each line that shows. Internal for the tests.</summary>
    internal IEnumerable<string> LineTexts => Lines.Where(line => line.Visible).Select(line => line.Text);

    /// <summary>Raised when the player clicks the toast.</summary>
    public event Action<ShownToast>? OpenRequested;

    /// <summary>Raised when the player right-clicks the toast.</summary>
    public event Action<ShownToast>? CloseRequested;

    /// <summary>Shows <paramref name="shown" />; a toast that already shows keeps its lines.</summary>
    public void Show(ShownToast shown)
    {
        Visible = true;

        if (ReferenceEquals(Shown, shown) && !Fitted.Changed)
            return;

        Shown = shown;
        Icon.Role = shown.Toast.IconRole;
        Fit(shown.Toast.Text);
    }

    /// <summary>Shows no toast.</summary>
    public void Clear()
    {
        Shown = null;
        Pressed = null;
        Icon.Role = null;
        Visible = false;
    }

    public override void ResetInteractionState()
    {
        Pressed = null;
        base.ResetInteractionState();
    }

    public override void OnMouseDown(MouseDownEvent e)
    {
        Pressed = Shown;
        e.Handled = true;
    }

    public override void OnClick(ClickEvent e)
    {
        var pressed = Pressed;
        Pressed = null;

        if ((Shown is not { } shown) || !ReferenceEquals(shown, pressed))
            return;

        if (e.Button == MouseButton.Left)
            OpenRequested?.Invoke(shown);
        else if (e.Button == MouseButton.Right)
            CloseRequested?.Invoke(shown);

        e.Handled = true;
    }

    public override void Update(GameTime gameTime)
    {
        if (Visible && Shown is { } shown && Fitted.Changed)
            Fit(shown.Toast.Text);

        base.Update(gameTime);
    }

    //wraps the text at the width of a line, as the line draws it: the first two lines show, and a second line with more
    //text after it ends in an ellipsis. One line centres in the height of the toast
    private void Fit(string text)
    {
        var width = MainHudLayout.ToastText.Width;
        var wrapped = TextRenderer.WrapText(text, width);
        var shown = wrapped.Take(MAX_LINES).ToArray();

        if (wrapped.Count > MAX_LINES)
            shown[MAX_LINES - 1] = TextRenderer.FitWithEllipsis(string.Join(" ", wrapped.Skip(MAX_LINES - 1)), width, Lines[0].MeasureText);

        var top = (Height - shown.Length * TextRenderer.CHAR_HEIGHT) / 2;

        for (var i = 0; i < MAX_LINES; i++)
        {
            var line = Lines[i];
            line.Visible = i < shown.Length;
            line.Text = i < shown.Length ? shown[i] : string.Empty;
            line.Y = top + i * TextRenderer.CHAR_HEIGHT;
        }

        Fitted.Mark();
    }
}
