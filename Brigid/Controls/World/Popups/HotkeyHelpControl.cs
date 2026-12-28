#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Systems.Keybinds;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.World.Popups;

/// <summary>
///     The hotkey help of the retail layouts (BRIG-156 E4), at the places of the control file <c>_nhotkem</c>: a keyboard, and
///     above it what the keys under the pointer do now (<see cref="KeyBoardHelp" />). The keys that do something explain
///     themselves with their group, as on retail; the others are dim. X, Escape, Enter and the two help keys close it. New
///     has the Help window.
/// </summary>
public sealed class HotkeyHelpControl : CenteredModalPanel
{
    private const string HINT = "Point at a key to see what it does.";
    private const string REBIND_HINT = "To change a key, open the Keybinds tab of the settings.";

    private const int LINE_H = 14;
    private const int BOX_PADDING = 8;
    private const int KEY_GAP = 10;
    private const int COMMAND_COLUMNS = 2;

    private static readonly Rectangle ExplanationPlace = new(36, 43, 536, 225);
    private static readonly Rectangle KeyboardPlace = new(34, 279, KeyBoardHelp.WIDTH, KeyBoardHelp.HEIGHT);

    private readonly HudBox Explanation = new("explanation", ExplanationPlace);
    private readonly UILabel Hint = ThemedText.Label("hint", ThemeRoles.TextDisabled);
    private readonly List<(BoardKey Key, BorderedLabel Label)> Board = [];
    private readonly List<(UILabel Keys, UILabel Text)> Lines = [];
    private readonly KeyLabelStamp KeysNamed = new();
    private readonly FontGenerationStamp Measured = new();
    private BoardKey? Pointed;
    private int LinesShown;

    public HotkeyHelpControl()
        : base("Hotkeys", ChaosGame.VIRTUAL_WIDTH, ChaosGame.VIRTUAL_HEIGHT, ModalFrame.TitleRow)
    {
        Name = "hotkey_help";
        AddChild(Explanation);

        Hint.Text = HINT;
        Hint.SetBounds(new Rectangle(BOX_PADDING, BOX_PADDING, ExplanationPlace.Width - 2 * BOX_PADDING, LINE_H));
        Explanation.AddChild(Hint);

        var keyboard = new UIPanel { Name = "keyboard" };
        keyboard.SetBounds(KeyboardPlace);
        AddChild(keyboard);

        foreach (var key in KeyBoardHelp.Board)
        {
            var label = new BorderedLabel(ButtonTier.Normal)
            {
                Name = $"key_{key.Key.ToString().ToLowerInvariant()}",
                PaddingLeft = 0,
                PaddingRight = 0,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            label.SetBounds(key.Bounds);
            label.PointerEntered += _ => Explain(key);
            label.PointerLeft += _ => StopExplaining(key);
            Board.Add((key, label));
            keyboard.AddChild(label);
        }

        var rebindHint = ThemedText.Label("rebind_hint", ThemeRoles.TextDisabled, HorizontalAlignment.Center);
        rebindHint.Text = REBIND_HINT;
        rebindHint.SetBounds(new Rectangle(ExplanationPlace.X, KeyboardPlace.Bottom + 6, ExplanationPlace.Width, LINE_H));
        AddChild(rebindHint);
    }

    /// <summary>The lines that show. Internal for the tests.</summary>
    internal IReadOnlyList<KeyHelpLine> ShownLines => [.. Lines.Take(LinesShown).Select(line => new KeyHelpLine(line.Keys.Text, line.Text.Text))];

    public override void Show()
    {
        Pointed = null;
        Refresh();
        base.Show();
    }

    public override void Update(GameTime gameTime)
    {
        if (Visible && (KeysNamed.Changed || Measured.Changed))
            Refresh();

        base.Update(gameTime);
    }

    public override void OnKeyDown(KeyDownEvent e)
    {
        //the help is on the control stack, which blocks the world keys, so the help keys close it here
        if ((e.Key == Keys.Enter) || Keybinds.Matches(e, CommandId.World_ToggleHelp) || Keybinds.Matches(e, CommandId.World_HelpMerchant))
        {
            CloseByPlayer();
            e.Handled = true;

            return;
        }

        base.OnKeyDown(e);
    }

    //names the keys, dims the keys with no use, and explains the pointed key again
    private void Refresh()
    {
        KeysNamed.Mark();
        Measured.Mark();
        var used = KeyBoardHelp.UsedKeys();

        foreach (var (key, label) in Board)
        {
            label.Text = key.Label;
            label.SetEnabled(used.Contains(key.Key));
        }

        ShowKeys();
    }

    private void Explain(BoardKey key)
    {
        Pointed = key;
        ShowKeys();
    }

    private void StopExplaining(BoardKey key)
    {
        //the pointer can be on the next key already
        if (Pointed != key)
            return;

        Pointed = null;
        ShowKeys();
    }

    private void ShowKeys()
    {
        IReadOnlyList<BoardKey> keys = Pointed is { } pointed ? KeyBoardHelp.GroupOf(pointed) : [];

        foreach (var (key, label) in Board)
            label.Selected = label.Enabled && keys.Contains(key);

        LinesShown = 0;
        Hint.Visible = keys.Count == 0;

        //with no key under the pointer, the keys that the keyboard does not have show under the hint
        var lines = keys.Count == 0 ? KeyBoardHelp.OtherKeys() : KeyBoardHelp.LinesOf(keys);
        var top = BOX_PADDING + (Hint.Visible ? 2 * LINE_H : 0);
        var rows = (lines.Count + COMMAND_COLUMNS - 1) / COMMAND_COLUMNS;

        for (var column = 0; column < COMMAND_COLUMNS; column++)
            ShowColumn([.. lines.Skip(column * rows).Take(rows)], column, COMMAND_COLUMNS, top);

        if (keys.Any(key => key.Group == KeyBoardHelp.NUMBER_GROUP))
            for (var column = 0; column < EmoteKeys.Groups.Length; column++)
            {
                var group = EmoteKeys.Groups[column];
                ShowColumn(
                    [.. group.Emotes.Select((emote, index) => new KeyHelpLine(EmoteKeys.KeyTextOf(group, index), EmoteKeys.NameOf(emote)))],
                    column,
                    EmoteKeys.Groups.Length,
                    top + rows * LINE_H + LINE_H / 2);
            }

        for (var i = LinesShown; i < Lines.Count; i++)
            Lines[i].Keys.Visible = Lines[i].Text.Visible = false;
    }

    //a column of lines, with the texts at the right of its widest keys
    private void ShowColumn(IReadOnlyList<KeyHelpLine> lines, int column, int columns, int top)
    {
        if (lines.Count == 0)
            return;

        var width = (ExplanationPlace.Width - 2 * BOX_PADDING) / columns;
        var left = BOX_PADDING + column * width;
        var keysWidth = lines.Max(static line => TextRenderer.MeasureWidth(line.Keys)) + KEY_GAP;

        for (var row = 0; row < lines.Count; row++)
        {
            var (keys, text) = NextLine();
            var y = top + row * LINE_H;
            keys.Text = lines[row].Keys;
            keys.SetBounds(new Rectangle(left, y, keysWidth, LINE_H));
            text.Text = lines[row].Text;
            text.SetBounds(new Rectangle(left + keysWidth, y, width - keysWidth, LINE_H));
        }
    }

    private (UILabel Keys, UILabel Text) NextLine()
    {
        if (LinesShown == Lines.Count)
        {
            var added = (ThemedText.Label($"line_keys_{LinesShown}", ThemeRoles.TextTitle), ThemedText.Label($"line_text_{LinesShown}", ThemeRoles.Text));
            Lines.Add(added);
            Explanation.AddChild(added.Item1);
            Explanation.AddChild(added.Item2);
        }

        var line = Lines[LinesShown++];
        line.Keys.Visible = line.Text.Visible = true;

        return line;
    }
}
