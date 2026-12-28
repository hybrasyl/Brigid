using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering.Definitions;
using Brigid.Systems;
using Chaos.Geometry.Abstractions.Definitions;
using Microsoft.Xna.Framework;
using Xunit;

namespace Brigid.Tests;

// A creature with no sprite (sprite id 0) has no walk frames. When the server moves it, its walk snaps to the destination
// tile instead of sliding for the length of the human walk. The local player and a paperdoll aisling keep the human walk.
public class WalkAnimationTests
{
    [Fact]
    public void StartWalk_ACreatureWithNoSpriteSnapsToTheDestination()
    {
        var entity = new WorldEntity { Type = ClientEntityType.Creature, SpriteId = 0 };

        AnimationSystem.StartWalk(entity, Direction.Right, isCreature: true, walkFrameOverride: null);
        AnimationSystem.Advance(entity, 1);

        Assert.Equal(0, entity.AnimFrameCount);
        Assert.Equal(Vector2.Zero, entity.VisualOffset);
    }

    [Fact]
    public void StartWalk_ACreatureWithWalkFramesSlides()
    {
        var entity = new WorldEntity { Type = ClientEntityType.Creature, SpriteId = 40 };

        AnimationSystem.StartWalk(entity, Direction.Right, isCreature: true, walkFrameOverride: 4);
        AnimationSystem.Advance(entity, 1);

        Assert.Equal(4, entity.AnimFrameCount);
        Assert.NotEqual(Vector2.Zero, entity.VisualOffset);
    }

    //BRIG-246: the position of a walk comes from its time, one position for each pixel of the short axis, and each
    //position is on the line of the step, two pixels across for each pixel down
    [Theory]
    [InlineData(Direction.Up)]
    [InlineData(Direction.Right)]
    [InlineData(Direction.Down)]
    [InlineData(Direction.Left)]
    public void Advance_AWalkGlidesOnTheLineOfItsStep(Direction direction)
    {
        var entity = new WorldEntity { Type = ClientEntityType.Aisling };
        AnimationSystem.StartWalk(entity, direction, isLocalPlayer: true);

        var start = entity.VisualOffset;
        var positions = new HashSet<Vector2> { start };
        var last = start;

        Assert.Equal(28, Math.Abs(start.X));
        Assert.Equal(14, Math.Abs(start.Y));

        for (var ms = 0; (ms < 600) && (entity.AnimState == EntityAnimState.Walking); ms += 4)
        {
            AnimationSystem.Advance(entity, 4);

            var offset = entity.VisualOffset;

            Assert.Equal(offset.X, MathF.Truncate(offset.X));
            Assert.Equal(offset.Y, MathF.Truncate(offset.Y));
            Assert.Equal(Math.Abs(offset.X), 2 * Math.Abs(offset.Y));
            Assert.True(Math.Abs(offset.Y) <= Math.Abs(last.Y));
            Assert.True((offset == Vector2.Zero) || (Math.Sign(offset.X) == Math.Sign(start.X)));
            Assert.True((offset == Vector2.Zero) || (Math.Sign(offset.Y) == Math.Sign(start.Y)));

            positions.Add(offset);
            last = offset;
        }

        Assert.Equal(EntityAnimState.Idle, entity.AnimState);
        Assert.Equal(Vector2.Zero, entity.VisualOffset);
        Assert.Equal(15, positions.Count);
    }

    [Fact]
    public void Advance_OneLongUpdateGivesTheOffsetOfManyShortOnes()
    {
        //the offset is a function of the time of the walk, so a burst of updates after a stutter draws no other place
        var stepped = new WorldEntity { Type = ClientEntityType.Aisling };
        var jumped = new WorldEntity { Type = ClientEntityType.Aisling };
        AnimationSystem.StartWalk(stepped, Direction.Right, isLocalPlayer: true);
        AnimationSystem.StartWalk(jumped, Direction.Right, isLocalPlayer: true);

        for (var i = 0; i < 25; i++)
            AnimationSystem.Advance(stepped, 8);

        AnimationSystem.Advance(jumped, 200);

        Assert.Equal(jumped.VisualOffset, stepped.VisualOffset);
        Assert.Equal(jumped.AnimFrameIndex, stepped.AnimFrameIndex);
    }

    [Fact]
    public void StartWalk_AStepInTheSameDirectionGoesOnFromTheDrawnPosition()
    {
        //the server can send the next step of a creature before its walk ended: the creature must not jump to its tile
        var entity = new WorldEntity { Type = ClientEntityType.Creature, SpriteId = 40 };
        AnimationSystem.StartWalk(entity, Direction.Right, isCreature: true, walkFrameOverride: 5);
        var step = entity.VisualOffset;

        AnimationSystem.Advance(entity, 400);
        var left = entity.VisualOffset;
        Assert.NotEqual(Vector2.Zero, left);

        AnimationSystem.StartWalk(entity, Direction.Right, isCreature: true, walkFrameOverride: 5);
        Assert.Equal(step + left, entity.VisualOffset);

        while (entity.AnimState == EntityAnimState.Walking)
        {
            AnimationSystem.Advance(entity, 4);
            Assert.Equal(Math.Abs(entity.VisualOffset.X), 2 * Math.Abs(entity.VisualOffset.Y));
        }

        Assert.Equal(Vector2.Zero, entity.VisualOffset);
    }

    [Fact]
    public void StartWalk_AStepInAnotherDirectionStartsAtItsOwnOffset()
    {
        var entity = new WorldEntity { Type = ClientEntityType.Creature, SpriteId = 40 };
        AnimationSystem.StartWalk(entity, Direction.Right, isCreature: true, walkFrameOverride: 5);
        AnimationSystem.Advance(entity, 400);

        var other = new WorldEntity { Type = ClientEntityType.Creature, SpriteId = 40 };
        AnimationSystem.StartWalk(other, Direction.Down, isCreature: true, walkFrameOverride: 5);

        AnimationSystem.StartWalk(entity, Direction.Down, isCreature: true, walkFrameOverride: 5);
        Assert.Equal(other.VisualOffset, entity.VisualOffset);
    }

    [Fact]
    public void StartWalk_ABurstOfStepsDoesNotLeaveTheEntityFarBehind()
    {
        var entity = new WorldEntity { Type = ClientEntityType.Creature, SpriteId = 40 };

        for (var i = 0; i < 5; i++)
            AnimationSystem.StartWalk(entity, Direction.Right, isCreature: true, walkFrameOverride: 4);

        Assert.True(Math.Abs(entity.VisualOffset.Y) <= 28);
    }

    //a walk up the screen changes the tile at its start, and the body still draws on the tile that it comes from: until
    //it is on its tile, the entity draws in the stripe of that tile, so the foreground beside its path is not over it
    [Theory]
    [InlineData(Direction.Up)]
    [InlineData(Direction.Left)]
    public void SortDepth_AWalkUpTheScreenKeepsTheStripeThatItComesFrom(Direction direction)
    {
        var entity = new WorldEntity { Type = ClientEntityType.Aisling, TileX = 5, TileY = 5 };
        AnimationSystem.StartWalk(entity, direction, isLocalPlayer: true);

        Assert.Equal(11, entity.SortDepth);

        AnimationSystem.Advance(entity, 400);
        Assert.Equal(11, entity.SortDepth);

        AnimationSystem.Advance(entity, 100);
        Assert.Equal(10, entity.SortDepth);
    }

    [Theory]
    [InlineData(Direction.Down)]
    [InlineData(Direction.Right)]
    public void SortDepth_AWalkDownTheScreenHasTheStripeOfItsTile(Direction direction)
    {
        var entity = new WorldEntity { Type = ClientEntityType.Aisling, TileX = 5, TileY = 5 };
        AnimationSystem.StartWalk(entity, direction, isLocalPlayer: true);

        Assert.Equal(10, entity.SortDepth);
    }

    [Fact]
    public void Advance_TheLegFramesStillStepFourTimes()
    {
        var entity = new WorldEntity { Type = ClientEntityType.Aisling };
        AnimationSystem.StartWalk(entity, Direction.Down, isLocalPlayer: true);

        var frames = new List<int>();

        while (entity.AnimState == EntityAnimState.Walking)
        {
            if ((frames.Count == 0) || (frames[^1] != entity.AnimFrameIndex))
                frames.Add(entity.AnimFrameIndex);

            AnimationSystem.Advance(entity, 4);
        }

        Assert.Equal([0, 1, 2, 3], frames);
    }

    [Fact]
    public void StartWalk_TheLocalPlayerWithNoSpriteKeepsTheHumanWalkLength()
    {
        //the walk length paces the local player's walk input; a 75 ms walk would outrun the server's walk limit
        var entity = new WorldEntity { Type = ClientEntityType.Aisling, SpriteId = 40 };

        AnimationSystem.StartWalk(entity, Direction.Right, isCreature: true, isLocalPlayer: true, walkFrameOverride: null);

        Assert.Equal(4, entity.AnimFrameCount);
    }

    [Fact]
    public void StartWalk_APaperdollAislingUsesTheHumanWalk()
    {
        var entity = new WorldEntity { Type = ClientEntityType.Aisling };

        AnimationSystem.StartWalk(entity, Direction.Right);

        Assert.Equal(4, entity.AnimFrameCount);
    }
}
