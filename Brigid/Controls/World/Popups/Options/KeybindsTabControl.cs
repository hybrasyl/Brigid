#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Controls.World.Hud.Main;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Systems.Keybinds;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Popups.Options;

/// <summary>
///     The Options modal's Keybinds category: Reset All Keybinds, and under it a scrollable, section-grouped list of every rebindable command with
///     its current chord(s) and a per-command reset. A click on a section header folds the section. Wraps the shared
///     <see cref="VirtualizedListView{TItem,TRow}" /> (row pool + scroll bar + wheel), supplying a single
///     row type that renders either a section header or a command row.
///     <para>
///         A command row shows one chord field (single-chord commands) or two — Primary and Alternate — for
///         commands whose default has a secondary (movement). A field click raises <see cref="ChordActivated" />
///         with the slot; the reset button raises <see cref="ResetActivated" />. The host (Options modal) opens
///         the capture modal / applies the reset and calls <see cref="Refresh" /> to repaint.
///     </para>
/// </summary>
internal sealed class KeybindsTabControl : UIPanel
{
    private const int ROW_H = 20;
    private const int ROW_RIGHT_INSET = 4;
    private const int LIST_Y = ButtonTiers.NORMAL + 3;
    private const int RESET_ALL_W = 150;

    //one display row: either a section header or a rebindable command.
    private readonly record struct Row(bool IsHeader, KeybindCatalog.KeybindSection Section, CommandId Command);

    private readonly VirtualizedListView<Row, KeybindRowView> List;
    private readonly KeyLabelStamp KeysNamed = new();

    //the sections that the player folded, for the session of the modal
    private readonly HashSet<KeybindCatalog.KeybindSection> Folded = [];

    /// <summary>Raised when a command's chord field is clicked (the host arms chord capture for that slot).</summary>
    public event Action<CommandId, ChordSlot>? ChordActivated;

    /// <summary>Raised when a command's reset button is clicked (the host resets the binding + persists).</summary>
    public event Action<CommandId>? ResetActivated;

    /// <summary>Raised when the "Reset All Keybinds" button is clicked (the host restores every default + persists).</summary>
    public event Action? ResetAllActivated;

    public KeybindsTabControl(Rectangle bounds)
    {
        X = bounds.X;
        Y = bounds.Y;
        Width = bounds.Width;
        Height = bounds.Height;

        var resetAll = new TextButton("Reset All Keybinds", RESET_ALL_W, ButtonTier.Normal) { Name = "reset_all" };
        resetAll.Clicked += () => ResetAllActivated?.Invoke();
        AddChild(resetAll);

        List = new VirtualizedListView<Row, KeybindRowView>(
            new Rectangle(0, LIST_Y, Width, Height - LIST_Y),
            ROW_H,
            (contentWidth, index) =>
            {
                var row = new KeybindRowView(contentWidth) { Name = $"row_{index}" };
                row.ChordClicked += (id, slot) => ChordActivated?.Invoke(id, slot);
                row.ResetClicked += id => ResetActivated?.Invoke(id);
                row.HeaderClicked += ToggleFold;

                return row;
            },
            BindRow,
            rowInsetRight: ROW_RIGHT_INSET) { Name = "list" };

        AddChild(List);
        List.SetItems(BuildItems());
    }

    /// <summary>The rows of the list now. Internal for the tests.</summary>
    internal int RowCount => List.ItemCount;

    //folds the commands of a section under its header, or shows them again; the list keeps its place
    private void ToggleFold(KeybindCatalog.KeybindSection section)
    {
        if (!Folded.Remove(section))
            Folded.Add(section);

        List.SetItems(BuildItems(), resetScroll: false);
    }

    private List<Row> BuildItems()
    {
        var items = new List<Row>();

        foreach (var section in KeybindCatalog.SectionOrder)
        {
            var entries = KeybindCatalog.Entries.Where(e => e.Section == section).ToList();

            if (entries.Count == 0)
                continue;

            items.Add(new Row(true, section, default));

            if (Folded.Contains(section))
                continue;

            foreach (var entry in entries)
                items.Add(new Row(false, section, entry.Id));
        }

        return items;
    }

    //re-reads Effective(id) live on every bind, so Refresh() repaints current chords after a rebind.
    private void BindRow(KeybindRowView row, VirtualRow<Row> slot)
    {
        if (slot.Kind == VirtualRowKind.Empty)
        {
            row.BindEmpty();

            return;
        }

        var item = slot.Item;

        if (item.IsHeader)
        {
            row.BindHeader(item.Section, Folded.Contains(item.Section));

            return;
        }

        var name = KeybindCatalog.Entry(item.Command)?.DisplayName ?? item.Command.ToString();
        var binding = Keybinds.Effective(item.Command);
        var context = Keybinds.Defaults[item.Command].Context;
        var match = Keybinds.MatchOf(item.Command);
        var primary = KeybindCatalog.Format(binding.Primary, match);

        //flag a slot whose chord collides with another command in the same context (only possible after a user
        //rebind — defaults never collide). The capture modal warns at set-time; this marks it in the overview.
        var primaryConflict = Keybinds.FindConflicts(item.Command, binding.Primary, context).Count > 0;

        //every command exposes an Alternate slot: an empty one shows "—" (click to capture), a set one shows the
        //chord and is clearable. The resolver honors a secondary on any command, so this is a real second binding.
        string secondary;
        var secondaryConflict = false;

        if (binding.Secondary is { } alt)
        {
            secondary = KeybindCatalog.Format(alt, match);
            secondaryConflict = Keybinds.FindConflicts(item.Command, alt, context).Count > 0;
        } else
            secondary = "—";

        row.BindCommand(item.Command, name, primary, primaryConflict, secondary, secondaryConflict);
    }

    /// <summary>Repaints the visible rows, re-reading each command's current chord (call when the tab is shown).</summary>
    public void Refresh()
    {
        KeysNamed.Mark();
        List.Refresh();
    }

    internal void BindRowsNow() => List.BindRowsNow();

    public override void Update(GameTime gameTime)
    {
        //a change of the keyboard layout names the keys again
        if (KeysNamed.Changed)
            Refresh();

        base.Update(gameTime);
    }

    /// <summary>
    ///     A pooled row that renders either a section header (a single spanning label) or a command
    ///     (name · primary chord · optional alternate chord · reset), toggled by
    ///     <see cref="BindHeader" />/<see cref="BindCommand" /> (or blanked by <see cref="BindEmpty" /> for an
    ///     out-of-range slot).
    /// </summary>
    private sealed class KeybindRowView : UIPanel
    {
        private const int LEFT_PAD = 6;
        private const int BUTTON_H = ButtonTiers.NORMAL;
        private const int RESET_W = 24;
        private const int CHORD_W = 92;
        private const int INNER_GAP = 6;

        private readonly UILabel HeaderLabel;
        private readonly UILabel NameLabel;
        private readonly TextButton PrimaryButton;
        private readonly TextButton SecondaryButton;
        private readonly TextButton ResetButton;

        private CommandId Bound;

        //the section of a header row, else null
        private KeybindCatalog.KeybindSection? Section;

        public event Action<CommandId, ChordSlot>? ChordClicked;
        public event Action<CommandId>? ResetClicked;
        public event Action<KeybindCatalog.KeybindSection>? HeaderClicked;

        public KeybindRowView(int width)
        {
            Width = width;
            Height = ROW_H;

            var buttonY = (ROW_H - BUTTON_H) / 2;
            var resetX = width - RESET_W;
            var secondaryX = resetX - INNER_GAP - CHORD_W;
            var primaryX = secondaryX - INNER_GAP - CHORD_W;
            var nameW = primaryX - INNER_GAP - LEFT_PAD;

            HeaderLabel = new UILabel
            {
                Name = "header",
                X = 0,
                Y = 0,
                Width = width,
                Height = ROW_H,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
                Visible = false
            };
            HeaderLabel.SetForegroundRole(ThemeRoles.TextTitle);
            AddChild(HeaderLabel);

            NameLabel = new UILabel
            {
                Name = "name",
                X = LEFT_PAD,
                Y = 0,
                Width = nameW,
                Height = ROW_H,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                CentersCapitals = true,
                IsHitTestVisible = false
            };
            NameLabel.SetForegroundRole(ThemeRoles.Text);
            AddChild(NameLabel);

            PrimaryButton = new TextButton(string.Empty, CHORD_W, ButtonTier.Normal) { Name = "primary" };
            PrimaryButton.X = primaryX;
            PrimaryButton.Y = buttonY;
            PrimaryButton.Clicked += () => ChordClicked?.Invoke(Bound, ChordSlot.Primary);
            AddChild(PrimaryButton);

            SecondaryButton = new TextButton(string.Empty, CHORD_W, ButtonTier.Normal) { Name = "alternate" };
            SecondaryButton.X = secondaryX;
            SecondaryButton.Y = buttonY;
            SecondaryButton.Clicked += () => ChordClicked?.Invoke(Bound, ChordSlot.Secondary);
            AddChild(SecondaryButton);

            ResetButton = new TextButton("↺", RESET_W, ButtonTier.Normal) { Name = "reset" };
            ResetButton.X = resetX;
            ResetButton.Y = buttonY;
            ResetButton.Clicked += () => ResetClicked?.Invoke(Bound);
            AddChild(ResetButton);
        }

        //a command row has its own buttons, so only a click on a header is the row's
        public override void OnClick(ClickEvent e)
        {
            if ((e.Button != MouseButton.Left) || (Section is not { } section) || e.IsRebound)
                return;

            HeaderClicked?.Invoke(section);
            e.Handled = true;
        }

        public void BindEmpty()
        {
            Section = null;
            HeaderLabel.Visible = false;
            NameLabel.Visible = false;
            PrimaryButton.Visible = false;
            SecondaryButton.Visible = false;
            ResetButton.Visible = false;
        }

        public void BindHeader(KeybindCatalog.KeybindSection section, bool folded)
        {
            Section = section;
            HeaderLabel.Text = HudText.FoldHeader(KeybindCatalog.SectionLabel(section), folded);
            HeaderLabel.Visible = true;
            NameLabel.Visible = false;
            PrimaryButton.Visible = false;
            SecondaryButton.Visible = false;
            ResetButton.Visible = false;
        }

        public void BindCommand(CommandId id, string name, string primary, bool primaryConflict, string? secondary, bool secondaryConflict)
        {
            Bound = id;
            Section = null;
            NameLabel.Text = name;
            PrimaryButton.SetText(primary);
            PrimaryButton.SetTextColor(primaryConflict ? TextColors.Warning : null);
            HeaderLabel.Visible = false;
            NameLabel.Visible = true;
            PrimaryButton.Visible = true;
            ResetButton.Visible = true;

            //secondary field shown only for two-chord commands; single-chord rows leave the slot empty.
            if (secondary is null)
                SecondaryButton.Visible = false;
            else
            {
                SecondaryButton.SetText(secondary);
                SecondaryButton.SetTextColor(secondaryConflict ? TextColors.Warning : null);
                SecondaryButton.Visible = true;
            }
        }
    }
}
