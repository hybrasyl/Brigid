#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Controls.World.Hud.Main;
using Brigid.Data.Models;
using Brigid.Rendering;
using Brigid.ViewModel;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Popups.Social;

/// <summary>
///     The Family modal of the new HUD (BRIG-154, D55): the two parents, the spouse and the fae bond, then the members that
///     the player added, each with the relation and the name; + in the title row opens Family Add. The spouse comes from the
///     marriage function and the fae bond from the fae bond function, so their rows have no button; a parent has E (edit)
///     and no remove; an added member has - (remove). It takes the place of the Family tab of the status book.
/// </summary>
internal sealed class FamilyModal : TooltipModal
{
    private readonly VirtualizedListView<(FamilyMember Member, int Index), FamilyRow> List;

    public FamilyModal()
        : base("Family", SocialListModal.WIDTH, 0)
    {
        Name = "family_modal";
        IsModal = true;
        SetContentHeight(SocialListModal.ROWS * SocialListModal.ROW_HEIGHT);

        AddTitleButton("+", () => AddRequested?.Invoke(), "add").TooltipLines = ButtonTooltip.Text("Add family");

        List = new VirtualizedListView<(FamilyMember Member, int Index), FamilyRow>(
            ContentBounds,
            SocialListModal.ROW_HEIGHT,
            (width, index) => WatchRow(new FamilyRow(width, SocialListModal.ROW_HEIGHT) { Name = $"row_{index}" }),
            (row, slot) => row.Bind(slot.Kind == VirtualRowKind.Item ? slot.Item : null))
        {
            Name = "list"
        };

        AddChild(List);
    }

    /// <summary>+: the player adds a member (Family Add).</summary>
    public event Action? AddRequested;

    /// <summary>E on a parent row: the player edits the parent with this index, 0 or 1, and this name now.</summary>
    public event Action<int, string>? ParentEditRequested;

    /// <summary>- on an added member: the player removes the member.</summary>
    public event Action<FamilyMember>? RemoveRequested;

    internal IEnumerable<FamilyRow> Rows => List.Children.OfType<FamilyRow>();

    internal void BindRowsNow() => List.BindRowsNow();

    /// <summary>Shows the family, and opens the modal when it is closed.</summary>
    public void Open(IReadOnlyList<FamilyMember> family)
    {
        SetFamily(family);
        ShowOrRaise();
    }

    /// <summary>The family changed: the rows show it, at the same scroll.</summary>
    public void SetFamily(IReadOnlyList<FamilyMember> family)
    {
        List<(FamilyMember, int)> rows = [];
        var parent = 0;

        foreach (var member in family)
            rows.Add((member, member.Relation == FamilyRelation.Parent ? parent++ : -1));

        List.SetItems(rows, false);
    }

    /// <summary>The name of a relation in a row and in Family Add.</summary>
    public static string RelationName(FamilyRelation relation)
        => relation switch
        {
            FamilyRelation.FaeBond => "Fae Bond",
            _ => relation.ToString()
        };

    private FamilyRow WatchRow(FamilyRow row)
    {
        row.EditRequested += (index, name) => ParentEditRequested?.Invoke(index, name);
        row.RemoveRequested += member => RemoveRequested?.Invoke(member);

        return row;
    }
}

/// <summary>A row of the <see cref="FamilyModal" />: the relation, the name, and the button that the relation allows.</summary>
internal sealed class FamilyRow : UIPanel
{
    private const int RELATION_WIDTH = 70;

    private readonly UILabel RelationText;
    private readonly UILabel NameText;
    private readonly TextButton EditButton;
    private readonly TextButton RemoveButton;
    private int ParentIndex = -1;

    public FamilyRow(int width, int height)
    {
        Width = width;
        Height = height;
        Visible = false;

        //E and - share the place at the right: a row shows one of them
        EditButton = SocialListRow.RowButton(this, "edit", "E", "Edit", 1, () => EditRequested?.Invoke(ParentIndex, Member?.Name ?? string.Empty));
        RemoveButton = SocialListRow.RowButton(this, "remove", "-", "Remove", 1, () =>
        {
            if (Member is { } member)
                RemoveRequested?.Invoke(member);
        });

        RelationText = HudText.Label("relation", ThemeRoles.TextDisabled);
        RelationText.SetBounds(new Rectangle(SocialListRow.GAP, 0, RELATION_WIDTH, height));
        AddChild(RelationText);

        NameText = HudText.Label("name", ThemeRoles.Text);
        NameText.SetBounds(new Rectangle(SocialListRow.GAP + RELATION_WIDTH, 0, EditButton.X - RELATION_WIDTH - 2 * SocialListRow.GAP, height));
        AddChild(NameText);
    }

    public FamilyMember? Member { get; private set; }

    internal string RelationShown => RelationText.Text;

    internal string NameShown => NameText.Text;

    internal bool CanEdit => EditButton.Visible;

    internal bool CanRemove => RemoveButton.Visible;

    public event Action<int, string>? EditRequested;

    public event Action<FamilyMember>? RemoveRequested;

    /// <summary>Shows a member and its parent index (-1 for another relation), or hides the row for null.</summary>
    public void Bind((FamilyMember Member, int Index)? row)
    {
        Member = row?.Member;
        ParentIndex = row?.Index ?? -1;
        Visible = row is not null;

        if (row is not { } shown)
            return;

        RelationText.Text = FamilyModal.RelationName(shown.Member.Relation);
        NameText.Text = shown.Member.Name.Length > 0 ? shown.Member.Name : "—";
        EditButton.Visible = shown.Member.Relation == FamilyRelation.Parent;
        RemoveButton.Visible = shown.Member.Relation is not (FamilyRelation.Parent or FamilyRelation.Spouse or FamilyRelation.FaeBond);
    }
}

/// <summary>
///     Family Add (BRIG-154): the player's name, the relation in a drop-down of the relations that the player adds, and OK
///     and Cancel at the right of the last row. The open list of the drop-down is clipped to the modal, so the modal grows
///     down to hold the open list, and keeps its top. No server takes a family invite yet, so OK adds the member to the
///     player's list; an invite is a later, optional improvement (Sabrael, 2026-12-08).
/// </summary>
internal sealed class FamilyAddModal : TooltipModal
{
    public const int WIDTH = 210;
    private const int ROW = 20;
    private const int GAP = 4;
    private const int LABEL_W = 56;
    private const int ACTION_W = 48;

    private readonly UILabel NameLabel;
    private readonly UILabel RelationLabel;
    private readonly InputSlotPane FieldPane;
    private readonly DropDown RelationBox;
    private readonly TextButton OkButton;
    private readonly TextButton CancelButton;

    //the height of the modal while the list is closed
    private int ClosedHeight;

    public FamilyAddModal()
        : base("Add Family", WIDTH, 0)
    {
        Name = "family_add";
        IsModal = true;
        SetContentHeight(3 * ROW + 2 * GAP);

        NameLabel = HudText.Label("name_label", ThemeRoles.Text);
        NameLabel.Text = "Name";
        AddChild(NameLabel);

        NameField = HudText.Field("name", SocialLists.MAX_NAME);
        NameField.Height = ROW;
        FieldPane = new InputSlotPane { Name = "field" };
        FieldPane.AddChild(NameField);
        AddChild(FieldPane);

        RelationLabel = HudText.Label("relation_label", ThemeRoles.Text);
        RelationLabel.Text = "Relation";
        AddChild(RelationLabel);

        OkButton = new TextButton("OK", ACTION_W, ButtonTier.Normal) { Name = "ok" };
        OkButton.Clicked += Add;
        AddChild(OkButton);

        CancelButton = new TextButton("Cancel", ACTION_W, ButtonTier.Normal) { Name = "cancel" };
        CancelButton.Clicked += Hide;
        AddChild(CancelButton);

        //the open list covers OK and Cancel, so the drop-down is above them
        RelationBox = new DropDown(SocialLists.AddableRelations.Select(FamilyModal.RelationName).ToArray(), WIDTH, ROW)
        {
            Name = "relation",
            ZIndex = 1
        };
        RelationBox.OpenChanged += FitOpenList;
        AddChild(RelationBox);

        LayoutContent();
    }

    /// <summary>The name field. Internal for the tests.</summary>
    internal UITextBox NameField { get; }

    /// <summary>The relation that shows. Internal for the tests.</summary>
    internal FamilyRelation Relation => SocialLists.AddableRelations[RelationBox.SelectedIndex];

    internal DropDown RelationPicker => RelationBox;

    /// <summary>OK: the relation and the name.</summary>
    public event Action<FamilyRelation, string>? Added;

    /// <summary>Opens the modal with an empty name and the first relation.</summary>
    public void Open()
    {
        RelationBox.SetSelected(0);
        NameField.Text = string.Empty;
        ShowOrRaise();
        NameField.IsFocused = true;
    }

    public override void OnKeyDown(KeyDownEvent e)
    {
        if ((e.Key == Microsoft.Xna.Framework.Input.Keys.Enter) && !e.Alt)
        {
            Add();
            e.Handled = true;

            return;
        }

        base.OnKeyDown(e);
    }

    protected override void LayoutContent()
    {
        var content = ContentBounds;
        var fieldWidth = content.Width - LABEL_W;
        NameLabel.SetBounds(new Rectangle(content.X, content.Y, LABEL_W, ROW));
        FieldPane.SetBounds(new Rectangle(content.X + LABEL_W, content.Y, fieldWidth, ROW));
        NameField.SetBounds(new Rectangle(0, 0, fieldWidth, ROW));

        var relationY = content.Y + ROW + GAP;
        RelationLabel.SetBounds(new Rectangle(content.X, relationY, LABEL_W, ROW));
        RelationBox.SetBounds(new Rectangle(content.X + LABEL_W, relationY, fieldWidth, RelationBox.Height));

        var actionsY = relationY + ROW + GAP + (ROW - ButtonTiers.NORMAL) / 2;
        CancelButton.SetBounds(new Rectangle(content.Right - ACTION_W, actionsY, ACTION_W, ButtonTiers.NORMAL));
        OkButton.SetBounds(new Rectangle(CancelButton.X - GAP - ACTION_W, actionsY, ACTION_W, ButtonTiers.NORMAL));
    }

    //the list is clipped to the modal, and the mouse that leaves it closes it, so the modal grows down at once to hold the
    //open list: a modal that grows in Update misses a click on the list in the frame that opened it
    private void FitOpenList()
    {
        if (RelationBox.IsOpen)
        {
            ClosedHeight = Height;
            Height = Math.Max(Height, RelationBox.Y + RelationBox.Height + Inset);
        } else if (ClosedHeight > 0)
            Height = ClosedHeight;
    }

    private void Add()
    {
        var name = NameField.Text.Trim();

        if (name.Length == 0)
            return;

        Hide();
        Added?.Invoke(Relation, name);
    }
}
