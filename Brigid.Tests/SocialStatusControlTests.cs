#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Popups;
using Brigid.Data.Repositories;
using Brigid.Definitions;
using Brigid.Rendering;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>BRIG-156 E4: the social status picker of the retail layouts.</summary>
[Collection("FontEngine")]
public sealed class SocialStatusControlTests : IDisposable
{
    private readonly SocialStatusControl Picker;
    private readonly List<SocialStatus> Picks = [];

    public SocialStatusControlTests()
    {
        FontEngine.Initialize(0);
        Picker = new SocialStatusControl();
        Picker.StatusPicked += Picks.Add;
    }

    public void Dispose() => Picker.Dispose();

    private IconButton Button(SocialStatus status) => Picker.FindChild<IconButton>($"status_{(byte)status}")!;

    private string ShownName => Picker.FindChild<UILabel>("status_name")!.Text;

    [Fact]
    public void ThePartsAreAtThePlacesOfTheControlFile()
    {
        Assert.Equal((150, 56), (Picker.Width, Picker.Height));
        Assert.Equal(new Rectangle(3, 9, 18, 18), Button(SocialStatus.Awake).Bounds);
        Assert.Equal(new Rectangle(129, 9, 18, 18), Button(SocialStatus.NeedHelp).Bounds);
        Assert.Equal(new Rectangle(6, 30, 137, 12), Picker.FindChild<UILabel>("status_name")!.Bounds);
        UiAssert.NamedTree(Picker);
        UiAssert.NoOverlap(Picker.Children.Select(child => (child.Name, child.Bounds)));
    }

    [Fact]
    public void EachNameFits()
        => Assert.All(UiComponentRepository.SocialStatusNames, name => Assert.True(TextRenderer.MeasureWidth(name) <= 137, name));

    [Fact]
    public void EachStatusHasABrigidIcon()
        => Assert.All(Enum.GetValues<SocialStatus>(), status => Assert.True(StatusIcon.HasArt(status), $"{status}"));

    [Fact]
    public void ItOpensOnThePlayersStatus()
    {
        Picker.Show(SocialStatus.Grouped);

        Assert.True(Picker.Visible);
        Assert.Equal(SocialStatus.Grouped, Enum.GetValues<SocialStatus>().Single(status => Button(status).IsSelected));
        Assert.Equal(UiComponentRepository.GetSocialStatusName(SocialStatus.Grouped), ShownName);
        Assert.Empty(Picks);
    }

    [Fact]
    public void TheNameFollowsThePointer()
    {
        Picker.Show(SocialStatus.Awake);

        Button(SocialStatus.NeedHelp).SetPointerOn(true);
        Assert.Equal(UiComponentRepository.GetSocialStatusName(SocialStatus.NeedHelp), ShownName);

        Button(SocialStatus.NeedHelp).SetPointerOn(false);
        Assert.Equal(UiComponentRepository.GetSocialStatusName(SocialStatus.Awake), ShownName);
    }

    [Fact]
    public void AClickPicksOnceAndCloses()
    {
        Picker.Show(SocialStatus.Awake);

        Button(SocialStatus.LoneHunter).OnClick(new ClickEvent { Button = MouseButton.Left });

        Assert.Equal([SocialStatus.LoneHunter], Picks);
        Assert.False(Picker.Visible);
    }

    [Fact]
    public void EscapeClosesWithNoPick()
    {
        Picker.Show(SocialStatus.Awake);
        var escape = new KeyDownEvent { Key = Keys.Escape };

        Picker.OnKeyDown(escape);

        Assert.True(escape.Handled);
        Assert.False(Picker.Visible);
        Assert.Empty(Picks);
    }
}
