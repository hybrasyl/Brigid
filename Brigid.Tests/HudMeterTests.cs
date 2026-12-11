#region
using System.Reflection;
using Brigid.Controls.Components;
using Brigid.Controls.World.Hud;
using Brigid.Controls.World.Hud.Main;
using Brigid.Rendering;
using Brigid.ViewModel;
using DALib.Networking.Packets.Server;
using Microsoft.Xna.Framework;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-148: the meters of the new HUD. A meter fills to the fraction of its value, clamped; the health and mana
///     meters take their values and their theme parts. The fill and its segments are the <c>ProgressBarControl</c> rules
///     (<see cref="ProgressBarControlTests" />).
/// </summary>
[Collection("FontEngine")]
public class HudMeterTests : IDisposable
{
    public HudMeterTests() => FontEngine.Initialize(0);

    private readonly List<UIElement> Owned = [];

    public void Dispose()
    {
        foreach (var element in Owned)
            element.Dispose();
    }

    private MainHudControl NewHud(PlayerAttributes attrs)
    {
        var classic = DispatchProxy.Create<IWorldHud, MainHudControlTests.RecordingHud>();
        var hud = new MainHudControl(classic, attributes: attrs, chat: new Chat());
        Owned.Add(hud);

        return hud;
    }

    [Theory]
    [InlineData(50u, 100u, 0.5f)]
    [InlineData(0u, 100u, 0f)]
    [InlineData(100u, 100u, 1f)]
    [InlineData(150u, 100u, 1f)]
    [InlineData(0u, 0u, 0f)]
    [InlineData(7u, 0u, 0f)]
    public void TheFractionIsTheValueOfTheMaximumClamped(uint current, uint max, float expected)
        => Assert.Equal(expected, HudMeter.FractionOf(current, max), 4);

    [Fact]
    public void TheHealthAndManaBarsTakeTheirThemeParts()
    {
        var hud = NewHud(new PlayerAttributes());

        Assert.Equal(ThemeRoles.HudHealthTrack, hud.HealthBar.TrackRole);
        Assert.Equal(ThemeRoles.HudHealthFill, hud.HealthBar.FillRole);
        Assert.Equal(ThemeRoles.HudManaTrack, hud.ManaBar.TrackRole);
        Assert.Equal(ThemeRoles.HudManaFill, hud.ManaBar.FillRole);
        Assert.Equal(DialogPalette.HealthFill, hud.HealthBar.FlatFill);
        Assert.Equal(DialogPalette.ManaFill, hud.ManaBar.FlatFill);

        //a meter keeps its own flat track and divider outline, not the look of the public progress bar
        Assert.Equal(DialogPalette.MeterTrack, hud.HealthBar.BackgroundColor);
        Assert.Equal(ThemeRoles.Divider, hud.HealthBar.BorderRole);
        Assert.Equal("HP", hud.HealthBar.Label);
        Assert.Equal("MP", hud.ManaBar.Label);
        Assert.Equal(MainHudLayout.HealthBar, new Rectangle(hud.HealthBar.X, hud.HealthBar.Y, hud.HealthBar.Width, hud.HealthBar.Height));
        Assert.Equal(MainHudLayout.ManaBar, new Rectangle(hud.ManaBar.X, hud.ManaBar.Y, hud.ManaBar.Width, hud.ManaBar.Height));
    }

    [Fact]
    public void TheBarsFollowTheVitalsOfEachPacket()
    {
        var attrs = new PlayerAttributes();
        var hud = NewHud(attrs);

        attrs.Update(new AttributesPacket { Primary = new PrimaryAttributes { MaxHp = 1500, MaxMp = 900 } });
        attrs.Update(new AttributesPacket { Current = new CurrentAttributes { Hp = 1240, Mp = 610 } });

        Assert.Equal("1,240 / 1,500", hud.HealthBar.Value);
        Assert.Equal("610 / 900", hud.ManaBar.Value);
        Assert.Equal(1240f / 1500, hud.HealthBar.Fraction, 4);
        Assert.Equal(610f / 900, hud.ManaBar.Fraction, 4);

        attrs.Update(new AttributesPacket { Current = new CurrentAttributes { Hp = 0, Mp = 900 } });

        Assert.Equal("0 / 1,500", hud.HealthBar.Value);
        Assert.Equal(0f, hud.HealthBar.Fraction);
        Assert.Equal(1f, hud.ManaBar.Fraction);
    }

    //the attributes can arrive before the world screen makes its HUDs
    [Fact]
    public void AHudMadeAfterThePacketShowsItsVitals()
    {
        var attrs = new PlayerAttributes();
        attrs.Update(new AttributesPacket
        {
            Primary = new PrimaryAttributes { MaxHp = 200, MaxMp = 100 },
            Current = new CurrentAttributes { Hp = 50, Mp = 100 }
        });

        var hud = NewHud(attrs);

        Assert.Equal("50 / 200", hud.HealthBar.Value);
        Assert.Equal(0.25f, hud.HealthBar.Fraction, 4);
    }

    [Fact]
    public void TheBarsDoNotTakeTheMouse()
    {
        var hud = NewHud(new PlayerAttributes());

        Assert.False(hud.HealthBar.IsHitTestVisible);
        Assert.False(hud.ManaBar.IsHitTestVisible);
    }
}
