#region
using System.Reflection;
using System.Runtime.CompilerServices;
using Brigid.Controls.Components;
using Brigid.Controls.World.Hud;
using Brigid.Controls.World.Hud.Main;
using Brigid.Data.AssetPacks;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using DALib.Networking.Packets.Server;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SkiaSharp;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-148: the player plate. It shows the name, the level and the class, and the head of the aisling, which is a
///     square at the head of the bare body, cut from the composite; a left click raises its click.
/// </summary>
[Collection("FontEngine")]
public class HudPlayerPlateTests : IDisposable
{
    public HudPlayerPlateTests() => FontEngine.Initialize(0);

    private readonly List<UIElement> Owned = [];

    public void Dispose()
    {
        foreach (var element in Owned)
            element.Dispose();
    }

    private MainHudControl NewHud(PlayerAttributes attrs)
    {
        var hud = new MainHudControl(attributes: attrs, chat: new Chat());
        Owned.Add(hud);

        return hud;
    }

    //the alpha of an image of width by height with the pixels of each rect not clear
    private static byte[] Figure(int width, int height, params Rectangle[] ink)
    {
        var alpha = new byte[width * height];

        foreach (var rect in ink)
            for (var y = rect.Top; y < rect.Bottom; y++)
                for (var x = rect.Left; x < rect.Right; x++)
                    alpha[y * width + x] = 255;

        return alpha;
    }

    [Fact]
    public void TheHeadIsASquareAtTheTopOfTheFigureCentredOnIt()
    {
        //a head of 10 px at x 20 to 30, from y 8, on a body that is wider under it
        var pixels = Figure(56, 80, new Rectangle(20, 8, 10, 12), new Rectangle(10, 20, 30, 50));

        Assert.Equal(new Rectangle(25 - 8, 8, 17, 17), AislingRenderer.HeadCrop(pixels, 56, 80, 17));
    }

    //a weapon low at the side of the figure does not move the square from the head
    [Fact]
    public void OnlyTheRowsOfTheSquareCentreIt()
    {
        var pixels = Figure(80, 80, new Rectangle(20, 8, 10, 12), new Rectangle(60, 40, 15, 20));

        Assert.Equal(25 - 8, AislingRenderer.HeadCrop(pixels, 80, 80, 17)!.Value.X);
    }

    //the faint top edge of a hair or a hat is part of the figure
    [Fact]
    public void AFaintPixelIsPartOfTheFigure()
    {
        var alpha = Figure(56, 80, new Rectangle(20, 8, 10, 12));
        alpha[5 * 56 + 24] = 40;

        Assert.Equal(5, AislingRenderer.HeadCrop(alpha, 56, 80, 17)!.Value.Y);
    }

    //an image of the canvas of the figures with ink in each rect
    private static SKImage Drawn(params Rectangle[] ink)
    {
        using var bitmap = new SKBitmap(56, 80);
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint { Color = SKColors.Red };
        canvas.Clear(SKColors.Transparent);

        foreach (var rect in ink)
            canvas.DrawRect(rect.X, rect.Y, rect.Width, rect.Height, paint);

        canvas.Flush();

        return SKImage.FromBitmap(bitmap);
    }

    private static readonly Rectangle Head = new(20, 24, 10, 12);
    private static readonly Rectangle Torso = new(10, 36, 30, 40);

    //BRIG-230: the square starts 3 px above the head of the bare body, whatever is on the head
    public static TheoryData<string, Rectangle[]> Figures => new()
    {
        { "bare", [] },
        { "haired", [new Rectangle(18, 22, 14, 10)] },
        { "tall hat", [new Rectangle(12, 2, 28, 24)] },
        { "hat to one side", [new Rectangle(30, 4, 20, 24)] }
    };

    [Theory]
    [MemberData(nameof(Figures))]
    public void WhatIsOnTheHeadDoesNotMoveTheSquare(string name, Rectangle[] worn)
    {
        using var body = Drawn(Head, Torso);
        using var figure = Drawn([Head, Torso, .. worn]);

        Assert.True(AislingRenderer.HeadPlace(body, figure, 17) == new Rectangle(25 - 8, 21, 17, 17), name);
    }

    //with no pixel in the bare body, the square comes from the figure
    [Fact]
    public void WithNoBareBodyTheSquareIsAtTheTopOfTheFigure()
    {
        using var clear = Drawn();
        using var figure = Drawn(new Rectangle(22, 19, 6, 5), Head);

        Assert.Equal(19, AislingRenderer.HeadPlace(clear, figure, 17)!.Value.Y);
        Assert.Equal(19, AislingRenderer.HeadPlace(null, figure, 17)!.Value.Y);
        Assert.Null(AislingRenderer.HeadPlace(clear, clear, 17));
    }

    [Fact]
    public void TheBareBodyHasTheBodyOfTheFigureAndNothingOnIt()
    {
        var worn = new AislingAppearance
        {
            Gender = Gender.Female,
            BodySpriteId = 2,
            BodyColor = 3,
            HeadSprite = 4,
            FaceSprite = 5,
            Accessory1Sprite = 6,
            ArmorSprite1 = 7,
            ArmorSprite2 = 7,
            OvercoatSprite = 8
        };

        Assert.Equal(new AislingAppearance { Gender = Gender.Female, BodySpriteId = 2, BodyColor = 3 }, AislingRenderer.BareAppearance(in worn));
    }

    [Fact]
    public void AnEmptyImageHasNoHead() => Assert.Null(AislingRenderer.HeadCrop(new byte[56 * 80], 56, 80, 17));

    //a figure at the edge of the image gives a square past the edge; its part outside is clear
    [Fact]
    public void TheSquareCanGoPastTheEdgeOfTheImage()
    {
        var pixels = Figure(20, 30, new Rectangle(0, 0, 4, 10));

        Assert.Equal(new Rectangle(2 - 8, 0, 17, 17), AislingRenderer.HeadCrop(pixels, 20, 30, 17));
    }

    //the cut keeps the pixels of the square, and the part of it past the edge of the figure is clear
    [Fact]
    public void TheCutKeepsTheHeadAndIsClearPastTheEdge()
    {
        using var bitmap = new SKBitmap(20, 30);

        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);

            using var paint = new SKPaint { Color = SKColors.Red };
            canvas.DrawRect(0, 0, 4, 10, paint);
        }

        using var figure = SKImage.FromBitmap(bitmap);
        using var head = AislingRenderer.Cut(figure, new Rectangle(2 - 8, 0, 17, 17));
        using var cut = SKBitmap.FromImage(head);

        //the square starts at x -6: the head is at x 6 to 9 of the cut, and the cut is clear left of it and under it
        Assert.Equal((17, 17), (cut.Width, cut.Height));
        Assert.Equal(SKColors.Red, cut.GetPixel(6, 0));
        Assert.Equal(SKColors.Red, cut.GetPixel(9, 9));
        Assert.Equal(0, cut.GetPixel(5, 0).Alpha);
        Assert.Equal(0, cut.GetPixel(6, 10).Alpha);
        Assert.Equal(0, cut.GetPixel(10, 0).Alpha);
    }

    [Theory]
    [InlineData((byte)41, "", "(41)")]
    [InlineData((byte)41, "Priest", "(41) - Priest")]
    public void TheSecondLineIsTheLevelAndTheClass(byte level, string className, string expected)
        => Assert.Equal(expected, HudPlayerPlate.DetailOf(level, className));

    [Fact]
    public void ThePlateShowsTheNameTheLevelAndTheClass()
    {
        var attrs = new PlayerAttributes();
        var hud = NewHud(attrs);

        hud.SetPlayerName("Angelique");
        attrs.Update(new AttributesPacket { Primary = new PrimaryAttributes { Level = 41 } });

        Assert.Equal("Angelique", hud.Plate.PlayerName);
        Assert.Equal("(41)", hud.Plate.Detail);

        hud.SetPlayerClass(" Priest ");
        Assert.Equal("(41) - Priest", hud.Plate.Detail);

        attrs.Update(new AttributesPacket { Primary = new PrimaryAttributes { Level = 42 } });
        Assert.Equal("(42) - Priest", hud.Plate.Detail);
    }

    //the name is in the title colour, and the second line in the text colour
    [Fact]
    public void TheNameIsInTheTitleColour()
    {
        var plate = NewHud(new PlayerAttributes()).Plate;
        var name = plate.FindChild<UILabel>("name")!;
        var detail = plate.FindChild<UILabel>("detail")!;

        name.ApplyForegroundRole();
        detail.ApplyForegroundRole();

        Assert.Equal(DialogPalette.ForRole(ThemeRoles.TextTitle), name.DrawnForegroundColor);
        Assert.Equal(DialogPalette.ForRole(ThemeRoles.Text), detail.DrawnForegroundColor);
    }

    //with the thick border of a theme the second line is tiny, so both lines stay clear of the border. The flat look, and
    //a theme with a thin border, have two lines of the normal size. The plate follows a change of theme
    [Fact]
    public void TheSecondLineIsTinyOnlyInAThickBorder()
    {
        var plate = NewHud(new PlayerAttributes()).Plate;
        var name = plate.FindChild<UILabel>("name")!;
        var detail = plate.FindChild<UILabel>("detail")!;
        AssertLines(TextSize.Normal, 0);

        using var thick = PlateTheme(12);
        using var thin = PlateTheme(4);

        try
        {
            AssetPackRegistry.SetUiThemeForTests(thick);
            plate.PlaceLines();
            AssertLines(TextSize.Tiny, 1);

            AssetPackRegistry.SetUiThemeForTests(thin);
            plate.PlaceLines();
            AssertLines(TextSize.Normal, 0);
        } finally
        {
            AssetPackRegistry.SetUiThemeForTests(null);
        }

        void AssertLines(TextSize size, int clear)
        {
            Assert.Equal(size, detail.TextSize);
            Assert.Equal(TextSize.Normal, name.TextSize);
            Assert.True(name.Y >= clear);
            Assert.True(detail.Y + detail.Height <= plate.Height - clear);
        }
    }

    private static UiThemePack PlateTheme(int slice)
        => UiThemeTests.BuildPack(
            $$"""{ "density": 4, "parts": { "hud.box": { "file": "box.png", "slice": [{{slice}}, {{slice}}, {{slice}}, {{slice}}] } } }""",
            ("box.png", UiThemeTests.Png(64, 64)));

    [Fact]
    public void ThePlateHasItsPlaceAndTakesTheMouse()
    {
        var hud = NewHud(new PlayerAttributes());
        var plate = hud.Plate;

        Assert.Equal("player_plate", plate.Name);
        Assert.Equal(MainHudLayout.PlayerPlate, new Rectangle(plate.X, plate.Y, plate.Width, plate.Height));
        Assert.True(plate.IsHitTestVisible);
        Assert.Null(plate.HeadTexture);
    }

    //the server sends the appearance again at each map change, and the head draws no weapon
    [Fact]
    public void ThePlateRendersAHeadOnlyWhenTheHeadChanges()
    {
        var plate = NewHud(new PlayerAttributes()).Plate;
        var appearance = new AislingAppearance { Gender = Gender.Male, HeadSprite = 5, WeaponSprite = 1 };
        List<AislingAppearance> rendered = [];

        plate.ShowHead(in appearance, Render);
        plate.ShowHead(appearance with { WeaponSprite = 2, ShieldSprite = 3 }, Render);
        Assert.Equal([appearance with { WeaponSprite = 0 }], rendered);

        plate.ShowHead(appearance with { HeadSprite = 6 }, Render);
        Assert.Equal(2, rendered.Count);

        //another form, then the aisling again
        plate.ClearHead();
        Assert.Null(plate.HeadTexture);
        plate.ShowHead(appearance with { HeadSprite = 6 }, Render);
        Assert.Equal(3, rendered.Count);

        Texture2D Render(AislingAppearance head)
        {
            rendered.Add(head);

            return FakeTexture();
        }
    }

    [Fact]
    public void AHeadThatDidNotRenderIsTriedAgain()
    {
        var plate = NewHud(new PlayerAttributes()).Plate;
        var appearance = new AislingAppearance { Gender = Gender.Male };
        var renders = 0;

        for (var i = 0; i < 2; i++)
            plate.ShowHead(in appearance, _ =>
            {
                renders++;

                return null;
            });

        Assert.Equal(2, renders);
    }

    //a texture with no graphics device
    private static Texture2D FakeTexture()
    {
        var texture = (Texture2D)RuntimeHelpers.GetUninitializedObject(typeof(Texture2D));
        GC.SuppressFinalize(texture);

        return texture;
    }

    //the world screen opens the status book on PlateClicked
    [Fact]
    public void ALeftClickOnThePlateRaisesPlateClicked()
    {
        var hud = NewHud(new PlayerAttributes());
        var clicks = 0;
        hud.PlateClicked += () => clicks++;

        hud.Plate.OnClick(new ClickEvent { Button = MouseButton.Right });
        Assert.Equal(0, clicks);

        hud.Plate.OnClick(new ClickEvent { Button = MouseButton.Left });
        Assert.Equal(1, clicks);
    }
}
