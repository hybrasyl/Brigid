using Brigid.Collections;
using Brigid.Controls.World.Popups.WorldList;
using Brigid.Models;
using Brigid.Rendering;
using Chaos.DarkAges.Definitions;
using Xunit;

namespace Brigid.Tests;

// BRIG-154: the Community window of the new HUD asks for the same world list as the classic Aisling list, so the classic
// list shows on a list that comes only when it asked for it, or shows already. The collections that set
// DisableParallelization run alone, so this class can change the static WorldState.
[Collection("FontEngine")]
public sealed class WorldListControlTests : IDisposable
{
    public WorldListControlTests() => FontEngine.Initialize(0);

    public void Dispose() => WorldState.WorldList.Clear();

    private static readonly WorldListEntry Ana = new("Ana", null, BaseClass.Priest, false, false, WorldListColor.White, SocialStatus.Awake);

    [Fact]
    public void AListThatTheClassicWindowDidNotAskForDoesNotShowIt()
    {
        using var window = new WorldListControl("Dark Ages");

        WorldState.WorldList.Update([Ana], 1);
        Assert.False(window.Visible);

        window.ExpectList();
        WorldState.WorldList.Update([Ana], 1);
        Assert.True(window.Visible);

        //once it shows, the next list refreshes it
        window.Hide();
        WorldState.WorldList.Update([Ana], 1);
        Assert.False(window.Visible);
    }

    //a close before the list comes (a change to the new HUD) clears the request, so a later list does not open the window
    [Fact]
    public void ACloseBeforeTheListComesClearsTheRequest()
    {
        using var window = new WorldListControl("Dark Ages");

        window.ExpectList();
        window.Close();
        WorldState.WorldList.Update([Ana], 1);

        Assert.False(window.Visible);
    }
}
