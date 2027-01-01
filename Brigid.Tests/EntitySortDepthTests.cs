using Brigid.Collections;
using Brigid.Systems;
using Chaos.Geometry.Abstractions.Definitions;
using Xunit;
using static Brigid.Tests.DisplayUserPackets;

namespace Brigid.Tests;

// The draw order follows the stripe of each entity (BRIG-246). The stripe of an entity changes at the end of a walk with
// no change of its tile, so the sorted list must be made again then: the draw reads the entities stripe by stripe, and
// an entity in a stale place would hold back every entity after it.
[Collection("WorldState")]
public sealed class EntitySortDepthTests
{
    private const uint WALKER = 0x7E57_0010;
    private const uint OTHER = 0x7E57_0011;

    [Fact]
    public void HandleCreatureTurn_ATurnInAWalkKeepsTheGlideAndLetsAnAttackShow()
    {
        try
        {
            WorldState.AddOrUpdateAisling(Display(WALKER, Body()));

            var walker = WorldState.GetEntity(WALKER)!;
            WorldState.HandleCreatureWalk(WALKER, walker.TileX, walker.TileY, Direction.Right);
            AnimationSystem.Advance(walker, 200);

            var offset = walker.VisualOffset;
            Assert.NotEqual(Microsoft.Xna.Framework.Vector2.Zero, offset);

            WorldState.HandleCreatureTurn(WALKER, Direction.Down);

            Assert.Equal(Direction.Down, walker.Direction);
            Assert.Equal(offset, walker.VisualOffset);

            //the walk animation ended, so a body animation that the server sends after the turn starts
            AnimationSystem.StartBodyAnimation(walker, Chaos.DarkAges.Definitions.BodyAnimation.Assail, 25);
            Assert.Equal(Brigid.Definitions.EntityAnimState.BodyAnim, walker.AnimState);

            //and the aisling still goes on to its tile
            AnimationSystem.Advance(walker, 100);
            Assert.True(Math.Abs(walker.VisualOffset.Y) < Math.Abs(offset.Y));

            AnimationSystem.Advance(walker, 400);
            Assert.Equal(Microsoft.Xna.Framework.Vector2.Zero, walker.VisualOffset);
        } finally
        {
            WorldState.RemoveEntity(WALKER);
        }
    }

    [Fact]
    public void HandleCreatureWalk_AWalkFromAnotherTileStartsAtItsOwnOffset()
    {
        try
        {
            WorldState.AddOrUpdateAisling(Display(WALKER, Body()));

            var walker = WorldState.GetEntity(WALKER)!;
            WorldState.HandleCreatureWalk(WALKER, walker.TileX, walker.TileY, Direction.Right);
            AnimationSystem.Advance(walker, 200);

            //the server says that the aisling comes from a tile where the client does not have it
            WorldState.HandleCreatureWalk(WALKER, 9, 9, Direction.Right);

            Assert.Equal((10, 9), (walker.TileX, walker.TileY));
            Assert.Equal(new Microsoft.Xna.Framework.Vector2(-28, -14), walker.VisualOffset);
        } finally
        {
            WorldState.RemoveEntity(WALKER);
        }
    }

    [Fact]
    public void AddOrUpdateAisling_ANewLookOnTheSameTileKeepsTheGlide()
    {
        try
        {
            WorldState.AddOrUpdateAisling(Display(WALKER, Body()));

            var walker = WorldState.GetEntity(WALKER)!;
            WorldState.HandleCreatureWalk(WALKER, walker.TileX, walker.TileY, Direction.Right);
            AnimationSystem.Advance(walker, 200);

            var drawn = walker.VisualOffset;
            Assert.NotEqual(Microsoft.Xna.Framework.Vector2.Zero, drawn);

            WorldState.AddOrUpdateAisling(Display(WALKER, Body(), walker.TileX, walker.TileY));

            Assert.Equal(drawn, walker.VisualOffset);

            //a packet that puts the aisling on another tile still snaps
            WorldState.AddOrUpdateAisling(Display(WALKER, Body()));
            Assert.Equal(Microsoft.Xna.Framework.Vector2.Zero, walker.VisualOffset);
        } finally
        {
            WorldState.RemoveEntity(WALKER);
        }
    }

    [Fact]
    public void GetSortedEntities_SortsAgainWhenAWalkEnds()
    {
        try
        {
            //both at 1, 1: the one with the lower id is first
            WorldState.AddOrUpdateAisling(Display(WALKER, Body()));
            WorldState.AddOrUpdateAisling(Display(OTHER, Body()));

            var walker = WorldState.GetEntity(WALKER)!;
            AnimationSystem.StartWalk(walker, Direction.Up);
            WorldState.MarkSortDirty();

            Assert.Equal([OTHER, WALKER], WorldState.GetSortedEntities().Select(entity => entity.Id));

            //the walk ends with no change of a tile and no mark
            AnimationSystem.Advance(walker, 1000);

            Assert.Equal([WALKER, OTHER], WorldState.GetSortedEntities().Select(entity => entity.Id));
        } finally
        {
            WorldState.RemoveEntity(WALKER);
            WorldState.RemoveEntity(OTHER);
        }
    }
}
