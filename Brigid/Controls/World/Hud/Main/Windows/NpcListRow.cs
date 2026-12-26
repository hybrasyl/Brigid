#region
using Brigid.Controls.Components;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Controls.World.Hud.Main.Windows;

/// <summary>
///     One row of an NPC list, in the NPC list window and in the retail dialogue: the icon at 32 by 32 and the name; an empty
///     row hides. A double click picks the entry; a known learn entry shows its name in the disabled colour, its icon at
///     half alpha, and takes no click.
/// </summary>
internal sealed class NpcListRow : UIPanel
{
    private const int ICON = 32;
    private const int GAP = 3;
    private const float KNOWN_ALPHA = 0.5f;

    private readonly UILabel NameText = HudText.Label("name", ThemeRoles.Text);
    private bool Hovered;

    public NpcListRow() => AddChild(NameText);

    /// <summary>The entry of the row, or null for an empty row.</summary>
    public NpcListEntry? Entry { get; private set; }

    internal string NameShown => NameText.Text;

    internal string NameRole { get; private set; } = ThemeRoles.Text;

    internal bool ShowsHover => Hovered;

    /// <summary>A double click on an entry that the player can pick.</summary>
    public event Action<NpcListEntry>? Picked;

    /// <summary>A click on an entry that the player can pick.</summary>
    public event Action<NpcListEntry>? Clicked;

    /// <summary>True for the selected entry of a host that selects (the retail dialogue).</summary>
    public bool IsSelected { get; set; }

    public void Show(NpcListEntry? entry)
    {
        Entry = entry;
        Visible = entry is not null;
        NameText.Text = entry?.Name ?? string.Empty;
        NameRole = entry is { Known: true } ? ThemeRoles.TextDisabled : ThemeRoles.Text;
        NameText.SetForegroundRole(NameRole);
    }

    public override void SetBounds(Rectangle bounds)
    {
        base.SetBounds(bounds);
        NameText.SetBounds(new Rectangle(ICON + GAP, 0, Math.Max(0, bounds.Width - ICON - GAP), bounds.Height));
    }

    public override void OnClick(ClickEvent e)
    {
        if ((e.Button != MouseButton.Left) || Entry is not { } entry)
            return;

        if (!entry.Known)
            Clicked?.Invoke(entry);

        e.Handled = true;
    }

    public override void OnDoubleClick(DoubleClickEvent e)
    {
        if ((e.Button != MouseButton.Left) || Entry is not { } entry)
            return;

        if (!entry.Known)
            Picked?.Invoke(entry);

        e.Handled = true;
    }

    public override void OnMouseEnter()
    {
        base.OnMouseEnter();
        Hovered = true;
    }

    public override void OnMouseLeave()
    {
        base.OnMouseLeave();
        Hovered = false;
    }

    protected internal override Color? DrawnBackgroundColor
        => IsSelected ? ThemeColor(ThemeRoles.RowSelected)
            : Hovered && Entry is { Known: false } ? ThemeColor(ThemeRoles.RowHover) : null;

    protected override void DrawChrome(SpriteBatch spriteBatch, Rectangle bounds)
    {
        base.DrawChrome(spriteBatch, bounds);

        if (Entry?.Icon is not { } icon)
            return;

        var tint = Entry.Known ? Color.White * KNOWN_ALPHA : Color.White;
        DrawTexture(spriteBatch, icon.Texture, icon.PositionIn(bounds with { Width = ICON, Height = ICON }), tint);
    }
}
