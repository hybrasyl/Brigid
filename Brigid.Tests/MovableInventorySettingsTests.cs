#region
using Brigid.Systems;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>BRIG-186: the movable inventory window opens as the player left it, from <c>brigid.cfg</c>.</summary>
[Collection("SettingsFiles")]
public sealed class MovableInventorySettingsTests : IDisposable
{
    private readonly string Root = Path.Combine(Path.GetTempPath(), "brigid-inventory-cfg-" + Guid.NewGuid().ToString("N"));
    private readonly bool SavedOpen = ClientSettings.MovableInventoryOpen;
    private readonly (int X, int Y)? SavedPlace = ClientSettings.MovableInventoryPlace;
    private readonly bool SavedVaultView = ClientSettings.VaultIconView;
    private readonly bool SavedInventoryView = ClientSettings.InventoryListView;
    private readonly bool SavedFramesFolded = ClientSettings.GroupFramesFolded;
    private readonly string? SavedButtonFont = ClientSettings.ButtonFont;

    public MovableInventorySettingsTests() => Directory.CreateDirectory(Root);

    public void Dispose()
    {
        ClientSettings.MovableInventoryOpen = SavedOpen;
        ClientSettings.MovableInventoryPlace = SavedPlace;
        ClientSettings.VaultIconView = SavedVaultView;
        ClientSettings.InventoryListView = SavedInventoryView;
        ClientSettings.GroupFramesFolded = SavedFramesFolded;
        ClientSettings.ButtonFont = SavedButtonFont;
        Directory.Delete(Root, true);
    }

    //BRIG-251: the font of the buttons comes back by its name, and the theme's font as no name
    [Theory]
    [InlineData("Laila Bold")]
    [InlineData(null)]
    public void TheButtonFontComesBackFromTheFile(string? font)
    {
        var path = Path.Combine(Root, "brigid.cfg");
        ClientSettings.ButtonFont = font;
        ClientSettings.Save(path);
        ClientSettings.ButtonFont = "Salsa";

        ClientSettings.Load(path);

        Assert.Equal(font, ClientSettings.ButtonFont);
    }

    //BRIG-198: the view of the Vault window comes back as the player left it
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheVaultViewComesBackFromTheFile(bool iconView)
    {
        var path = Path.Combine(Root, "brigid.cfg");
        ClientSettings.VaultIconView = iconView;
        ClientSettings.Save(path);
        ClientSettings.VaultIconView = !iconView;

        ClientSettings.Load(path);

        Assert.Equal(iconView, ClientSettings.VaultIconView);
    }

    //BRIG-220: the view of the inventory comes back as the player left it
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheInventoryViewComesBackFromTheFile(bool listView)
    {
        var path = Path.Combine(Root, "brigid.cfg");
        ClientSettings.InventoryListView = listView;
        ClientSettings.Save(path);
        ClientSettings.InventoryListView = !listView;

        ClientSettings.Load(path);

        Assert.Equal(listView, ClientSettings.InventoryListView);
    }

    //BRIG-200: the group unit frames come back folded or open, as the player left them
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheFoldOfTheGroupFramesComesBackFromTheFile(bool folded)
    {
        var path = Path.Combine(Root, "brigid.cfg");
        ClientSettings.GroupFramesFolded = folded;
        ClientSettings.Save(path);
        ClientSettings.GroupFramesFolded = !folded;

        ClientSettings.Load(path);

        Assert.Equal(folded, ClientSettings.GroupFramesFolded);
    }

    [Fact]
    public void TheOpenStateAndThePlaceComeBackFromTheFile()
    {
        var path = Path.Combine(Root, "brigid.cfg");
        ClientSettings.MovableInventoryOpen = true;
        ClientSettings.MovableInventoryPlace = (120, 64);
        ClientSettings.Save(path);
        ClientSettings.MovableInventoryOpen = false;
        ClientSettings.MovableInventoryPlace = null;

        ClientSettings.Load(path);

        Assert.True(ClientSettings.MovableInventoryOpen);
        Assert.Equal((120, 64), ClientSettings.MovableInventoryPlace);
    }

    [Fact]
    public void NoPlaceWritesNoPlaceLine()
    {
        var path = Path.Combine(Root, "brigid.cfg");
        ClientSettings.MovableInventoryPlace = null;

        ClientSettings.Save(path);

        Assert.DoesNotContain(File.ReadLines(path), line => line.StartsWith("MovableInventoryPlace", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("120,64", true, 120, 64)]
    [InlineData(" -5 , 7 ", true, -5, 7)]
    [InlineData("120", false, 0, 0)]
    [InlineData("a,b", false, 0, 0)]
    [InlineData("1,2,3", false, 0, 0)]
    [InlineData("", false, 0, 0)]
    public void APlaceIsTwoWholeNumbers(string value, bool parses, int x, int y)
    {
        Assert.Equal(parses, ClientSettings.TryParsePlace(value, out var place));

        if (parses)
            Assert.Equal((x, y), place);
    }

    //a bad place line keeps the place that was there and does not stop the read
    [Fact]
    public void ABadPlaceLineIsSkipped()
    {
        var path = Path.Combine(Root, "brigid.cfg");
        File.WriteAllLines(path, ["MovableInventoryPlace: here", "MovableInventoryOpen: 1"]);
        ClientSettings.MovableInventoryPlace = (5, 6);
        ClientSettings.MovableInventoryOpen = false;

        ClientSettings.Load(path);

        Assert.Equal((5, 6), ClientSettings.MovableInventoryPlace);
        Assert.True(ClientSettings.MovableInventoryOpen);
    }
}
