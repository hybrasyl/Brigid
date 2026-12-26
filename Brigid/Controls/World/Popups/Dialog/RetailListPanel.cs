#region
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
#endregion

namespace Brigid.Controls.World.Popups.Dialog;

/// <summary>
///     The list of the retail NPC dialogue: the player's items, skills or spells, or the NPC's skills or spells, in two
///     columns. A click selects an entry; OK or a double click picks it. A scroll clears the selection. An entry that the
///     player knows already takes no click, as in the NPC list window of New.
/// </summary>
internal sealed class RetailListPanel : FramePanel
{
    private readonly ScrollModel Model = new();
    private readonly NpcListRow[] Rows = new NpcListRow[RetailDialogueLayout.LIST_ROWS * RetailDialogueLayout.LIST_COLUMNS];
    private readonly TextButton Ok;
    private IReadOnlyList<NpcListEntry> Entries = [];
    private NpcListEntry? Selected;

    public RetailListPanel()
    {
        Name = "list";
        Visible = false;
        SetBounds(RetailDialogueLayout.List);

        for (var i = 0; i < Rows.Length; i++)
        {
            var row = new NpcListRow { Name = $"entry_{i}" };
            row.SetBounds(RetailDialogueLayout.EntryAt(i));
            row.Clicked += Select;
            row.Picked += entry => Picked?.Invoke(entry);
            Rows[i] = row;
            AddChild(row);
        }

        var bar = HudScrollBar.ForWindow(Model, "scroll_bar");
        bar.SetBounds(RetailDialogueLayout.ListBar);
        AddChild(bar);

        Ok = new TextButton("OK", RetailDialogueLayout.ListOk.Width, RetailDialogueLayout.ListOk.Height) { Name = "ok" };
        Ok.SetBounds(RetailDialogueLayout.ListOk);
        Ok.Clicked += () => PickSelected();
        AddChild(Ok);

        //another entry is under the pointer after a scroll, so the next click is not the second of a double click
        Model.Changed += _ =>
        {
            MarkRebound();
            Select(null);
        };
    }

    public event Action<NpcListEntry>? Picked;

    /// <summary>The entries of the list. Internal for the tests.</summary>
    internal IReadOnlyList<NpcListEntry> EntriesShown => Entries;

    public void Show(IReadOnlyList<NpcListEntry> entries)
    {
        Entries = entries;
        MarkRebound();
        Model.SetMetrics((entries.Count + RetailDialogueLayout.LIST_COLUMNS - 1) / RetailDialogueLayout.LIST_COLUMNS, RetailDialogueLayout.LIST_ROWS);
        Model.ScrollToStart();
        Select(null);
        Visible = true;
    }

    /// <summary>OK is enabled for a selected entry while no reply waits.</summary>
    public void Refresh(bool waiting) => Ok.SetEnabled(Selected is not null && !waiting);

    public void Wheel(int delta) => Model.WheelNotch(delta);

    public void PickSelected()
    {
        if (Selected is { } entry)
            Picked?.Invoke(entry);
    }

    private void Select(NpcListEntry? entry)
    {
        Selected = entry;
        Ok.SetEnabled(entry is not null);

        for (var i = 0; i < Rows.Length; i++)
        {
            var index = Model.Offset * RetailDialogueLayout.LIST_COLUMNS + i;
            Rows[i].Show(index < Entries.Count ? Entries[index] : null);
            Rows[i].IsSelected = (entry is not null) && ReferenceEquals(Rows[i].Entry, entry);
        }
    }
}
