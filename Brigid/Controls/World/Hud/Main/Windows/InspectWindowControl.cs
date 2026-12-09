#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Popups.Profile;
using Brigid.Models;
using Brigid.Rendering;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     The Inspect window of the new HUD (BRIG-196, D47): another player, read-only, in place of the other-profile view
///     (<c>OtherProfileTabControl</c>), which the classic HUDs keep. At the left the slots and the figure of the Equipment
///     window, read-only (<see cref="EquipmentSlotControl.ReadOnly" />); at the right the portrait, the fields of the
///     Details window (Name, Class, Species, Guild, Rank, Nation, Title) and the profile text. The title row of the panel has
///     the legend button, which opens the player's legend, and the group button (<see cref="AddTitleButtons" />): G while
///     the player's group is open, which asks to join the group, and a disabled X while it is closed, which sends nothing. The host sets the panel title to the player's name.
/// </summary>
internal sealed class InspectWindowControl : HudWindowContent
{
    private readonly Func<ushort, DisplayColor, IconTexture?> IconSource;
    private readonly EquipmentSlotControl[] Slots;
    private readonly UILabel[] FieldLabels;
    private readonly UILabel[] FieldValues;
    private readonly UIImage Portrait;
    private readonly ProfileTextBox ProfileText;
    private InspectLayout? Layout;

    /// <param name="iconSource">The icon of an item sprite in a colour; null for the icons of <see cref="UiRenderer" />.</param>
    public InspectWindowControl(Func<ushort, DisplayColor, IconTexture?>? iconSource = null)
    {
        Name = "inspect_window";
        IconSource = iconSource ?? HudItemSlotControl.ItemIcon;

        Slots = new EquipmentSlotControl[EquipmentSlots.All.Length];

        for (var i = 0; i < Slots.Length; i++)
        {
            Slots[i] = new EquipmentSlotControl(EquipmentSlots.All[i], readOnly: true);
            AddChild(Slots[i]);
        }

        Model = new CharacterModelControl();
        AddChild(Model);

        FieldLabels = ProfileFieldRows.AddLabels(this);
        FieldValues = ProfileFieldRows.AddValues(this, ProfileFieldRows.Names.Length);

        Portrait = new UIImage
        {
            Name = "portrait",
            ScaleToFit = true,
            IsHitTestVisible = false
        };
        AddChild(Portrait);

        ProfileText = new ProfileTextBox();
        AddChild(ProfileText);
    }

    /// <summary>The legend button: the world screen opens the Legend window with the player's marks.</summary>
    public event Action<InspectProfile>? LegendRequested;

    /// <summary>The group button: the world screen asks to join the group of the player with this name.</summary>
    public event Action<string>? GroupRequested;

    /// <summary>The legend button in the title row, or null before <see cref="AddTitleButtons" />.</summary>
    internal IconButton? LegendButton { get; private set; }

    /// <summary>The group button in the title row, or null before <see cref="AddTitleButtons" />.</summary>
    internal TextButton? GroupButton { get; private set; }

    /// <summary>
    ///     Adds the legend button and, at its left, the group button to the title row of <paramref name="panel" />, beside
    ///     the swap button.
    /// </summary>
    public void AddTitleButtons(HudPanel panel)
    {
        LegendButton = panel.AddTitleButton("legend", ThemeRoles.IconPanelLegend, ButtonTooltip.Text("Legend"));
        LegendButton.Clicked += () =>
        {
            if (Profile is { } profile)
                LegendRequested?.Invoke(profile);
        };

        GroupButton = panel.AddTitleTextButton("group", GroupLetter, ButtonTooltip.Text(() => Profile?.GroupOpen == false ? "Group closed" : "Ask to join the group"));
        GroupButton.Clicked += () =>
        {
            if (Profile is { Name.Length: > 0 } profile)
                GroupRequested?.Invoke(profile.Name);
        };
    }

    //G while the player's group is open (and before the first profile), X while it is closed
    private string GroupLetter => Profile?.GroupOpen == false ? "X" : "G";

    /// <summary>The profile that shows, or null before the first.</summary>
    public InspectProfile? Profile { get; private set; }

    internal CharacterModelControl Model { get; }

    internal IReadOnlyList<EquipmentSlotControl> SlotControls => Slots;

    internal string FieldShown(int index) => FieldValues[index].Text;

    internal string ProfileTextShown => ProfileText.Text;

    /// <summary>Shows a profile; a second profile replaces the first.</summary>
    public void Show(InspectProfile profile)
    {
        Profile = profile;

        string[] values = [profile.Name, profile.ClassName, profile.Species, profile.GuildName, profile.GuildRank, profile.NationName, profile.Title];

        for (var i = 0; i < FieldValues.Length; i++)
            FieldValues[i].Text = values[i];

        foreach (var slot in Slots)
            slot.Show(
                slot.Spec.Wire is { } wire && profile.Equipment.FirstOrDefault(item => (item.Slot == wire) && (item.Sprite != 0)) is { Sprite: not 0 } item
                    ? IconSource(item.Sprite, item.Color)
                    : null);

        ProfilePortrait.Show(Portrait, profile.Portrait);
        ProfileText.Text = profile.ProfileText;
        GroupButton?.SetText(GroupLetter);
        GroupButton?.SetEnabled(profile.GroupOpen);
    }

    /// <summary>Shows the player's figure; the window owns it. Null when the aisling is not on the screen.</summary>
    public void SetModel(Texture2D? figure) => Model.SetTexture(figure);

    protected override void LayOut(int width, int height)
    {
        var layout = MainHudLayout.InspectIn(width, height);
        Layout = layout;

        for (var i = 0; i < Slots.Length; i++)
            Slots[i].SetBounds(layout.Slots[i]);

        Model.SetBounds(layout.Model);

        for (var i = 0; i < FieldLabels.Length; i++)
        {
            FieldLabels[i].SetBounds(layout.Labels[i]);
            FieldValues[i].SetBounds(layout.Values[i]);
        }

        Portrait.SetBounds(layout.Portrait);
        ProfileText.SetBounds(layout.ProfileText);
    }

    //the box of the portrait: the hud.box part, else a dark box with a border, as in the Details window
    protected override void DrawChrome(SpriteBatch spriteBatch, Rectangle bounds)
    {
        if (Layout is { } layout)
            DrawSlotBox(spriteBatch, new Rectangle(bounds.X + layout.Portrait.X, bounds.Y + layout.Portrait.Y, layout.Portrait.Width, layout.Portrait.Height), ThemeRoles.HudBox);
    }

    public override void Dispose()
    {
        Model.SetTexture(null);
        base.Dispose();
    }
}
