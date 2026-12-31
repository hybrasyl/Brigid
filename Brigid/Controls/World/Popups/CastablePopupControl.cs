#region
using Brigid.Collections;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Rendering;
using Brigid.Systems;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.World.Popups;

/// <summary>
///     The right-click popup for a castable (skill or spell) slot: a from-scratch
///     <see cref="CenteredModalPanel" /> with two tabs.
///     <list type="bullet">
///         <item><b>Lines</b> — the chant-line editor that replaces the <c>lssbook</c> prefab popup. One text box per
///         cast line (skills always have one); Save (or Enter) raises <see cref="OnChantSet" />, which the host
///         persists exactly as before. Escape / Close discards.</item>
///         <item><b>Details</b> — what is worth knowing about an ability you have already learned: live cooldown,
///         cast-line count, and the description from the class's SClass metadata
///         (<see cref="WorldState.AbilityMetadata" />) — see <see cref="CastableDetailsPane" />.</item>
///     </list>
///     The panel is one fixed size for both tabs, so switching never resizes it: six chant rows on Lines (nine is
///     the ceiling — Dark Ages' cap, and Hybrasyl uses at most four; past six it scrolls), and on Details the
///     header rows plus a description window that scrolls through the ten lines Hybrasyl pads it out to. That
///     also drops the legacy popup's per-line-count height juggling and its tiled <c>MidImage</c> strip.
/// </summary>
public sealed class CastablePopupControl : CenteredModalPanel
{
    private const int PANEL_W = 320;

    //sized to hold VISIBLE_LINES chant rows and, on the other tab, the metadata rows plus a description window.
    private const int PANEL_H = 220;

    private const int TAB_W = 72;
    private const int TAB_H = ButtonTiers.NORMAL;
    private const int TAB_GAP = 4;
    private const int TAB_TO_PANE = 6;

    //Dark Ages tops out at nine chant lines and Hybrasyl at four. The wire field (0x17 AddSpell "lines") is a
    //byte, so Show clamps rather than trusting it — a server sending more just loses the extra rows.
    private const int MAX_LINES = 9;

    //rows on screen at once; a longer chant scrolls rather than making the popup taller for every castable.
    private const int VISIBLE_LINES = 6;
    private const int LINE_H = 20;
    private const int LINE_STRIDE = 22;
    private const int CHANT_MAX_LENGTH = 32;
    private const int LINE_TO_BAR = 2;
    private const int SAVE_W = 52;

    private enum CastableTab
    {
        Lines,
        Details
    }

    private const int TAB_COUNT = 2;

    private static readonly string[] TabTitles = ["Lines", "Details"];

    private readonly TabStrip Tabs;
    private readonly UIPanel[] TabPanes = new UIPanel[TAB_COUNT];

    private readonly UITextBox[] TextInputs = new UITextBox[MAX_LINES];
    private ScrollBarControl LineScrollBar = null!;
    private ScrollModel LineScroll = null!;
    private ScrollBarBinder LineBarBinder = null!;
    private readonly TextButton SaveButton;
    private UILabel ReadOnlyNote = null!;
    private readonly CastableDetailsPane Details;

    /// <summary>The note under the lines of a popup that cannot edit them: the chant file of the kind is not read yet.</summary>
    internal const string READ_ONLY_NOTE = "The chant file is not read, so Save is off.";

    private CastableTab Active = CastableTab.Lines;

    //the ability of the editor, by its name: a slot can hold another ability before the save (BRIG-187)
    private string EditingName = string.Empty;
    private bool IsSpell;
    private bool CanEdit;
    private int LineCount;

    /// <summary>True when the popup shows a spell, false for a skill.</summary>
    public bool ShowsSpell => IsSpell;

    /// <summary>Raised when the chant lines are committed. Parameters: the ability's name (with no level), lines, isSpell.</summary>
    public event ChantSetHandler? OnChantSet;

    public CastablePopupControl()
        : base("Castable", PANEL_W, PANEL_H, useTheme: true)
    {
        Name = "castable";

        var content = ContentBounds;
        var pane = new Rectangle(content.X, content.Y + TAB_H + TAB_TO_PANE, content.Width, content.Height - TAB_H - TAB_TO_PANE);

        Tabs = BuildTabRow(content);
        SaveButton = AddBottomBarButton("save", "Save", SAVE_W, Confirm);

        BuildLinesPane(pane);
        Details = BuildDetailsPane(pane);

        SelectTab(CastableTab.Lines);
    }

    private TabStrip BuildTabRow(Rectangle content)
    {
        var strip = new TabStrip(TabTitles, TAB_W, ButtonTier.Normal, TAB_GAP)
        {
            Name = "tabs",
            X = content.X,
            Y = content.Y
        };

        strip.TabClicked += index => SelectTab((CastableTab)index);
        AddChild(strip);

        return strip;
    }

    private void BuildLinesPane(Rectangle pane)
    {
        var content = new InputSlotPane
        {
            Name = "chants",
            X = pane.X,
            Y = pane.Y,
            Width = pane.Width,
            Height = pane.Height
        };

        //the bar sits beside the boxes and is driven by the shared scroll model; it hides when every line fits.
        LineScrollBar = new ScrollBarControl
        {
            Name = "chant_scroll",
            X = pane.Width - ScrollBarControl.DEFAULT_WIDTH,
            Y = 0,
            Height = VISIBLE_LINES * LINE_STRIDE
        };

        var boxWidth = pane.Width - ScrollBarControl.DEFAULT_WIDTH - LINE_TO_BAR;

        for (var i = 0; i < MAX_LINES; i++)
        {
            TextInputs[i] = new UITextBox
            {
                Name = $"chant_{i}",
                X = 0,
                Y = i * LINE_STRIDE,
                Width = boxWidth,
                Height = LINE_H,
                MaxLength = CHANT_MAX_LENGTH,
                Visible = false,
                FocusedBackgroundColor = DialogPalette.InputFocus,
                VerticalAlignment = VerticalAlignment.Center,
                //lets Tab/Shift+Tab traverse the lines through the panel's own tab-stop walk; without it the
                //focused box swallows Tab outright.
                IsTabStop = true
            };

            TextInputs[i].SetForegroundRole(ThemeRoles.InputText);
            content.AddChild(TextInputs[i]);
        }

        content.AddChild(LineScrollBar);

        //the reason for a grey Save, on every HUD: one line under the six rows that show
        ReadOnlyNote = new UILabel
        {
            Name = "read_only_note",
            X = 0,
            Y = pane.Height - TextRenderer.CHAR_HEIGHT,
            Width = boxWidth,
            Height = TextRenderer.CHAR_HEIGHT,
            Text = READ_ONLY_NOTE,
            Visible = false,
            IsHitTestVisible = false
        };

        ReadOnlyNote.SetForegroundRole(ThemeRoles.TextError);
        content.AddChild(ReadOnlyNote);

        LineScroll = new ScrollModel();
        LineBarBinder = new ScrollBarBinder(LineScroll, LineScrollBar);
        LineScroll.Changed += _ => LayoutLines();

        TabPanes[(int)CastableTab.Lines] = content;
        AddChild(content);
    }

    /// <summary>
    ///     Positions the chant boxes for the current scroll offset, showing the <see cref="VISIBLE_LINES" /> rows in
    ///     the window and hiding the rest. Hidden boxes drop out of the tab-stop walk and the slot chrome, so a
    ///     scrolled-away line can neither be focused nor painted.
    /// </summary>
    private void LayoutLines()
    {
        var offset = LineScroll.Offset;

        for (var i = 0; i < MAX_LINES; i++)
        {
            var row = i - offset;
            var onScreen = (i < LineCount) && (row >= 0) && (row < VISIBLE_LINES);

            TextInputs[i].Visible = onScreen;

            if (onScreen)
                TextInputs[i].Y = row * LINE_STRIDE;
        }
    }

    private CastableDetailsPane BuildDetailsPane(Rectangle pane)
    {
        var content = new CastableDetailsPane(pane) { Name = "details" };
        TabPanes[(int)CastableTab.Details] = content;
        AddChild(content);

        return content;
    }

    // ── tabs ──

    private void SelectTab(CastableTab tab)
    {
        Active = tab;
        Tabs.SetSelected((int)tab);

        for (var i = 0; i < TAB_COUNT; i++)
            TabPanes[i].Visible = i == (int)tab;

        //Save only means something on the Lines tab.
        SetBottomBarActions(tab == CastableTab.Lines ? [SaveButton] : []);

        if (tab == CastableTab.Lines)
            FocusLine(0);
        else
            ClearFocus();
    }

    // ── show / hide ──

    /// <summary>
    ///     Opens the popup for a castable slot, on the Lines tab. <paramref name="chants" /> may be shorter than
    ///     <paramref name="lineCount" />; missing lines start empty. When <paramref name="canEdit" /> is false, the lines are
    ///     read-only, Save is disabled, and a note under the lines (when there are lines) says why.
    /// </summary>
    public void Show(
        byte slot,
        string name,
        string level,
        Texture2D? icon,
        string[] chants,
        int lineCount,
        bool isSpell,
        bool canEdit = true)
    {
        EditingName = name;
        IsSpell = isSpell;
        CanEdit = canEdit;
        LineCount = Math.Clamp(lineCount, 0, MAX_LINES);

        SetTitle(name);
        SaveButton.SetEnabled(canEdit);
        ReadOnlyNote.Visible = !canEdit && (LineCount > 0);

        for (var i = 0; i < MAX_LINES; i++)
        {
            TextInputs[i].Text = i < Math.Min(LineCount, chants.Length) ? chants[i] : string.Empty;
            TextInputs[i].IsReadOnly = !canEdit;
        }

        LineScroll.SetMetrics(LineCount, VISIBLE_LINES);
        LineScroll.ScrollToStart();
        LineScrollBar.Visible = LineCount > VISIBLE_LINES;
        LayoutLines();

        Details.Bind(
            slot,
            name,
            level,
            icon,
            isSpell,
            LineCount);
        SelectTab(CastableTab.Lines);
        base.Show();
    }

    public override void Hide()
    {
        if (!Visible)
            return;

        ClearFocus();
        Details.Release();
        base.Hide();
    }

    private void Confirm()
    {
        if (CanEdit)
        {
            var chants = new string[LineCount];

            for (var i = 0; i < LineCount; i++)
                chants[i] = TextInputs[i].Text;

            OnChantSet?.Invoke(EditingName, chants, IsSpell);
        }

        Hide();
    }

    // ── focus ──

    private void FocusLine(int index)
    {
        for (var i = 0; i < MAX_LINES; i++)
            TextInputs[i].IsFocused = (i == index) && (i < LineCount);
    }

    private void ClearFocus()
    {
        foreach (var box in TextInputs)
            box.IsFocused = false;
    }

    /// <summary>
    ///     Routes the wheel to the chant lines. The base absorbs scroll so it can't reach the world, so the Lines
    ///     tab has to claim it here.
    /// </summary>
    public override void OnMouseScroll(MouseScrollEvent e)
    {
        if ((Active == CastableTab.Lines) && (LineCount > VISIBLE_LINES))
            LineScroll.WheelBy(e.Delta);

        e.Handled = true;
    }

    public override void OnKeyDown(KeyDownEvent e)
    {
        if (Active == CastableTab.Lines)
        {
            //Enter commits from the Lines tab only — on Details there is nothing to commit.
            if (e.Key == Keys.Enter)
            {
                Confirm();
                e.Handled = true;

                return;
            }

            base.OnKeyDown(e);

            return;
        }

        //Details: the description gets its clipboard/caret keys first, then the base swallows whatever is left.
        //Escape is the base's (it closes), so it must not reach a pane that is about to be hidden.
        if (e.Key != Keys.Escape)
            Details.ForwardKey(e);

        base.OnKeyDown(e);
    }
}
