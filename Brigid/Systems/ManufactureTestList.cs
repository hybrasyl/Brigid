#region
using Brigid.Networking;
using Brigid.ViewModel;
using DALib.Networking.Packets.Client;
using DALib.Networking.Packets.Server;
#endregion

namespace Brigid.Systems;

/// <summary>
///     A Manufacture list for a look at the window (BRIG-156): Ctrl+N with the F11 overlay on opens it, because no server
///     opens a list. It answers its own requests, so nothing goes to the server; a make goes to the debug log.
/// </summary>
internal static class ManufactureTestList
{
    //the two bytes that name this list; the slot is past every inventory
    private const byte KIND = byte.MaxValue;
    private const byte SLOT = byte.MaxValue;

    private static readonly ManufacturePagePacket[] Pages =
    [
        Page(0, 1, "Iron Ring", "A plain ring of hammered iron.", "Iron Ore (3)\nCoal (1)", takesItem: false),
        Page(
            1,
            2,
            "Set Ring",
            "A ring with a place for one stone. The stone that you add decides what the ring does, so choose it with care: a stone that is set does not come out again. A smith of the old school polishes the band for a day before the stone goes in.",
            "{=cIron Ore (3)\n{=bSilver Ore (2)\n{=cCoal (4)\n{=cPolish (1)\n{=bA stone of your own (1)\n{=cLeather Strap (1)",
            takesItem: true),
        Page(2, 3, "Ceremonial Ring of the Forgotten Hall", "", "Nothing", takesItem: false)
    ];

    public static void Open(Manufacture list)
    {
        if (list.Open(new OpenManufacturePacket { ManufactureType = KIND, Slot = SLOT, RecipeCount = (byte)Pages.Length }, static _ => false) is { } request)
            Answer(list, request);
    }

    /// <summary>True for a request of the test list.</summary>
    public static bool Answers(ManufacturePacket request) => request is { ManufactureType: KIND, Slot: SLOT };

    /// <summary>Gives the page that a server gives for <paramref name="request" />.</summary>
    public static void Answer(Manufacture list, ManufacturePacket request)
    {
        switch (request)
        {
            case RequestManufacturePagePacket page:
                list.ShowPage(Pages[page.PageIndex]);

                break;
            case MakeManufacturePacket make:
                NoticeDebugLog.Write($"[test] make '{make.RecipeName}' with the item of slot {make.AddSlotIndex}");
                list.ShowPage(Pages.Single(page => page.RecipeName == make.RecipeName));

                break;
        }
    }

    private static ManufacturePagePacket Page(byte index, ushort sprite, string name, string description, string ingredients, bool takesItem)
        => new()
        {
            ManufactureType = KIND,
            Slot = SLOT,
            PageIndex = index,
            Sprite = (ushort)(sprite | 0x8000),
            RecipeName = name,
            Description = description,
            Ingredients = ingredients,
            HasAddItem = takesItem
        };
}
