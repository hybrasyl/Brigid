using Brigid.Controls.Components;
using Brigid.Controls.World.Popups.Social;
using Brigid.Data.Models;
using Brigid.Definitions;
using Brigid.Rendering;
using Xunit;

namespace Brigid.Tests;

// BRIG-154 phase 4: the Friends, Ignore and Family modals and the note editor of the new HUD.
[Collection("FontEngine")]
public sealed class SocialModalTests : IDisposable
{
    private readonly List<UIElement> Owned = [];

    public SocialModalTests() => FontEngine.Initialize(0);

    public void Dispose()
    {
        foreach (var owned in Owned)
            owned.Dispose();
    }

    private T Own<T>(T element) where T : UIElement
    {
        Owned.Add(element);

        return element;
    }

    private static readonly DateOnly Day = new(2026, 12, 8);

    [Fact]
    public void AListShowsItsNamesAndAnEmptyListSaysSo()
    {
        var modal = Own(new SocialListModal("friends_modal", "Friends", "No friends yet."));

        modal.SetEntries([]);
        Assert.Equal("No friends yet.", modal.EmptyShown);

        modal.SetEntries([new SocialEntry("Ana"), new SocialEntry("Bran")]);
        modal.BindRowsNow();

        Assert.Equal(string.Empty, modal.EmptyShown);
        Assert.Equal(["Ana", "Bran"], modal.Rows.Where(row => row.Visible).Select(row => row.NameShown));
    }

    //N and - raise the requests of their row's name; + asks for a name
    [Fact]
    public void TheButtonsOfARowRaiseTheirRequests()
    {
        var modal = Own(new SocialListModal("friends_modal", "Friends", "No friends yet."));
        modal.SetEntries([new SocialEntry("Ana")]);
        modal.BindRowsNow();
        var row = modal.Rows.First();
        var raised = new List<string>();
        modal.NoteRequested += entry => raised.Add($"note {entry.Name}");
        modal.RemoveRequested += entry => raised.Add($"remove {entry.Name}");
        modal.AddRequested += () => raised.Add("add");

        Click(row.FindChild<Brigid.Controls.Generic.TextButton>("note")!);
        Click(row.FindChild<Brigid.Controls.Generic.TextButton>("remove")!);
        Click(modal.FindChild<Brigid.Controls.Generic.TextButton>("add")!);

        Assert.Equal(["note Ana", "remove Ana", "add"], raised);
    }

    //a row's tooltip shows its note and its date; a row with no note shows none
    [Fact]
    public void TheTooltipOfARowShowsItsNote()
    {
        var modal = Own(new SocialListModal("ignore_modal", "Ignored Aislings", "No ignored Aislings."));
        modal.SetEntries([new SocialEntry("Bran", "Spams the market", Day), new SocialEntry("Cara")]);
        modal.BindRowsNow();
        var rows = modal.Rows.Where(row => row.Visible).ToList();

        rows[0].SetPointerOn(true);
        Assert.Equal(["Spams the market", "2026-12-08"], modal.TooltipLinesShown.Select(line => line.Text));

        rows[0].SetPointerOn(false);
        rows[1].SetPointerOn(true);
        Assert.Empty(modal.TooltipLinesShown);
    }

    //the spouse and the fae bond have no button, a parent has E, an added member has -
    [Fact]
    public void TheFamilyRowsHaveTheButtonOfTheirRelation()
    {
        var modal = Own(new FamilyModal());
        modal.SetFamily(
        [
            new FamilyMember(FamilyRelation.Parent, "Mae"), new FamilyMember(FamilyRelation.Parent, ""),
            new FamilyMember(FamilyRelation.Spouse, "Eoin"), new FamilyMember(FamilyRelation.FaeBond, ""),
            new FamilyMember(FamilyRelation.Cousin, "Ruairi")
        ]);
        modal.BindRowsNow();
        var rows = modal.Rows.Where(row => row.Visible).ToList();
        var edits = new List<(int, string)>();
        modal.ParentEditRequested += (index, name) => edits.Add((index, name));

        Assert.Equal(["Parent", "Parent", "Spouse", "Fae Bond", "Cousin"], rows.Select(row => row.RelationShown));
        Assert.Equal(["Mae", "—", "Eoin", "—", "Ruairi"], rows.Select(row => row.NameShown));
        Assert.Equal([true, true, false, false, false], rows.Select(row => row.CanEdit));
        Assert.Equal([false, false, false, false, true], rows.Select(row => row.CanRemove));

        Click(rows[1].FindChild<Brigid.Controls.Generic.TextButton>("edit")!);
        Assert.Equal([(1, "")], edits);
    }

    //the note editor saves with ✓ or Enter, deletes with D; as a name entry it has no D
    [Fact]
    public void TheNoteEditorSavesDeletesAndAsksForAName()
    {
        var editor = Own(new NoteEditorModal());
        string? saved = null;
        var deleted = false;

        editor.EditNote("old", Day, note => saved = note, () => deleted = true);
        Assert.True(editor.DeleteShown);
        Assert.Equal("old", editor.Field.Text);

        editor.Field.Text = " new note ";
        editor.OnKeyDown(new KeyDownEvent { Key = Microsoft.Xna.Framework.Input.Keys.Enter });
        Assert.Equal("new note", saved);
        Assert.False(editor.Visible);

        editor.EditNote("x", null, _ => { }, () => deleted = true);
        Click(editor.FindChild<Brigid.Controls.Generic.TextButton>("delete")!);
        Assert.True(deleted);

        editor.AskName("Add a friend", string.Empty, name => saved = name);
        Assert.False(editor.DeleteShown);
        Assert.Equal(12, editor.Field.MaxLength);
    }

    [Fact]
    public void FamilyAddGivesTheRelationAndTheName()
    {
        var add = Own(new FamilyAddModal());
        (FamilyRelation, string)? added = null;
        add.Added += (relation, name) => added = (relation, name);

        add.Open();

        //the stepper goes round: back from the first relation is the last
        Click(add.RelationPicker.FindChild<Brigid.Controls.Generic.TextButton>("previous")!);
        Assert.Equal(FamilyRelation.Uncle, add.Relation);

        while (add.Relation != FamilyRelation.Aunt)
            Click(add.RelationPicker.FindChild<Brigid.Controls.Generic.TextButton>("previous")!);
        add.NameField.Text = " Orla ";
        add.OnKeyDown(new KeyDownEvent { Key = Microsoft.Xna.Framework.Input.Keys.Enter });

        Assert.Equal((FamilyRelation.Aunt, "Orla"), added);
    }

    private static void Click(UIElement button)
    {
        button.OnMouseDown(new MouseDownEvent { Button = MouseButton.Left });
        button.OnClick(new ClickEvent { Button = MouseButton.Left });
    }
}
