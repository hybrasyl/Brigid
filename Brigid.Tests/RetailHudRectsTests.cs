#region
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Retail;
using Brigid.Definitions;
using Microsoft.Xna.Framework;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-156 D-E11: the rectangles of the retail layouts are those of the retail control files <c>_nbk_s</c> and
///     <c>_nbk_l</c>. The numbers here are the left, top, right and bottom that the files give,
///     but for the parts that a comment of <see cref="RetailHudRects" /> names, which lay over another part.
/// </summary>
public class RetailHudRectsTests
{
    [Theory]
    [InlineData(HudLayout.Regular, nameof(RetailHudRects.World), 3, 3, 619, 311)]
    [InlineData(HudLayout.Regular, nameof(RetailHudRects.TabArea), 87, 332, 531, 440)]
    [InlineData(HudLayout.Regular, nameof(RetailHudRects.ChatLines), 92, 338, 524, 434)]
    [InlineData(HudLayout.Regular, nameof(RetailHudRects.ChatInput), 94, 444, 524, 456)]
    [InlineData(HudLayout.Regular, nameof(RetailHudRects.Name), 563, 338, 635, 350)]
    [InlineData(HudLayout.Regular, nameof(RetailHudRects.Health), 6, 331, 39, 454)]
    [InlineData(HudLayout.Regular, nameof(RetailHudRects.HealthText), 6, 316, 66, 328)]
    [InlineData(HudLayout.Regular, nameof(RetailHudRects.Mana), 39, 331, 72, 454)]
    [InlineData(HudLayout.Regular, nameof(RetailHudRects.ManaText), 6, 463, 66, 475)]
    [InlineData(HudLayout.Regular, nameof(RetailHudRects.Zone), 234, 464, 384, 476)]
    [InlineData(HudLayout.Regular, nameof(RetailHudRects.Tile), 170, 464, 218, 476)]
    [InlineData(HudLayout.Regular, nameof(RetailHudRects.Weight), 396, 464, 450, 476)]
    [InlineData(HudLayout.Regular, nameof(RetailHudRects.Latency), 592, 316, 604, 326)]
    [InlineData(HudLayout.Regular, nameof(RetailButton.Expand), 559, 311, 580, 332)]
    [InlineData(HudLayout.Regular, nameof(RetailButton.LayoutStep), 619, 311, 640, 332)]
    [InlineData(HudLayout.Regular, nameof(RetailButton.Legend), 568, 377, 586, 395)]
    [InlineData(HudLayout.Regular, nameof(RetailButton.Map), 590, 377, 608, 395)]
    [InlineData(HudLayout.Regular, nameof(RetailButton.Group), 612, 377, 630, 395)]
    [InlineData(HudLayout.Regular, nameof(RetailButton.Settings), 568, 407, 586, 425)]
    [InlineData(HudLayout.Regular, nameof(RetailButton.Screenshot), 590, 407, 608, 425)]
    [InlineData(HudLayout.Regular, nameof(RetailButton.Help), 612, 407, 630, 425)]
    [InlineData(HudLayout.Regular, nameof(RetailButton.Mail), 81, 462, 102, 478)]
    [InlineData(HudLayout.Regular, nameof(RetailButton.QuickScreenshot), 125, 462, 146, 478)]
    [InlineData(HudLayout.Regular, nameof(RetailButton.GroupOpen), 103, 462, 124, 478)]
    [InlineData(HudLayout.Regular, nameof(RetailButton.PauseMenu), 621, 218, 638, 235)]
    [InlineData(HudLayout.Regular, nameof(RetailButton.Boards), 621, 240, 638, 257)]
    [InlineData(HudLayout.Regular, nameof(RetailButton.Community), 621, 262, 638, 279)]
    [InlineData(HudLayout.Regular, nameof(RetailButton.Emotes), 621, 284, 638, 301)]
    [InlineData(HudLayout.Regular, nameof(RetailHudRects.OrangeBar), 91, 316, 527, 328)]
    [InlineData(HudLayout.Regular, nameof(RetailHudRects.Server), 564, 461, 636, 473)]
    [InlineData(HudLayout.Mini, nameof(RetailHudRects.World), 3, 3, 619, 406)]
    [InlineData(HudLayout.Mini, nameof(RetailHudRects.TabArea), 87, 434, 531, 480)]
    [InlineData(HudLayout.Mini, nameof(RetailHudRects.ChatLines), 92, 439, 524, 475)]
    [InlineData(HudLayout.Mini, nameof(RetailHudRects.ChatInput), 94, 394, 524, 406)]
    [InlineData(HudLayout.Mini, nameof(RetailHudRects.Name), 6, 418, 78, 430)]
    [InlineData(HudLayout.Mini, nameof(RetailHudRects.Health), 4, 439, 80, 455)]
    [InlineData(HudLayout.Mini, nameof(RetailHudRects.HealthText), 14, 443, 74, 455)]
    [InlineData(HudLayout.Mini, nameof(RetailHudRects.Mana), 4, 458, 80, 474)]
    [InlineData(HudLayout.Mini, nameof(RetailHudRects.ManaText), 14, 462, 74, 474)]
    [InlineData(HudLayout.Mini, nameof(RetailHudRects.Zone), 537, 437, 632, 449)]
    [InlineData(HudLayout.Mini, nameof(RetailHudRects.Tile), 589, 462, 633, 474)]
    [InlineData(HudLayout.Mini, nameof(RetailHudRects.Weight), 537, 462, 579, 474)]
    [InlineData(HudLayout.Mini, nameof(RetailHudRects.Latency), 299, 416, 311, 426)]
    [InlineData(HudLayout.Mini, nameof(RetailButton.Expand), 533, 411, 554, 432)]
    [InlineData(HudLayout.Mini, nameof(RetailButton.LayoutStep), 619, 411, 640, 432)]
    [InlineData(HudLayout.Mini, nameof(RetailButton.Legend), 320, 412, 338, 430)]
    [InlineData(HudLayout.Mini, nameof(RetailButton.Map), 342, 412, 360, 430)]
    [InlineData(HudLayout.Mini, nameof(RetailButton.Group), 364, 412, 382, 430)]
    [InlineData(HudLayout.Mini, nameof(RetailButton.Settings), 464, 412, 482, 430)]
    [InlineData(HudLayout.Mini, nameof(RetailButton.Screenshot), 486, 412, 504, 430)]
    [InlineData(HudLayout.Mini, nameof(RetailButton.Help), 508, 412, 526, 430)]
    [InlineData(HudLayout.Mini, nameof(RetailButton.Mail), 392, 412, 410, 430)]
    [InlineData(HudLayout.Mini, nameof(RetailButton.QuickScreenshot), 436, 412, 454, 430)]
    [InlineData(HudLayout.Mini, nameof(RetailButton.GroupOpen), 414, 412, 432, 430)]
    [InlineData(HudLayout.Mini, nameof(RetailButton.PauseMenu), 621, 322, 638, 339)]
    [InlineData(HudLayout.Mini, nameof(RetailButton.Boards), 621, 344, 638, 361)]
    [InlineData(HudLayout.Mini, nameof(RetailButton.Community), 621, 366, 638, 383)]
    [InlineData(HudLayout.Mini, nameof(RetailButton.Emotes), 621, 388, 638, 405)]
    public void ARectangleIsThatOfTheControlFile(HudLayout layout, string name, int left, int top, int right, int bottom)
        => Assert.Equal(new Rectangle(left, top, right - left, bottom - top), RectOf(RetailHudRects.Of(layout)!, name));

    private static object? RectOf(RetailHudRects rects, string name)
        => Enum.TryParse<RetailButton>(name, out var button) ? rects.Buttons[button] : typeof(RetailHudRects).GetProperty(name)!.GetValue(rects);

    //a new rectangle needs a row above; the strips of the frame come from the world area
    [Fact]
    public void EachRectangleHasARow()
    {
        string[] computed = [nameof(RetailHudRects.TopEdge), nameof(RetailHudRects.LeftEdge), nameof(RetailHudRects.RightEdge), nameof(RetailHudRects.BottomArea)];

        var rows = typeof(RetailHudRectsTests).GetMethod(nameof(ARectangleIsThatOfTheControlFile))!
                                              .GetCustomAttributesData()
                                              .Where(data => data.AttributeType == typeof(InlineDataAttribute))
                                              .Select(data => (IReadOnlyList<System.Reflection.CustomAttributeTypedArgument>)data.ConstructorArguments[0].Value!)
                                              .Select(values => ((HudLayout)values[0].Value!, (string)values[1].Value!))
                                              .ToHashSet();

        foreach (var layout in new[] { HudLayout.Regular, HudLayout.Mini })
        {
            foreach (var property in typeof(RetailHudRects).GetProperties())
                if (property.GetValue(RetailHudRects.Of(layout)) is Rectangle && !computed.Contains(property.Name))
                    Assert.Contains((layout, property.Name), rows);

            foreach (var button in Enum.GetNames<RetailButton>())
                Assert.Contains((layout, button), rows);
        }
    }

    [Fact]
    public void TheTabsAreThoseOfTheControlFiles()
    {
        Assert.Equal([(533, 326, 558, 350), (533, 350, 558, 374), (533, 374, 558, 398), (533, 398, 558, 422), (533, 422, 558, 445), (533, 446, 558, 470)],
            Edges(RetailHudRects.Regular));

        Assert.Equal([(99, 408, 122, 431), (133, 408, 156, 431), (167, 408, 190, 431), (201, 408, 224, 431), (235, 408, 258, 431), (270, 408, 293, 431)],
            Edges(RetailHudRects.Mini));

        static IEnumerable<(int, int, int, int)> Edges(RetailHudRects rects) => rects.Tabs.Select(tab => (tab.Left, tab.Top, tab.Right, tab.Bottom));
    }

    [Fact]
    public void MiniHasNoOrangeBarAndNoServerAndNewHasNoRetailRectangles()
    {
        Assert.Null(RetailHudRects.Mini.OrangeBar);
        Assert.Null(RetailHudRects.Mini.Server);
        Assert.Null(RetailHudRects.Of(HudLayout.New));
    }

    //the frame and the world cover the screen with no gap and no overlap
    [Theory]
    [InlineData(HudLayout.Regular)]
    [InlineData(HudLayout.Mini)]
    public void TheFrameAndTheWorldFillTheScreen(HudLayout layout)
    {
        var rects = RetailHudRects.Of(layout)!;
        Rectangle[] parts = [rects.World, rects.TopEdge, rects.LeftEdge, rects.RightEdge, rects.BottomArea];

        Assert.Equal(ChaosGame.VIRTUAL_WIDTH * ChaosGame.VIRTUAL_HEIGHT, parts.Sum(part => part.Width * part.Height));

        for (var i = 0; i < parts.Length; i++)
            for (var j = i + 1; j < parts.Length; j++)
                Assert.False(parts[i].Intersects(parts[j]), $"{parts[i]} and {parts[j]}");
    }
}
