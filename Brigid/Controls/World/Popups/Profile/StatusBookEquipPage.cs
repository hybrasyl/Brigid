#region
using System.Globalization;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Retail;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Data.Repositories;
using Brigid.Rendering;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World.Popups.Profile;

/// <summary>
///     The Equip page of both status books (BRIG-156 E4): the 18 slots of the wire around the figure, the social status,
///     the profile fields, the portrait, the nation and the profile text. The page of the player also has the six stats;
///     the page of another player is read-only and has its slots lower. The book gives the page its data.
/// </summary>
internal sealed class StatusBookEquipPage : UIPanel
{
    /// <summary>The fields of the page. It has no nation field, because the nation has a box of its own.</summary>
    internal static readonly string[] Fields = ["Name", "Class", "Guild", "Rank", "Title"];

    private static readonly string[] StatNames = ["STR", "WIS", "DEX", "INT", "CON", "AC"];

    private const int TEXT_PAD = 3;
    private const int BADGE_PAD = 4;
    private const int STATUS_ICON = 11;

    private readonly Func<ushort, DisplayColor, IconTexture?> IconSource;
    private readonly Func<byte, Texture2D?> BadgeSource;
    private readonly EquipmentSlotControl[] Slots;
    private readonly UILabel[] FieldValues;
    private readonly UILabel[] StatValues;
    private readonly StatusIcon StatusMark;
    private readonly UILabel StatusText;
    private readonly UIImage Portrait;
    private readonly UIImage Badge;
    private readonly UILabel NationName;
    private readonly ProfileTextBox TextBox;
    private readonly Rectangle StatusBox;

    //the bytes of the portrait that shows, so an unchanged portrait is not decoded again
    private byte[]? ShownPortrait;

    /// <param name="readOnly">True for another player: no unequip, no drag, no drop and no stats.</param>
    /// <param name="iconSource">The icon of an item sprite in a colour; null for the icons of the UI renderer.</param>
    /// <param name="badgeSource">The badge of a nation id; null for the badges of the UI renderer.</param>
    public StatusBookEquipPage(
        bool readOnly,
        Func<ushort, DisplayColor, IconTexture?>? iconSource = null,
        Func<byte, Texture2D?>? badgeSource = null)
    {
        Name = "equip";
        IconSource = iconSource ?? HudItemSlotControl.ItemIcon;
        BadgeSource = badgeSource ?? (id => UiRenderer.Instance?.GetNationBadge(id));
        var down = readOnly ? StatusBookLayout.OTHER_SLOTS_DOWN : 0;

        //the slots draw over the edges of the figure
        Model = new CharacterModelControl(scale: 1);
        Model.SetBounds(Down(StatusBookLayout.Figure, down));
        AddChild(Model);

        Slots = EquipmentSlots.All.Where(spec => spec.Wire is not null).Select(spec => NewSlot(spec, readOnly, down)).ToArray();

        StatusBox = Down(StatusBookLayout.Status, down);
        StatusMark = new StatusIcon { Name = "status_icon", IsHitTestVisible = false };
        StatusMark.SetBounds(new Rectangle(StatusBox.X + 1, StatusBox.Y, STATUS_ICON, STATUS_ICON));

        StatusText = HudText.Label("status", ThemeRoles.Text, HorizontalAlignment.Center);
        StatusText.SetBounds(new Rectangle(StatusBox.X + STATUS_ICON + 1, StatusBox.Y, StatusBox.Width - STATUS_ICON - 2, StatusBox.Height));

        AddChild(new BoxElement("status_box", StatusBox));
        AddChild(StatusMark);
        AddChild(StatusText);

        FieldValues = AddFields();
        StatValues = readOnly ? [] : AddStats();

        AddChild(new BoxElement("portrait_box", StatusBookLayout.Portrait));
        Portrait = Image("portrait", StatusBookLayout.Portrait);

        AddChild(new BoxElement("nation_badge_box", StatusBookLayout.NationBadge));
        var badge = StatusBookLayout.NationBadge;
        badge.Inflate(-BADGE_PAD, -BADGE_PAD);
        Badge = Image("nation_badge", badge);

        AddChild(new BoxElement("nation_box", StatusBookLayout.NationName));
        NationName = HudText.Label("nation", ThemeRoles.Text, HorizontalAlignment.Center);
        NationName.SetBounds(StatusBookLayout.NationName);
        AddChild(NationName);

        TextBox = new ProfileTextBox();
        TextBox.SetBounds(StatusBookLayout.ProfileText);
        TextBox.Clicked += () => ProfileTextClicked?.Invoke();
        AddChild(TextBox);
    }

    /// <summary>A double click on an item: take it off.</summary>
    public event Action<EquipmentSlot>? UnequipRequested;

    /// <summary>An item of the inventory slot dropped on a slot: use it, which equips it.</summary>
    public event Action<byte>? EquipRequested;

    /// <summary>A click on the profile text.</summary>
    public event Action? ProfileTextClicked;

    /// <summary>The tooltip lines of a slot, or null for slots with no tooltip (another player's items have no names).</summary>
    public Func<EquipmentSlotSpec, IReadOnlyList<TooltipLine>>? SlotLines { get; init; }

    internal CharacterModelControl Model { get; }

    internal IReadOnlyList<EquipmentSlotControl> SlotControls => Slots;

    internal string FieldShown(string field) => FieldValues[Array.IndexOf(Fields, field)].Text;

    internal string StatShown(string stat) => StatValues[Array.IndexOf(StatNames, stat)].Text;

    internal string StatusShown => StatusText.Text;

    internal string NationShown => NationName.Text;

    internal ProfileTextBox ProfileText => TextBox;

    /// <summary>Shows the item of <paramref name="sprite" /> in <paramref name="slot" />, or an empty slot for null.</summary>
    public void ShowItem(EquipmentSlot slot, (ushort Sprite, DisplayColor Color)? item)
    {
        if (Slots.FirstOrDefault(control => control.Spec.Wire == slot) is { } control)
            control.Show(item is { Sprite: not 0 } shown ? IconSource(shown.Sprite, shown.Color) : null);
    }

    /// <summary>Shows the fields, in the order of <see cref="Fields" />.</summary>
    public void ShowFields(string name, string className, string guild, string rank, string title)
    {
        string[] values = [name, className, guild, rank, title];

        for (var i = 0; i < values.Length; i++)
            FieldValues[i].Text = values[i];
    }

    public void ShowStats(int strength, int wisdom, int dexterity, int intelligence, int constitution, int armorClass)
    {
        int[] values = [strength, wisdom, dexterity, intelligence, constitution, armorClass];

        for (var i = 0; i < StatValues.Length; i++)
            StatValues[i].Text = values[i].ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Shows the badge and the name of a nation; the id 0 has no badge.</summary>
    public void ShowNation(byte id, string name)
    {
        Badge.Texture = id == 0 ? null : BadgeSource(id);
        NationName.Text = name;
    }

    public void ShowStatus(SocialStatus status)
    {
        StatusMark.Show(status, StatusIcon.NemotsFrame);
        StatusText.Text = UiComponentRepository.GetSocialStatusName(status);
    }

    public void ShowPortrait(byte[]? portrait)
    {
        if (ReferenceEquals(portrait, ShownPortrait))
            return;

        ShownPortrait = portrait;
        ProfilePortrait.Show(Portrait, portrait);
    }

    public void ShowProfileText(string text) => TextBox.Text = text;

    private static Rectangle Down(Rectangle bounds, int down) => new(bounds.X, bounds.Y + down, bounds.Width, bounds.Height);

    private EquipmentSlotControl NewSlot(EquipmentSlotSpec spec, bool readOnly, int down)
    {
        var slot = new EquipmentSlotControl(spec, readOnly);
        slot.SetBounds(Down(StatusBookLayout.Slots[spec.Wire!.Value], down));
        slot.UnequipRequested += wire => UnequipRequested?.Invoke(wire);
        slot.EquipRequested += inventorySlot => EquipRequested?.Invoke(inventorySlot);
        slot.PointerChanged += OnPointerChanged;
        AddChild(slot);

        return slot;
    }

    private void OnPointerChanged(EquipmentSlotControl slot, bool entered)
    {
        if (SlotLines is not { } lines || ITooltipHost.Above(this) is not { } host)
            return;

        if (entered)
            host.ShowTooltip(slot, () => lines(slot.Spec));
        else
            host.HideTooltip(slot);
    }

    private UILabel[] AddFields()
    {
        var labels = ProfileFieldRows.AddLabels(this, Fields);

        for (var i = 0; i < Fields.Length; i++)
        {
            labels[i].SetBounds(StatusBookLayout.FieldLabel(i));

            var box = new ReliefBox($"{Fields[i].ToLowerInvariant()}_box", false);
            box.SetBounds(StatusBookLayout.FieldValue(i));
            AddChild(box);
        }

        var values = ProfileFieldRows.AddValues(this, Fields.Length, Fields);

        for (var i = 0; i < values.Length; i++)
        {
            //the height of the label, so the two texts are on one line
            var box = StatusBookLayout.FieldValue(i);
            values[i].SetBounds(new Rectangle(box.X + TEXT_PAD, box.Y, box.Width - 2 * TEXT_PAD, StatusBookLayout.FieldLabel(i).Height));
        }

        return values;
    }

    private UILabel[] AddStats()
        => StatNames.Select((name, i) =>
                    {
                        var (captionBounds, valueBounds) = StatusBookLayout.Stat(i % 3, i / 3);
                        var id = name.ToLowerInvariant();
                        AddBoxed($"{id}_caption", captionBounds, true, HudText.Label($"{id}_caption_text", ThemeRoles.TextTitle, HorizontalAlignment.Center), 1).Text = name;

                        return AddBoxed(id, valueBounds, false, HudText.Label($"{id}_text", ThemeRoles.Text, HorizontalAlignment.Right), TEXT_PAD);
                    })
                    .ToArray();

    private UILabel AddBoxed(string name, Rectangle bounds, bool raised, UILabel label, int pad)
    {
        var box = new ReliefBox(name, raised);
        box.SetBounds(bounds);
        AddChild(box);
        label.SetBounds(new Rectangle(bounds.X + pad, bounds.Y + RetailHudRects.TEXT_TOP, bounds.Width - 2 * pad, TextRenderer.CHAR_HEIGHT));
        AddChild(label);

        return label;
    }

    private UIImage Image(string name, Rectangle bounds)
    {
        var image = new UIImage
        {
            Name = name,
            ScaleToFit = true,
            IsHitTestVisible = false
        };

        image.SetBounds(bounds);
        AddChild(image);

        return image;
    }

    /// <summary>A box on the <see cref="ThemeRoles.HudBox" /> part, else a dark box with a border.</summary>
    private sealed class BoxElement : UIElement
    {
        public BoxElement(string name, Rectangle bounds)
        {
            Name = name;
            IsHitTestVisible = false;
            SetBounds(bounds);
        }

        public override void Draw(SpriteBatch spriteBatch)
        {
            if (!Visible)
                return;

            base.Draw(spriteBatch);
            DrawSlotBox(spriteBatch, ScreenBounds, ThemeRoles.HudBox);
        }
    }
}
