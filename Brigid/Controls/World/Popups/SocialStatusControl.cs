#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Data.Repositories;
using Brigid.Rendering;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.World.Popups;

/// <summary>
///     The social status picker of the retail layouts (BRIG-156 E4), at the places of the control file <c>lemot</c>: a button
///     for each status with its <c>icon.status.*</c> art, and the name of the status under the pointer, else of the player's
///     status. A click picks a status and closes the picker; Escape closes it. New has the drop-down of the Community window.
/// </summary>
public sealed class SocialStatusControl : FramePanel
{
    private const int WIDTH = 150;
    private const int HEIGHT = 56;
    private const int BUTTON = 18;

    private static readonly Point FirstButton = new(3, 9);
    private static readonly Rectangle NamePlace = new(6, 30, 137, 12);

    private readonly IconButton[] Buttons = new IconButton[ThemeRoles.StatusIcons.Length];
    private readonly UILabel NameText = ThemedText.Label("status_name", ThemeRoles.Text, HorizontalAlignment.Center);
    private SocialStatus Current;

    public SocialStatusControl()
    {
        Name = "social_status";
        Visible = false;
        UseTheme = true;
        UsesControlStack = true;
        ZIndex = 2;
        SetBounds(new Rectangle(0, 0, WIDTH, HEIGHT));

        for (var i = 0; i < Buttons.Length; i++)
        {
            var status = (SocialStatus)i;
            var button = new IconButton(ThemeRoles.StatusIcons[i], new Rectangle(FirstButton.X + i * BUTTON, FirstButton.Y, BUTTON, BUTTON))
            {
                Name = $"status_{i}"
            };
            button.Clicked += () => Pick(status);
            button.PointerEntered += _ => ShowName(status);
            button.PointerLeft += _ => ShowName(Current);
            Buttons[i] = button;
            AddChild(button);
        }

        NameText.SetBounds(NamePlace);
        AddChild(NameText);
    }

    protected override string FrameRole => ThemeRoles.FramePopup;

    /// <summary>The player picked a status.</summary>
    public event Action<SocialStatus>? StatusPicked;

    /// <summary>Opens the picker with <paramref name="current" /> as the player's status.</summary>
    public void Show(SocialStatus current)
    {
        Current = current;

        for (var i = 0; i < Buttons.Length; i++)
            Buttons[i].IsSelected = i == (byte)current;

        ShowName(current);
        InputDispatcher.Instance?.PushControl(this);
        Visible = true;
    }

    public void Hide()
    {
        InputDispatcher.Instance?.RemoveControl(this);
        Visible = false;
    }

    public override void OnKeyDown(KeyDownEvent e)
    {
        if (e.Key != Keys.Escape)
            return;

        Hide();
        e.Handled = true;
    }

    private void Pick(SocialStatus status)
    {
        Hide();
        StatusPicked?.Invoke(status);
    }

    private void ShowName(SocialStatus status) => NameText.Text = UiComponentRepository.GetSocialStatusName(status);
}
