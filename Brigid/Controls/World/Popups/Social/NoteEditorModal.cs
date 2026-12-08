#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Rendering;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.World.Popups.Social;

/// <summary>
///     The note editor of the new HUD (BRIG-154, "Ignore Text Entry"): one text field under the title row. As a note editor
///     the title reads "Note (date)", ✓ saves the note and D deletes it; as a name entry (+ of the Friends, Ignore and
///     Family modals, the edit of a parent) the title names the action and ✓ gives the name. Enter is ✓; X and Escape close
///     it with no change.
/// </summary>
internal sealed class NoteEditorModal : TooltipModal
{
    public const int WIDTH = 210;
    private const int FIELD_H = 20;
    private const int NOTE_LENGTH = 120;
    private const int NAME_LENGTH = 12;

    private readonly InputSlotPane FieldPane;
    private readonly TextButton DeleteButton;
    private Action<string>? OnSave;
    private Action? OnDelete;

    public NoteEditorModal()
        : base("Note", WIDTH, 0)
    {
        Name = "note_editor";
        IsModal = true;
        SetContentHeight(FIELD_H);

        //the title row's buttons go from the right: ✓, then D at its left, which a name entry hides
        AddTitleButton("✓", Save, "save").TooltipLines = ButtonTooltip.Text("Save");
        DeleteButton = AddTitleButton("D", Delete, "delete");
        DeleteButton.TooltipLines = ButtonTooltip.Text("Delete the note");

        Field = new UITextBox { Name = "text", Height = FIELD_H };
        Field.SetForegroundRole(ThemeRoles.InputText);
        FieldPane = new InputSlotPane { Name = "field" };
        FieldPane.AddChild(Field);
        AddChild(FieldPane);
        LayoutContent();
    }

    /// <summary>The text field. Internal for the tests.</summary>
    internal UITextBox Field { get; }

    internal bool DeleteShown => DeleteButton.Visible;

    /// <summary>Edits a note: the field shows it, ✓ gives the new note to <paramref name="save" />, D deletes it.</summary>
    public void EditNote(string note, DateOnly? date, Action<string> save, Action delete)
    {
        SetTitle(date is { } day ? $"Note ({day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)})" : "Note");
        Open(note, NOTE_LENGTH, save, delete);
    }

    /// <summary>Asks for a name: the title names the action, ✓ gives the name to <paramref name="save" />.</summary>
    public void AskName(string title, string name, Action<string> save)
    {
        SetTitle(title);
        Open(name, NAME_LENGTH, save, null);
    }

    public override void OnKeyDown(KeyDownEvent e)
    {
        if (e.Key == Keys.Enter)
        {
            Save();
            e.Handled = true;

            return;
        }

        base.OnKeyDown(e);
    }

    protected override void LayoutContent()
    {
        var content = ContentBounds;
        FieldPane.SetBounds(content);
        Field.SetBounds(new Microsoft.Xna.Framework.Rectangle(0, 0, content.Width, FIELD_H));
    }

    private void Open(string text, int maxLength, Action<string> save, Action? delete)
    {
        (OnSave, OnDelete) = (save, delete);
        DeleteButton.Visible = delete is not null;
        Field.MaxLength = maxLength;
        Field.Text = text;
        ShowOrRaise();
        Field.IsFocused = true;
    }

    private void Save()
    {
        var save = OnSave;
        Hide();
        save?.Invoke(Field.Text.Trim());
    }

    private void Delete()
    {
        var delete = OnDelete;
        Hide();
        delete?.Invoke();
    }
}
