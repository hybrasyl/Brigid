using Brigid.Controls.Components;
using Brigid.Controls.World.Hud.Panel.Slots;
using Brigid.Definitions;
using Brigid.Models;
using Xunit;

namespace Brigid.Tests;

// The dispatcher moves no hover during a drag (BRIG-193), so a classic slot that a drag passes gets no mouse leave; the
// drag leave clears its drop border.
public class ClassicSlotDragTests
{
    [Fact]
    public void ADragThatMovesOffASlotClearsItsDropBorder()
    {
        var panel = new UIPanel { Name = "panel" };
        var source = new PanelSlot { Name = "slot_1" };
        var passed = new PanelSlot { Name = "slot_2" };
        panel.AddChild(source);
        panel.AddChild(passed);

        passed.OnDragMove(new DragMoveEvent { Payload = new SlotDragPayload { Source = source, SlotIndex = 1, SourcePanel = HudTab.Inventory } });
        Assert.True(passed.IsDropTarget);

        passed.OnDragLeave();

        Assert.False(passed.IsDropTarget);
        panel.Dispose();
    }
}
