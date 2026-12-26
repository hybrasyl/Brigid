#region
using Brigid.Controls.Components;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Retail;
using Brigid.Data.Models;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Popups.Profile;

/// <summary>
///     The Family page of the status book (BRIG-156 E4): the ten fields of the retail Family tab, and the player and the
///     spouse, which the player does not write. The world screen reads the fields when the book closes.
/// </summary>
internal sealed class StatusBookFamilyPage : UIPanel
{
    //the longest character name
    private const int MAX_LENGTH = 12;

    private static readonly string[] FieldNames =
        ["mother", "father", "son_1", "son_2", "brother_1", "brother_2", "brother_3", "brother_4", "brother_5", "brother_6"];

    private readonly InputSlotPane Pane;
    private readonly UILabel Self;
    private readonly UILabel Spouse;

    public StatusBookFamilyPage()
    {
        Name = "family";

        AddCaption("mother", "Mother", StatusBookLayout.FamilyFields[0]);
        AddCaption("father", "Father", StatusBookLayout.FamilyFields[1]);
        AddCaption("sons", "Sons", StatusBookLayout.FamilyFields[2]);
        AddCaption("self", "Me", StatusBookLayout.FamilySelf);
        AddCaption("spouse", "Spouse", StatusBookLayout.FamilySpouse);
        AddCaption("brothers", "Brothers", StatusBookLayout.FamilyFields[5]);

        Self = AddValue("self", StatusBookLayout.FamilySelf);
        Spouse = AddValue("spouse", StatusBookLayout.FamilySpouse);

        Pane = new InputSlotPane
        {
            Name = "fields",
            EndsTypingOnEnterOrEscape = true,
            EndsTypingOnPressOutside = true
        };
        Pane.SetBounds(new Rectangle(0, 0, StatusBookLayout.Page.Width, StatusBookLayout.Page.Height));
        AddChild(Pane);

        Boxes = FieldNames.Select((name, i) =>
                          {
                              var box = HudText.Field(name, MAX_LENGTH);
                              box.IsTabStop = true;
                              box.SetBounds(StatusBookLayout.FamilyFields[i]);
                              Pane.AddChild(box);

                              return box;
                          })
                          .ToArray();

        VisibilityChanged += visible =>
        {
            if (!visible)
                EndTyping();
        };
    }

    /// <summary>The ten fields, in the order of <see cref="FamilyList" />.</summary>
    internal IReadOnlyList<UITextBox> Boxes { get; }

    internal string SelfShown => Self.Text;

    internal string SpouseShown => Spouse.Text;

    /// <summary>The names in the ten fields.</summary>
    public FamilyList Family
    {
        get => new()
        {
            Mother = Boxes[0].Text,
            Father = Boxes[1].Text,
            Son1 = Boxes[2].Text,
            Son2 = Boxes[3].Text,
            Brother1 = Boxes[4].Text,
            Brother2 = Boxes[5].Text,
            Brother3 = Boxes[6].Text,
            Brother4 = Boxes[7].Text,
            Brother5 = Boxes[8].Text,
            Brother6 = Boxes[9].Text
        };

        set
        {
            string[] names =
            [
                value.Mother, value.Father, value.Son1, value.Son2, value.Brother1,
                value.Brother2, value.Brother3, value.Brother4, value.Brother5, value.Brother6
            ];

            for (var i = 0; i < names.Length; i++)
                Boxes[i].ResetText(names[i]);
        }
    }

    public void ShowSelf(string name) => Self.Text = name;

    public void ShowSpouse(string name) => Spouse.Text = name;

    /// <summary>The fields give up the keys: the book closed.</summary>
    public void EndTyping() => Pane.EndTyping();

    private void AddCaption(string name, string text, Rectangle box)
    {
        var caption = HudText.Label($"{name}_caption", ThemeRoles.Text, HorizontalAlignment.Center);
        caption.Text = text;
        caption.SetBounds(StatusBookLayout.CaptionOver(box));
        AddChild(caption);
    }

    private UILabel AddValue(string name, Rectangle bounds)
    {
        var box = new ReliefBox($"{name}_box", false);
        box.SetBounds(bounds);
        AddChild(box);

        var value = HudText.Label(name, ThemeRoles.Text, HorizontalAlignment.Center);
        value.SetBounds(bounds);
        AddChild(value);

        return value;
    }
}
