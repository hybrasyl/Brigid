#region
using Brigid.Controls.Components;
using Brigid.Controls.World.Hud.Main;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Popups.Dialog;

/// <summary>The text fields that the Dialogue window and the retail NPC dialogue share.</summary>
internal static class DialogueFields
{
    /// <summary>A text field of an NPC dialogue on an <see cref="InputSlotPane" />, in the theme's input roles.</summary>
    internal static (InputSlotPane Pane, UITextBox Field) New(string name, bool masked = false, int maxLength = byte.MaxValue)
    {
        var field = HudText.Field(name, maxLength);
        field.IsMasked = masked;
        field.IsTabStop = true;

        var pane = new InputSlotPane { Name = $"{name}_field" };
        pane.AddChild(field);

        return (pane, field);
    }

    /// <summary>The answers in <paramref name="fields" />, trimmed, or null when one is empty: then nothing goes.</summary>
    internal static IReadOnlyList<string>? AnswersOf(params ReadOnlySpan<UITextBox> fields)
    {
        var answers = new string[fields.Length];

        for (var i = 0; i < fields.Length; i++)
            if ((answers[i] = fields[i].Text.Trim()).Length == 0)
                return null;

        return answers;
    }
}

/// <summary>The Protected prompt of an NPC dialogue: an ID field and a masked password field. Tab goes between them.</summary>
internal sealed class DialogueProtectedPrompt : UIPanel
{
    public const int HEIGHT = 2 * FIELD_H + GAP;

    //the most characters of the ID and the password
    private const int PROTECTED_FIELD_LENGTH = 50;

    private const int FIELD_H = 18;
    private const int GAP = 4;
    private const int LABEL_W = 60;

    private readonly UILabel IdLabel = HudText.Label("id_label", ThemeRoles.Text);
    private readonly UILabel PasswordLabel = HudText.Label("password_label", ThemeRoles.Text);
    private readonly InputSlotPane IdPane;
    private readonly InputSlotPane PasswordPane;

    public DialogueProtectedPrompt()
    {
        IdLabel.Text = "ID";
        PasswordLabel.Text = "Password";
        (IdPane, IdField) = DialogueFields.New("id", maxLength: PROTECTED_FIELD_LENGTH);
        (PasswordPane, PasswordField) = DialogueFields.New("password", masked: true, PROTECTED_FIELD_LENGTH);

        AddChild(IdLabel);
        AddChild(IdPane);
        AddChild(PasswordLabel);
        AddChild(PasswordPane);
    }

    public UITextBox IdField { get; }
    public UITextBox PasswordField { get; }

    /// <summary>Empties both fields, as new fields: no undo to the last text, and no selection.</summary>
    public void Clear()
    {
        IdField.ResetText();
        PasswordField.ResetText();
    }

    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);

        PlaceRow(IdLabel, IdPane, IdField, 0);
        PlaceRow(PasswordLabel, PasswordPane, PasswordField, FIELD_H + GAP);
    }

    private void PlaceRow(UILabel label, InputSlotPane pane, UITextBox field, int y)
    {
        label.SetBounds(new Rectangle(0, y, LABEL_W, FIELD_H));
        pane.SetBounds(new Rectangle(LABEL_W, y, Math.Max(0, Width - LABEL_W), FIELD_H));
        field.SetBounds(new Rectangle(0, 0, pane.Width, FIELD_H));
    }
}
