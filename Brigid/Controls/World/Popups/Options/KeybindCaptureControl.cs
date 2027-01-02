#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Rendering;
using Brigid.Systems.Keybinds;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.World.Popups.Options;

/// <summary>
///     A small capture modal for rebinding one chord slot of a command. Opened from the Keybinds tab via
///     <see cref="Show(CommandId,ChordSlot)" />; it live-captures the next non-modifier keystroke through
///     <see cref="Keybinds.ChordFromEvent" />, echoes the chord it read plus a reserved/conflict status, and
///     commits on Set — raising <see cref="Committed" /> for the host to apply + persist. Escape or Close
///     cancels without changing anything. Sits on top of the Options modal in the control stack, so it captures
///     keys while the tab behind it stays put.
/// </summary>
internal sealed class KeybindCaptureControl : CenteredModalPanel
{
    private const int PANEL_W = 320;
    private const int PANEL_H = 150;
    private const int SET_W = 52;

    private readonly UILabel PromptLabel;
    private readonly UILabel CapturedLabel;
    private readonly UILabel StatusLabel;
    private readonly TextButton SetButton;

    private CommandId Command;
    private ChordSlot Slot;
    private KeyChord? Captured;
    private readonly KeyLabelStamp KeysNamed = new();

    /// <summary>Raised when the user commits a captured chord (command, slot, chord). Never raised on cancel.</summary>
    public event Action<CommandId, ChordSlot, KeyChord>? Committed;

    public KeybindCaptureControl() : base("Rebind Key", PANEL_W, PANEL_H, useTheme: true)
    {
        Name = "keybind_capture";
        var content = ContentBounds;

        PromptLabel = new UILabel
        {
            Name = "prompt",
            X = content.X,
            Y = content.Y + 4,
            Width = content.Width,
            Height = TextRenderer.CHAR_HEIGHT,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        PromptLabel.SetForegroundRole(ThemeRoles.Text);
        AddChild(PromptLabel);

        CapturedLabel = new UILabel
        {
            Name = "captured",
            X = content.X,
            Y = content.Y + content.Height / 2 - TextRenderer.CHAR_HEIGHT / 2,
            Width = content.Width,
            Height = TextRenderer.CHAR_HEIGHT,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        CapturedLabel.SetForegroundRole(ThemeRoles.TextSelected);
        AddChild(CapturedLabel);

        StatusLabel = new UILabel
        {
            Name = "status",
            X = content.X,
            Y = content.Bottom - TextRenderer.CHAR_HEIGHT - 2,
            Width = content.Width,
            Height = TextRenderer.CHAR_HEIGHT,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        AddChild(StatusLabel);

        SetButton = AddBottomBarButton("set", "Set", SET_W, ApplyCapture);
    }

    //the base parameterless Show() would reveal the modal with stale Command/Slot/Captured; capture is always
    //opened for a specific command via the two-arg overload, so guard the paramterless path.
    public override void Show() =>
        throw new InvalidOperationException($"{nameof(KeybindCaptureControl)} must be opened via Show(CommandId, ChordSlot).");

    /// <summary>Opens the modal to capture a new chord for one slot of <paramref name="command" />.</summary>
    public void Show(CommandId command, ChordSlot slot)
    {
        Command = command;
        Slot = slot;
        Captured = null;

        var name = KeybindCatalog.Entry(command)?.DisplayName ?? command.ToString();

        //every command now exposes both a primary and an alternate slot, so label by slot, not by whether the
        //default happened to ship a secondary.
        var slotLabel = slot == ChordSlot.Primary ? "Primary" : "Alternate";

        SetTitle($"Rebind — {name}");
        PromptLabel.Text = $"{name} · {slotLabel}";
        CapturedLabel.Text = "Press a key…";
        CapturedLabel.SetForegroundRole(ThemeRoles.TextDisabled);
        StatusLabel.Text = string.Empty;
        SetButton.SetEnabled(false);

        base.Show();
    }

    public override void OnKeyDown(KeyDownEvent e)
    {
        if (e.Key == Keys.Escape)
        {
            Hide();
            e.Handled = true;

            return;
        }

        //ChordFromEvent returns null for a bare modifier press — keep waiting for a real key rather than
        //recording Shift/Ctrl/Alt on their own.
        if (Keybinds.IsReserved(e.Key))
            RefuseReserved(e.Key);
        else if (Keybinds.ChordFromEvent(e, Keybinds.MatchOf(Command)) is { } chord)
        {
            Captured = chord;
            UpdateCapturedDisplay(chord);
        }

        //swallow every key while capturing so nothing behind the modal reacts (the Options tab, world hotkeys).
        e.Handled = true;
    }

    public override void Update(GameTime gameTime)
    {
        //a change of the keyboard layout names the captured key again
        if (KeysNamed.Changed && Captured is { } chord)
            UpdateCapturedDisplay(chord);

        base.Update(gameTime);
    }

    private void UpdateCapturedDisplay(KeyChord chord)
    {
        KeysNamed.Mark();
        CapturedLabel.Text = KeybindCatalog.Format(chord, Keybinds.MatchOf(Command));
        CapturedLabel.SetForegroundRole(ThemeRoles.TextSelected);

        var context = Keybinds.Defaults[Command].Context;

        //soft warnings — the bind is allowed but flagged, so a green "OK" never hides a live collision:
        //  · a key that a text command takes from the player's typing, in every text field, or
        //  · a conflict (another command fires on the same keystroke).
        var warnings = new List<string>();

        if ((context == KeybindContext.TextEditing) && chord.TypesText)
            warnings.Add("You can then not type this key");

        var conflicts = Keybinds.FindConflicts(Command, chord, context);

        if (conflicts.Count > 0)
            warnings.Add($"Also used by: {string.Join(", ", conflicts.Select(id => KeybindCatalog.Entry(id)?.DisplayName ?? id.ToString()))}");

        if (warnings.Count > 0)
        {
            StatusLabel.Text = string.Join(" · ", warnings);
            StatusLabel.ForegroundColor = TextColors.Warning;
        } else
        {
            StatusLabel.Text = "OK";
            StatusLabel.ForegroundColor = LegendColors.SpringGreen;
        }

        SetButton.SetEnabled(true);
    }

    //a command on such a key would never run alone, so the capture keeps no chord
    private void RefuseReserved(Keys key)
    {
        Captured = null;
        CapturedLabel.Text = KeybindCatalog.KeyName(key);
        CapturedLabel.SetForegroundRole(ThemeRoles.TextDisabled);
        StatusLabel.Text = "The client uses this key";
        StatusLabel.ForegroundColor = TextColors.Warning;
        SetButton.SetEnabled(false);
    }

    private void ApplyCapture()
    {
        if (Captured is { } chord)
            Committed?.Invoke(Command, Slot, chord);

        Hide();
    }
}
