#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Popups.Dialog;

/// <summary>
///     The entry of the retail NPC dialogue, with OK: a text field with the caption over it and the epilog under it, or the
///     ID and the password of a Protected dialogue.
/// </summary>
internal sealed class RetailEntryPanel : FramePanel
{
    private readonly UILabel Caption = ThemedText.Label("caption", ThemeRoles.Text);
    private readonly UILabel Epilog = ThemedText.Label("epilog", ThemeRoles.Text);
    private readonly InputSlotPane FieldPane;
    private readonly TextButton Ok;

    public RetailEntryPanel()
    {
        Name = "entry";
        Visible = false;
        SetBounds(RetailDialogueLayout.Entry);

        Caption.SetBounds(RetailDialogueLayout.Caption);
        AddChild(Caption);

        (FieldPane, Field) = DialogueFields.New("text");
        FieldPane.SetBounds(RetailDialogueLayout.Field);
        Field.SetBounds(new Rectangle(0, 0, FieldPane.Width, FieldPane.Height));
        AddChild(FieldPane);

        Epilog.SetBounds(RetailDialogueLayout.Epilog);
        AddChild(Epilog);

        Protected = new DialogueProtectedPrompt { Name = "protected" };
        Protected.SetBounds(RetailDialogueLayout.ProtectedFields);
        AddChild(Protected);

        Ok = new TextButton("OK", RetailDialogueLayout.EntryOk.Width, RetailDialogueLayout.EntryOk.Height) { Name = "ok" };
        Ok.SetBounds(RetailDialogueLayout.EntryOk);
        Ok.Clicked += () => Submitted?.Invoke();
        AddChild(Ok);
    }

    public event Action? Submitted;

    public UITextBox Field { get; }
    public DialogueProtectedPrompt Protected { get; }

    /// <summary>The fields that show, in order; none while the panel is hidden.</summary>
    public IReadOnlyList<UITextBox> Fields
        => !Visible ? [] : Protected.Visible ? [Protected.IdField, Protected.PasswordField] : [Field];

    /// <summary>Shows an empty text field that takes <paramref name="maxLength" /> characters.</summary>
    public void ShowText(string caption, string epilog, int maxLength)
    {
        Caption.Text = caption;
        Epilog.Text = epilog;
        Field.ResetText();
        Field.MaxLength = maxLength;
        ShowParts(isProtected: false);
    }

    /// <summary>Shows an empty ID field and an empty password field.</summary>
    public void ShowProtected()
    {
        Protected.Clear();
        ShowParts(isProtected: true);
    }

    public void Refresh(bool waiting) => Ok.SetEnabled(!waiting);

    public void Unfocus()
    {
        Field.IsFocused = false;
        Protected.IdField.IsFocused = false;
        Protected.PasswordField.IsFocused = false;
    }

    private void ShowParts(bool isProtected)
    {
        Caption.Visible = !isProtected;
        FieldPane.Visible = !isProtected;
        Epilog.Visible = !isProtected;
        Protected.Visible = isProtected;
        Visible = true;
    }
}
