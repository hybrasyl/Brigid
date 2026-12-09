#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.ViewModel;
using Chaos.Extensions.Common;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>
///     The group unit frames of the new HUD (BRIG-200, D50) at the top left of the world, under the panels. They show the
///     group mates (<see cref="GroupState.Mates" />), not the player, and hide while the player has no mates. For 1 to 4
///     mates a frame each, for 5 or more a grid of 3 × 3 small frames, and from the tenth mate the last cell shows "+N".
///     Retail sends only the names and the health in percent of a mate on the screen (<see cref="GroupState.HealthOf" />),
///     so a frame shows the name and that health, and an empty bar while no health is known; a later card adds the level,
///     the class and the mana when a server sends them (Sabrael, 2026-12-08). The fold
///     button folds the frames to the row of the buttons (<see cref="FoldChanged" />, kept in <c>brigid.cfg</c>), and + asks
///     for Group Recruitment. A right click on a frame asks for the player menu, with Kick for the leader.
/// </summary>
internal sealed class GroupFramesControl : UIPanel
{
    private readonly GroupState Group;
    private readonly GroupMateFrame[] Frames = new GroupMateFrame[MainHudLayout.GROUP_GRID_CELLS];
    private readonly TextButton FoldButton;
    private readonly TextButton AddButton;

    /// <param name="group">The group of the player.</param>
    /// <param name="tooltip">The tooltip of the HUD, which shows the name and the health of a frame.</param>
    /// <param name="folded">True when the player folded the frames in an earlier session.</param>
    public GroupFramesControl(GroupState group, HudTooltip tooltip, bool folded)
    {
        Name = "group_frames";
        Group = group;
        Folded = folded;
        IsPassThrough = true;
        Visible = false;

        for (var i = 0; i < Frames.Length; i++)
        {
            var frame = new GroupMateFrame { Name = $"frame_{i}" };
            frame.MenuRequested += (name, x, y) => MenuRequested?.Invoke(name, x, y);
            frame.PointerEntered += _ => tooltip.ShowAtPointer(frame, frame.TooltipLines);
            frame.PointerLeft += _ => tooltip.HideFor(frame);
            Frames[i] = frame;
            AddChild(frame);
        }

        FoldButton = new TextButton("<<", MainHudLayout.GROUP_FOLD_WIDTH, MainHudLayout.GROUP_BUTTON_HEIGHT) { Name = "fold" };
        FoldButton.TooltipLines = ButtonTooltip.Text(() => Folded ? "Show the group frames" : "Fold the group frames");
        FoldButton.Clicked += () => SetFolded(!Folded);
        AddChild(FoldButton);

        AddButton = new TextButton("+", MainHudLayout.GROUP_ADD_WIDTH, MainHudLayout.GROUP_BUTTON_HEIGHT) { Name = "recruit" };
        AddButton.TooltipLines = ButtonTooltip.Text("Group Recruitment");
        AddButton.Clicked += () => RecruitmentRequested?.Invoke();
        AddChild(AddButton);

        //the frames hide while the player has no mates, and a hidden control gets no update, so they follow the group's
        //events (on the game thread, from the packet handlers) and not the update
        Group.Changed += Refresh;
        Group.HealthChanged += ShowHealth;
        Refresh();
    }

    /// <summary>True while the frames are folded to the row of the buttons.</summary>
    public bool Folded { get; private set; }

    /// <summary>The fold button changed the fold; the world screen saves it.</summary>
    public event Action<bool>? FoldChanged;

    /// <summary>+: the world screen opens Group Recruitment.</summary>
    public event Action? RecruitmentRequested;

    /// <summary>A right click on a frame: the player menu for the mate at a point of the screen.</summary>
    public event Action<string, int, int>? MenuRequested;

    internal IEnumerable<GroupMateFrame> FramesShown => Frames.Where(frame => frame.Visible);

    internal TextButton Fold => FoldButton;

    internal TextButton Recruit => AddButton;

    public override void Dispose()
    {
        Group.Changed -= Refresh;
        Group.HealthChanged -= ShowHealth;

        base.Dispose();
    }

    private void SetFolded(bool folded)
    {
        Folded = folded;
        Refresh();
        FoldChanged?.Invoke(folded);
    }

    //a health bar changes the bar of one mate, or of every mate (null), with no new layout: health bars come often in a fight
    private void ShowHealth(string? name)
    {
        foreach (var frame in Frames)
            if (frame is { Visible: true, MateShown: { } mate } && ((name is null) || mate.EqualsI(name)))
                frame.Show(mate, Group.HealthOf(mate));
    }

    private void Refresh()
    {
        var mates = Group.Mates();
        Visible = mates.Count > 0;

        var layout = MainHudLayout.GroupFramesIn(mates.Count, Folded);
        SetBounds(layout.Box);

        //the last cell of a full grid stands for the mates that have no cell
        var cells = layout.Frames.Count;
        var overflowCell = mates.Count > cells ? cells - 1 : -1;

        for (var i = 0; i < Frames.Length; i++)
        {
            var frame = Frames[i];
            frame.Visible = i < cells;

            if (!frame.Visible)
                continue;

            frame.Place(layout.Frames[i]);

            if (i == overflowCell)
                frame.ShowOverflow(mates.Count - overflowCell);
            else
                frame.Show(mates[i], Group.HealthOf(mates[i]));
        }

        FoldButton.SetText(Folded ? ">>" : "<<");
        FoldButton.SetBounds(layout.Fold);
        AddButton.SetBounds(layout.Add);
    }
}

/// <summary>
///     A frame of the group unit frames: the mate's name and the health bar with the percent. The last cell of a full grid
///     shows "+N" for the mates that have no cell.
/// </summary>
internal sealed class GroupMateFrame : UIPanel
{
    private readonly UILabel NameText;
    private readonly HudMeter Health;
    private string? Mate;
    private byte? HealthPercent;

    public GroupMateFrame()
    {
        Visible = false;

        NameText = HudText.Label("name", ThemeRoles.Text);
        AddChild(NameText);

        Health = new HudMeter("health", Rectangle.Empty, ThemeRoles.HudHealthTrack, ThemeRoles.HudHealthFill, DialogPalette.HealthFill);
        AddChild(Health);
    }

    /// <summary>A right click on the frame of a mate: the name and the point of the screen.</summary>
    public event Action<string, int, int>? MenuRequested;

    /// <summary>The name of the mate, or null for the "+N" cell.</summary>
    internal string? MateShown => Mate;

    internal string NameShown => NameText.Text;

    internal string HealthShown => Health.Visible ? Health.Value : string.Empty;

    internal float HealthFill => Health.Fraction;

    /// <summary>Puts the frame at <paramref name="bounds" />.</summary>
    public void Place(Rectangle bounds)
    {
        SetBounds(bounds);
        NameText.SetBounds(MainHudLayout.GroupFrameName(bounds.Width));
        Health.SetBounds(MainHudLayout.GroupFrameHealth(bounds.Width));
    }

    /// <summary>Shows a mate and the health in percent, or an empty bar with no value when the health is not known.</summary>
    public void Show(string name, byte? healthPercent)
    {
        Mate = name;
        HealthPercent = healthPercent;
        NameText.Text = name;
        Health.Visible = true;
        Health.SetFill(healthPercent is { } percent ? percent / 100f : 0f);
        Health.Value = healthPercent is { } shown ? $"{shown}%" : string.Empty;
    }

    /// <summary>Shows "+N" for <paramref name="count" /> mates that have no cell.</summary>
    public void ShowOverflow(int count)
    {
        Mate = null;
        HealthPercent = null;
        NameText.Text = $"+{count}";
        Health.Visible = false;
    }

    /// <summary>
    ///     The lines of the tooltip: the full name, which a small cell can cut, and the health. A health bar comes only when
    ///     the health changes, so a mate on the screen can have no known health.
    /// </summary>
    public IReadOnlyList<TooltipLine> TooltipLines()
        => Mate is null
            ? []
            :
            [
                TooltipLine.Themed(Mate, ThemeRoles.Text),
                TooltipLine.Themed(HealthPercent is { } percent ? $"Health: {percent}%" : "Health not known", ThemeRoles.TextDisabled)
            ];

    //the frame takes the mouse, so a click on it does not walk; a right click asks for the player menu
    public override void OnClick(ClickEvent e)
    {
        if ((e.Button == MouseButton.Right) && Mate is { } name)
            MenuRequested?.Invoke(name, e.ScreenX, e.ScreenY);

        e.Handled = true;
    }

    public override void OnMouseDown(MouseDownEvent e) => e.Handled = true;

    protected override void DrawChrome(SpriteBatch spriteBatch, Rectangle bounds) => DrawSlotBox(spriteBatch, bounds, ThemeRoles.HudBox);
}
