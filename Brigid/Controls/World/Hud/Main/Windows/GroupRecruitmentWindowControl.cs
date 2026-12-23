#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Controls.World.Popups;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.ViewModel;
using DALib.Networking.Packets.Server;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     The Group Recruitment window of the new HUD (BRIG-200, D50), a compact panel with no window button in place of the
///     group window (<c>GroupTabControl</c>), which the classic HUDs keep. The fields: Name, Size (the members, and the sum
///     of the counts wanted; read-only), Level (the lowest and the highest) and Note. The Recruit tab has a row for each
///     class of the retail group box (<see cref="GroupBoxRules.Classes" />): the class (a drop-down, disabled until a server sends
///     roles), the count wanted and the count in the group, which only the server's group box gives. The status line shows
///     an error of the form (<see cref="GroupBoxRules.ErrorOf" />), and Total the counts. The List tab has the members, the leader
///     first, with K (kick) for the leader; retail sends only the names, and no packet promotes, so a row has no P. Ok makes
///     or changes the group box and closes, as the card says; the classic form stays open after a change. Remove (with a
///     group box) removes it, and Cancel closes. Another player's group box shows read-only on the Recruit tab, with Join in
///     place of Ok (Sabrael, 2026-12-08).
/// </summary>
internal sealed class GroupRecruitmentWindowControl : HudWindowContent
{
    public const int RECRUIT = 0;
    public const int LIST = 1;

    private static readonly int Rows = GroupBoxRules.Classes.Length;

    private readonly GroupState Group;
    private readonly InputSlotPane Fields;
    private readonly UILabel NameCaption;
    private readonly UILabel SizeCaption;
    private readonly UILabel LevelCaption;
    private readonly UILabel NoteCaption;
    private readonly UITextBox NameBox;
    private readonly UILabel SizeText;
    private readonly UITextBox LowestBox;
    private readonly UILabel LevelDash;
    private readonly UITextBox HighestBox;
    private readonly UITextBox NoteBox;
    private readonly TabStrip Tabs;
    private readonly DropDown[] Options = new DropDown[Rows];
    private readonly UITextBox[] WantedBoxes = new UITextBox[Rows];
    private readonly UILabel[] Slashes = new UILabel[Rows];
    private readonly UILabel[] CurrentTexts = new UILabel[Rows];
    private readonly UILabel StatusText;
    private readonly UILabel TotalCaption;
    private readonly UILabel TotalText;
    private readonly UILabel EmptyText;
    private readonly TextButton OkButton;
    private readonly TextButton CancelButton;
    private readonly TextButton RemoveButton;
    private VirtualizedListView<string, GroupMemberRow>? List;
    private GroupRecruitInfo? Info;
    private string? Owner;
    private bool MembersDirty = true;
    private (int Current, int Wanted)? ShownCounts;

    //the members in the group of the server's group box, or null for a new box
    private int? CurrentTotal;

    public GroupRecruitmentWindowControl(GroupState group)
    {
        Name = "group_recruitment_window";
        Group = group;

        //the text fields end the typing on Enter or Escape, on a press outside them and when the window closes, so a focused
        //field does not hold the keys (the Community and Vault windows do the same)
        Fields = new InputSlotPane { Name = "fields", IsPassThrough = true, EndsTypingOnEnterOrEscape = true, EndsTypingOnPressOutside = true };
        AddChild(Fields);

        NameCaption = Caption("name_caption", "Name");
        SizeCaption = Caption("size_caption", "Size");
        LevelCaption = Caption("level_caption", "Level");
        NoteCaption = Caption("note_caption", "Note");

        NameBox = Field("name", 18);
        SizeText = HudText.Label("size", ThemeRoles.Text);
        AddChild(SizeText);
        LowestBox = Field("lowest_level", 2, digits: true);
        LevelDash = HudText.Label("level_dash", ThemeRoles.Text, HorizontalAlignment.Center);
        LevelDash.Text = "-";
        AddChild(LevelDash);
        HighestBox = Field("highest_level", 2, digits: true);
        NoteBox = Field("note", 60);
        NoteBox.IsMultiLine = true;
        NoteBox.ClampToVisibleArea = true;

        Tabs = new TabStrip(["Recruit", "List"], MainHudLayout.RECRUIT_TAB_WIDTH, ButtonTier.Normal, MainHudLayout.RECRUIT_GAP)
        {
            Name = "tabs"
        };
        Tabs.TabClicked += ClickTab;
        AddChild(Tabs);

        //no server sends roles yet, so each drop-down holds its class and is disabled
        for (var i = 0; i < Rows; i++)
        {
            var name = GroupBoxRules.Classes[i].ToLowerInvariant();

            Options[i] = new DropDown([GroupBoxRules.Classes[i]], MainHudLayout.RECRUIT_OPTION, MainHudLayout.RECRUIT_FIELD)
            {
                Name = $"{name}_option",
                Enabled = false
            };
            AddChild(Options[i]);

            WantedBoxes[i] = Field($"{name}_wanted", 2, digits: true);
            Slashes[i] = HudText.Label($"{name}_slash", ThemeRoles.Text, HorizontalAlignment.Center);
            Slashes[i].Text = "/";
            AddChild(Slashes[i]);
            CurrentTexts[i] = HudText.Label($"{name}_current", ThemeRoles.Text, HorizontalAlignment.Center);
            AddChild(CurrentTexts[i]);
        }

        StatusText = HudText.Label("status", ThemeRoles.TextError);
        StatusText.WordWrap = true;
        StatusText.VerticalAlignment = VerticalAlignment.Top;
        AddChild(StatusText);
        TotalCaption = Caption("total_caption", "Total");
        TotalCaption.HorizontalAlignment = HorizontalAlignment.Right;
        TotalText = HudText.Label("total", ThemeRoles.Text, HorizontalAlignment.Center);
        AddChild(TotalText);

        EmptyText = HudText.Label("empty", ThemeRoles.TextDisabled, HorizontalAlignment.Center);
        EmptyText.Text = "You are not in a group.";
        AddChild(EmptyText);

        OkButton = Button("ok", "Ok", MainHudLayout.RECRUIT_BUTTON_WIDTH, Submit);
        OkButton.TooltipLines = ButtonTooltip.Text(
            () => Mode switch
            {
                GroupRecruitMode.OwnerNew => "Make the group box",
                GroupRecruitMode.OwnerEdit => "Change the group box",
                _ => "Ask to join the group"
            });
        CancelButton = Button("cancel", "Cancel", MainHudLayout.RECRUIT_BUTTON_WIDTH, () => CloseRequested?.Invoke());
        RemoveButton = Button("remove", "Remove", MainHudLayout.RECRUIT_REMOVE_WIDTH, Remove);

        Group.Changed += MarkMembersDirty;
        ShowNew();
    }

    /// <summary>What the window shows: a new group box, the player's own, or another player's.</summary>
    public GroupRecruitMode Mode { get; private set; }

    /// <summary>The tab that shows.</summary>
    public int ShownTab => Tabs.SelectedIndex;

    /// <summary>Ok: the player makes or changes the group box.</summary>
    public event Action<GroupBoxRequest>? Submitted;

    /// <summary>Remove: the player removes the group box.</summary>
    public event Action? RemoveRequested;

    /// <summary>Join: the player asks to join the group of the owner of the group box.</summary>
    public event Action<string>? JoinRequested;

    /// <summary>K on the List tab: the leader kicks a member.</summary>
    public event Action<string>? KickRequested;

    /// <summary>The List tab showed: the world screen asks for the self profile, so the members are fresh.</summary>
    public event Action? ListShown;

    /// <summary>Ok, Join, Remove or Cancel ends the window: the host closes its panel.</summary>
    public event Action? CloseRequested;

    internal string StatusShown => StatusText.Text;

    internal string SizeShown => SizeText.Text;

    internal string TotalShown => TotalText.Text;

    internal UITextBox NameField => NameBox;

    internal UITextBox NoteField => NoteBox;

    internal UITextBox LowestLevel => LowestBox;

    internal UITextBox HighestLevel => HighestBox;

    internal IReadOnlyList<UITextBox> Wanted => WantedBoxes;

    internal IEnumerable<string> CurrentShown => CurrentTexts.Select(text => text.Text);

    internal IReadOnlyList<DropDown> OptionBoxes => Options;

    internal TextButton Ok => OkButton;

    internal TextButton RemoveBox => RemoveButton;

    internal bool ListEnabled => Tabs.IsTabEnabled(LIST);

    internal bool EmptyShown => EmptyText.Visible;

    internal IEnumerable<GroupMemberRow> MemberRows => List?.Children.OfType<GroupMemberRow>() ?? [];

    internal void BindRowsNow()
    {
        RefreshMembers();
        List?.BindRowsNow();
    }

    /// <summary>Clicks a tab, as the mouse does.</summary>
    internal void ClickTab(int index)
    {
        if (!Tabs.IsTabEnabled(index))
            return;

        ShowTab(index);

        if (index == LIST)
            ListShown?.Invoke();
    }

    /// <summary>A new group box: the default values, on the Recruit tab.</summary>
    public void ShowNew()
    {
        Info = null;
        Owner = null;
        NameBox.Text = string.Empty;
        NoteBox.Text = string.Empty;
        LowestBox.Text = GroupBoxRules.LOWEST_LEVEL.ToString();
        HighestBox.Text = GroupBoxRules.HIGHEST_LEVEL.ToString();

        foreach (var box in WantedBoxes)
            box.Text = "0";

        SetMode(GroupRecruitMode.OwnerNew);
    }

    /// <summary>True while the window shows a new group box with the values of <see cref="ShowNew" />: the player changed nothing.</summary>
    public bool ShowsUnchangedNewBox
        => (Mode == GroupRecruitMode.OwnerNew)
           && (NameBox.Text.Length == 0)
           && (NoteBox.Text.Length == 0)
           && (LowestBox.Text == GroupBoxRules.LOWEST_LEVEL.ToString())
           && (HighestBox.Text == GroupBoxRules.HIGHEST_LEVEL.ToString())
           && WantedBoxes.All(box => box.Text == "0");

    /// <summary>The player's group box, with the values from the server.</summary>
    public void ShowOwn(GroupRecruitInfo info)
    {
        Owner = null;
        Populate(info);
        SetMode(GroupRecruitMode.OwnerEdit);
    }

    /// <summary>The group box of <paramref name="owner" />, read-only, on the Recruit tab.</summary>
    public void ShowViewer(string owner, GroupRecruitInfo info)
    {
        Owner = owner;
        Populate(info);
        SetMode(GroupRecruitMode.Viewer);
    }

    /// <summary>The fields give up the keys: the window closed.</summary>
    public void EndTyping() => Fields.EndTyping();

    public override void Update(GameTime gameTime)
    {
        ShowCounts();

        if (MembersDirty && (ShownTab == LIST))
            RefreshMembers();

        base.Update(gameTime);
    }

    public override void Dispose()
    {
        Group.Changed -= MarkMembersDirty;

        base.Dispose();
    }

    protected override void LayOut(int width, int height)
    {
        var layout = MainHudLayout.GroupRecruitmentIn(width, height);
        Fields.SetBounds(new Rectangle(0, 0, width, height));

        NameCaption.SetBounds(layout.NameLabel);
        SizeCaption.SetBounds(layout.SizeLabel);
        LevelCaption.SetBounds(layout.LevelLabel);
        NoteCaption.SetBounds(layout.NoteLabel);
        NameBox.SetBounds(layout.Name);
        SizeText.SetBounds(layout.Size);
        LowestBox.SetBounds(layout.LevelLowest);
        LevelDash.SetBounds(layout.LevelDash);
        HighestBox.SetBounds(layout.LevelHighest);
        NoteBox.SetBounds(layout.Note);
        Place(Tabs, layout.Tabs);

        for (var i = 0; i < Rows; i++)
        {
            Place(Options[i], layout.Options[i]);
            WantedBoxes[i].SetBounds(layout.Wanted[i]);
            Slashes[i].SetBounds(layout.Slashes[i]);
            CurrentTexts[i].SetBounds(layout.Current[i]);
        }

        StatusText.SetBounds(layout.Status);
        TotalCaption.SetBounds(layout.TotalLabel);
        TotalText.SetBounds(layout.Total);
        EmptyText.SetBounds(MainHudLayout.HintIn(layout.Page));
        Place(OkButton, layout.Ok);
        Place(CancelButton, layout.Cancel);
        Place(RemoveButton, layout.Remove);

        //the window has one size, so the list and its rows are made once, at the first layout
        if (List is not null)
            return;

        List = new VirtualizedListView<string, GroupMemberRow>(
            layout.Page,
            GroupMemberRow.HEIGHT,
            (rowWidth, index) =>
            {
                var row = new GroupMemberRow(rowWidth) { Name = $"row_{index}" };
                row.KickRequested += name => KickRequested?.Invoke(name);

                return row;
            },
            (row, slot) => row.Bind(slot.Kind == VirtualRowKind.Item ? slot.Item : null, Group))
        {
            Name = "members"
        };

        AddChild(List);
        ShowTab(ShownTab);
    }

    private void MarkMembersDirty() => MembersDirty = true;

    private void RefreshMembers()
    {
        MembersDirty = false;

        var members = Group.MembersLeaderFirst();
        List?.SetItems(members, resetScroll: false);
        EmptyText.Visible = (ShownTab == LIST) && (members.Count == 0);
    }

    private void ShowTab(int index)
    {
        Tabs.SetSelected(index);
        var recruit = index == RECRUIT;

        for (var i = 0; i < Rows; i++)
        {
            Options[i].Visible = recruit;
            WantedBoxes[i].Visible = recruit;
            Slashes[i].Visible = recruit;
            CurrentTexts[i].Visible = recruit;

            //a hidden field gives up the keys
            if (!recruit)
                WantedBoxes[i].IsFocused = false;
        }

        StatusText.Visible = recruit;
        TotalCaption.Visible = recruit;
        TotalText.Visible = recruit;

        if (List is not null)
            List.Visible = !recruit;

        if (recruit)
            EmptyText.Visible = false;
        else
            RefreshMembers();
    }

    private void Populate(GroupRecruitInfo info)
    {
        Info = info;
        NameBox.Text = info.GroupName;
        NoteBox.Text = info.Note;
        LowestBox.Text = info.StartingLevel.ToString();
        HighestBox.Text = info.EndingLevel.ToString();

        var wanted = GroupBoxRules.Wanted(info);

        for (var i = 0; i < Rows; i++)
            WantedBoxes[i].Text = wanted[i].ToString();
    }

    //the viewer is read-only, has no List tab and joins; the player's own box can be removed
    private void SetMode(GroupRecruitMode mode)
    {
        Mode = mode;
        var viewer = mode == GroupRecruitMode.Viewer;

        foreach (var box in Fields.Children.OfType<UITextBox>())
            box.Enabled = !viewer;

        if (viewer)
            EndTyping();

        Tabs.SetTabEnabled(LIST, !viewer);
        OkButton.SetText(viewer ? "Join" : "Ok");
        RemoveButton.Visible = mode == GroupRecruitMode.OwnerEdit;
        StatusText.Text = string.Empty;

        //the counts by class come only from the server's group box (ShowNew clears it). The size of the player's own group
        //is the live group, which changes after the server sent the box; another player's is the count in that box
        var current = Info is { } info ? GroupBoxRules.Current(info) : null;
        CurrentTotal = viewer ? current?.Sum(count => count) : null;

        for (var i = 0; i < Rows; i++)
            CurrentTexts[i].Text = current?[i].ToString() ?? string.Empty;

        ShowTab(RECRUIT);
        ShownCounts = null;
        ShowCounts();
    }

    //Size and Total follow the counts as the player types them, so they are read at each update; the labels change only
    //with the counts
    private void ShowCounts()
    {
        var wanted = 0;

        foreach (var box in WantedBoxes)
            wanted += CountOf(box) ?? 0;

        var current = CurrentTotal ?? Math.Max(1, Group.Members.Count);

        if (ShownCounts == (current, wanted))
            return;

        ShownCounts = (current, wanted);
        SizeText.Text = $"{current} / {wanted}";
        TotalText.Text = Mode == GroupRecruitMode.OwnerNew ? $"{wanted}" : $"{current} / {wanted}";
    }

    private void Submit()
    {
        if (Mode == GroupRecruitMode.Viewer)
        {
            if (Owner is { } owner)
                JoinRequested?.Invoke(owner);

            CloseRequested?.Invoke();

            return;
        }

        var lowest = CountOf(LowestBox);
        var highest = CountOf(HighestBox);
        var wanted = WantedBoxes.Select(box => (byte)(CountOf(box) ?? 0)).ToArray();

        if (GroupBoxRules.ErrorOf(lowest, highest, wanted.Sum(count => count)) is { } error)
        {
            StatusText.Text = error;

            return;
        }

        EndTyping();
        Submitted?.Invoke(new GroupBoxRequest(NameBox.Text, NoteBox.Text, (byte)lowest!.Value, (byte)highest!.Value, wanted));
        CloseRequested?.Invoke();
    }

    private void Remove()
    {
        EndTyping();
        RemoveRequested?.Invoke();
        CloseRequested?.Invoke();
    }

    //a field takes at most two digits
    private static int? CountOf(UITextBox box) => int.TryParse(box.Text, out var count) ? count : null;

    private UILabel Caption(string name, string text)
    {
        var label = HudText.Label(name, ThemeRoles.TextDisabled);
        label.Text = text;
        AddChild(label);

        return label;
    }

    private UITextBox Field(string name, int maxLength, bool digits = false)
    {
        var box = HudText.Field(name, maxLength, digits);
        box.IsTabStop = true;
        Fields.AddChild(box);

        return box;
    }

    private TextButton Button(string name, string text, int width, Action onClick)
    {
        var button = new TextButton(text, width, ButtonTier.Normal) { Name = name };
        button.Clicked += () => onClick();
        AddChild(button);

        return button;
    }
}

/// <summary>
///     A row of the List tab of Group Recruitment: the member's name, "Leader" on the leader's row, and K for the leader on
///     the row of each other member. Retail sends no level, class or role of a member, so the row shows the name.
/// </summary>
internal sealed class GroupMemberRow : UIPanel
{
    public const int HEIGHT = 18;
    private const int KICK_WIDTH = 22;
    private const int LEADER_WIDTH = 56;
    private const int GAP = 4;

    private readonly UILabel NameText;
    private readonly UILabel LeaderText;
    private readonly TextButton KickButton;

    public GroupMemberRow(int width)
    {
        Width = width;
        Height = HEIGHT;
        IsPassThrough = true;
        Visible = false;

        LeaderText = HudText.Label("leader", ThemeRoles.TextDisabled, HorizontalAlignment.Right);
        LeaderText.Text = "Leader";
        LeaderText.SetBounds(new Rectangle(width - KICK_WIDTH - GAP - LEADER_WIDTH, 0, LEADER_WIDTH, HEIGHT));
        AddChild(LeaderText);

        NameText = HudText.Label("name", ThemeRoles.Text);
        NameText.SetBounds(new Rectangle(2, 0, LeaderText.X - GAP - 2, HEIGHT));
        AddChild(NameText);

        KickButton = new TextButton("K", KICK_WIDTH, ButtonTier.Small)
        {
            Name = "kick",
            X = width - KICK_WIDTH,
            Y = (HEIGHT - ButtonTiers.SMALL) / 2,
            TooltipLines = ButtonTooltip.Text("Kick from the group")
        };
        KickButton.Clicked += () => KickRequested?.Invoke(NameText.Text);
        AddChild(KickButton);
    }

    /// <summary>K: the leader kicks the member.</summary>
    public event Action<string>? KickRequested;

    internal string NameShown => NameText.Text;

    internal bool LeaderShown => LeaderText.Visible;

    internal bool KickShown => KickButton.Visible;

    internal TextButton Kick => KickButton;

    /// <summary>Shows a member of <paramref name="group" />, or hides the row for null.</summary>
    public void Bind(string? name, GroupState group)
    {
        Visible = name is not null;

        if (name is null)
            return;

        NameText.Text = name;
        LeaderText.Visible = group.IsLeaderName(name);
        KickButton.Visible = group.CanKick(name);
    }
}
