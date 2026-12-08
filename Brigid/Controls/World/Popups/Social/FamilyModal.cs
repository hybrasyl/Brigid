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
///     Family Add (BRIG-154): the relation (a stepper over the relations that the player adds: an open drop-down would
///     reach out of the small modal), the player's name, and Add and Cancel. No server takes a family invite yet, so Add adds the member to the player's list; an invite is a later,
///     optional improvement (Sabrael, 2026-12-08).
/// </summary>
internal sealed class FamilyAddModal : TooltipModal
{
    public const int WIDTH = 210;
    private const int ROW = 20;
    private const int GAP = 4;
    private const int ACTION_W = 48;

    private readonly Stepper RelationBox;
    private readonly InputSlotPane FieldPane;
    private int RelationIndex;

    public FamilyAddModal()
        : base("Add Family", WIDTH, 0)
    {
        Name = "family_add";
        IsModal = true;
        SetContentHeight(2 * ROW + GAP);

        AddBottomBarButton("Cancel", ACTION_W, Hide, "cancel");
        AddBottomBarButton("Add", ACTION_W, Add, "add");

        RelationBox = new Stepper(WIDTH, ROW) { Name = "relation" };
        RelationBox.Previous += () => ShowRelation(RelationIndex - 1);
        RelationBox.Next += () => ShowRelation(RelationIndex + 1);
        AddChild(RelationBox);

        NameField = new UITextBox { Name = "name", Height = ROW, MaxLength = 12 };
        NameField.SetForegroundRole(ThemeRoles.InputText);
        FieldPane = new InputSlotPane { Name = "field" };
        FieldPane.AddChild(NameField);
        AddChild(FieldPane);
        LayoutContent();
    }

    /// <summary>The name field. Internal for the tests.</summary>
    internal UITextBox NameField { get; }

    /// <summary>The relation that shows. Internal for the tests.</summary>
    internal FamilyRelation Relation => SocialLists.AddableRelations[RelationIndex];

    internal Stepper RelationPicker => RelationBox;

    /// <summary>Add: the relation and the name.</summary>
    public event Action<FamilyRelation, string>? Added;

    /// <summary>Opens the modal with an empty name and the first relation.</summary>
    public void Open()
    {
        ShowRelation(0);
        NameField.Text = string.Empty;
        ShowOrRaise();
        NameField.IsFocused = true;
    }

    public override void OnKeyDown(KeyDownEvent e)
    {
        if (e.Key == Microsoft.Xna.Framework.Input.Keys.Enter)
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
        RelationBox.SetBounds(new Rectangle(content.X, content.Y, content.Width, ROW));
        FieldPane.SetBounds(new Rectangle(content.X, content.Y + ROW + GAP, content.Width, ROW));
        NameField.SetBounds(new Rectangle(0, 0, content.Width, ROW));
    }

    private void Add()
    {
        var name = NameField.Text.Trim();

        if (name.Length == 0)
            return;

        Hide();
        Added?.Invoke(Relation, name);
    }

    //the stepper goes round the relations at both ends
    private void ShowRelation(int index)
    {
        var count = SocialLists.AddableRelations.Length;
        RelationIndex = ((index % count) + count) % count;
        RelationBox.SetValue(FamilyModal.RelationName(Relation));
    }
}
