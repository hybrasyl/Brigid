#region
using Brigid.Controls.World.Popups.Dialog;
using Brigid.Rendering.Models;
using Microsoft.Xna.Framework;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     A creature portrait asks its frame source at each update and shows the frame that it gives when that is another
///     frame (BRIG-227), so an open dialogue shows the pack art that reads after the placeholder, a new crop, and the
///     frame after a clear of the renderer's cache.
/// </summary>
public sealed class NpcPortraitViewTests
{
    private static readonly SpriteFrame Placeholder = new(null, 24, 48, 0, 0);
    private static readonly SpriteFrame Art = new(null, 10, 20, 3, 4);

    [Fact]
    public void AnotherFrameFromTheSource_Shows()
    {
        using var view = new NpcPortraitView();
        var next = Placeholder;
        var reads = 0;

        view.SetPortrait(
            Placeholder,
            () =>
            {
                reads++;

                return next;
            });

        view.Update(new GameTime());
        Assert.Equal(Placeholder, view.Frame);

        next = Art;
        view.Update(new GameTime());
        Assert.Equal(Art, view.Frame);

        //the source is asked while the portrait shows, so a later change shows too
        next = Placeholder;
        view.Update(new GameTime());
        Assert.Equal(Placeholder, view.Frame);
        Assert.Equal(3, reads);
    }

    [Fact]
    public void ASourceThatGivesNothing_KeepsTheFrame()
    {
        using var view = new NpcPortraitView();

        view.SetPortrait(Art, static () => null);
        view.Update(new GameTime());

        Assert.Equal(Art, view.Frame);
    }

    [Fact]
    public void AnotherPortrait_EndsTheSource()
    {
        using var view = new NpcPortraitView();
        var reads = 0;

        view.SetPortrait(
            Placeholder,
            () =>
            {
                reads++;

                return Art;
            });
        view.SetPortrait(null, false);
        view.Update(new GameTime());

        Assert.Equal(0, reads);
        Assert.Null(view.Frame);
    }
}
