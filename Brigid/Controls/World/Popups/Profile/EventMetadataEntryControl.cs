#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Data.Models;
#endregion

namespace Brigid.Controls.World.Popups.Profile;

/// <summary>
///     A single event row in the events tab. Uses the _nui_ski prefab template (211x43): the 32x32 state icon
///     (<see cref="EventStateArt" />: the <c>icon.event.*</c> art, else the frame of leicon.epf), event name, and circle
///     text. The entire row is clickable to show details.
/// </summary>
public sealed class EventMetadataEntryControl : PrefabPanel
{
    private readonly UILabel? LevelLabel;
    private readonly UILabel? NameLabel;
    private readonly UIImage? TileImage;
    private readonly RoleIcon StateIcon;

    public EventMetadataEntry? Entry { get; private set; }
    public EventState State { get; private set; }

    public EventMetadataEntryControl()
        : base("_nui_ski", false)
    {
        Height += 2;
        TileImage = CreateImage("TILE");
        StateIcon = new RoleIcon { Name = "state_icon" };
        StateIcon.SetBounds(GetRect("TILE"));
        AddChild(StateIcon);
        NameLabel = CreateLabel("NAME");
        NameLabel?.ForegroundColor = LegendColors.White;
        NameLabel?.PaddingLeft = 0;
        NameLabel?.PaddingRight = 0;
        NameLabel?.ShrinkToFit = false;
        
        LevelLabel = CreateLabel("LEVEL");
        LevelLabel?.Width = 150;
        LevelLabel?.ForegroundColor = LegendColors.White;
        LevelLabel?.ShrinkToFit = false;
    }

    public void Clear()
    {
        Entry = null;

        TileImage?.Texture = null;
        StateIcon.Role = null;

        NameLabel?.Text = string.Empty;

        LevelLabel?.Text = string.Empty;

        Visible = false;
    }

    /// <summary>
    ///     Fired when the row is clicked. Passes the bound entry and its state.
    /// </summary>
    public event EventMetadataClickedHandler? OnClicked;

    public override void OnClick(ClickEvent e)
    {
        if (Entry is not null)
        {
            OnClicked?.Invoke(Entry, State);
            e.Handled = true;
        }
    }

    public void SetEntry(EventMetadataEntry entry, EventState state)
    {
        Entry = entry;
        State = state;

        NameLabel?.Text = entry.Title;

        if (LevelLabel is not null)
        {
            LevelLabel.Text = EventStateArt.CircleText(entry.Page);
            LevelLabel.ForegroundColor = LegendColors.White;
        }

        EventStateArt.Show(state, StateIcon, TileImage);

        Visible = true;
    }

}