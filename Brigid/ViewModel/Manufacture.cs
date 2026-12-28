#region
using DALib.Networking.Packets.Client;
using DALib.Networking.Packets.Server;
#endregion

namespace Brigid.ViewModel;

/// <summary>A recipe of the Manufacture list, as its page (server <c>0x50</c>) gives it.</summary>
/// <param name="Index">The place in the list, from 0.</param>
/// <param name="Sprite">The item sprite with its wire flag, as in an inventory packet.</param>
/// <param name="TakesAddItem">True when the player can add an item of the inventory to the make.</param>
public sealed record ManufactureRecipe(byte Index, ushort Sprite, string Name, string Description, string Ingredients, bool TakesAddItem);

/// <summary>
///     The Manufacture list that the server opened (BRIG-237): the recipe that shows and the item that the player adds to it.
///     The server gives one recipe at a time, and it reads each request by the two bytes that opened the list, so each request
///     echoes them. The methods that ask for something return the packet to send, or null when nothing goes. The rules are the
///     retail client's; it closes the list with no packet.
/// </summary>
public sealed class Manufacture
{
    private readonly Inventory Items;
    private byte Kind;
    private byte SourceSlot;
    private int? MapId;
    private Inventory.InventorySlotData SourceItem;

    //a step waits for its page, so the recipe that shows is not the one that the player asked for
    private bool AwaitsStep;

    /// <param name="items">The inventory that holds the item that opened the list, and the item that the player adds.</param>
    public Manufacture(Inventory items)
    {
        Items = items;
        Items.SlotChanged += OnSlotChanged;
    }

    public bool IsOpen { get; private set; }

    public int RecipeCount { get; private set; }

    /// <summary>The recipe that shows; null until the first page comes, and for an empty list.</summary>
    public ManufactureRecipe? Recipe { get; private set; }

    /// <summary>The inventory slot of the item that the player adds, from 1, or 0 for none.</summary>
    public byte AddItemSlot { get; private set; }

    /// <summary>The item that the player adds, as it was when they added it; empty for none.</summary>
    public Inventory.InventorySlotData AddedItem { get; private set; }

    /// <summary>True when a recipe shows and no step waits for its page.</summary>
    public bool CanMake => Recipe is not null && !AwaitsStep;

    public bool HasPrevious => Recipe is { Index: > 0 };

    public bool HasNext => Recipe is { } recipe && (recipe.Index + 1 < RecipeCount);

    /// <summary>The list opened or closed, or another recipe or another add item shows.</summary>
    public event Action? Changed;

    /// <summary>
    ///     Opens a list in the place of the last one, and returns the request for its first recipe. An empty list opens with
    ///     no request. A list whose source item is not in the inventory does not open, and neither does one whose source item
    ///     moves now (<paramref name="isHeld" />), because the item leaves the slot that the list names.
    /// </summary>
    public ManufacturePacket? Open(OpenManufacturePacket packet, Func<byte, bool> isHeld)
    {
        Close();

        var source = Items.GetSlot(packet.Slot);

        if (IsInventorySlot(packet.Slot) && (!source.IsOccupied || isHeld(packet.Slot)))
            return null;

        Kind = packet.ManufactureType;
        SourceSlot = packet.Slot;
        SourceItem = source;
        RecipeCount = packet.RecipeCount;
        IsOpen = true;
        Changed?.Invoke();

        return RecipeCount > 0 ? PageRequest(0) : null;
    }

    /// <summary>Shows the recipe of a page. A page of another list, past the end of the list, or with no open list changes nothing.</summary>
    public void ShowPage(ManufacturePagePacket page)
    {
        if (!IsOpen || (page.ManufactureType != Kind) || (page.Slot != SourceSlot) || (page.PageIndex >= RecipeCount))
            return;

        Recipe = new ManufactureRecipe(page.PageIndex, page.Sprite, page.RecipeName, page.Description, page.Ingredients, page.HasAddItem);
        AwaitsStep = false;
        ForgetAddItem();
        Changed?.Invoke();
    }

    /// <summary>
    ///     The request for the recipe <paramref name="delta" /> places from the one that shows, at most the first or the last
    ///     one; null when that is the recipe that shows, or while a move of the source item waits for the server
    ///     (<paramref name="isHeld" />). Hybrasyl answers a step of one place only.
    /// </summary>
    public ManufacturePacket? Step(int delta, Func<byte, bool> isHeld)
    {
        if (Recipe is not { } recipe || SourceMoves(isHeld))
            return null;

        var index = Math.Clamp(recipe.Index + delta, 0, RecipeCount - 1);

        if (index == recipe.Index)
            return null;

        AwaitsStep = true;
        Changed?.Invoke();

        return PageRequest((byte)index);
    }

    /// <summary>Adds the item in the inventory slot <paramref name="slot" /> to the make. False when the recipe takes none, or the slot is empty.</summary>
    public bool AddItem(byte slot)
    {
        if (Recipe is not { TakesAddItem: true } || !Items.GetSlot(slot).IsOccupied)
            return false;

        AddItemSlot = slot;
        AddedItem = Items.GetSlot(slot);
        Changed?.Invoke();

        return true;
    }

    /// <summary>Takes the added item off the make.</summary>
    public void RemoveAddItem()
    {
        if (AddItemSlot == 0)
            return;

        ForgetAddItem();
        Changed?.Invoke();
    }

    /// <summary>
    ///     The request to make the recipe that shows, with the added item. Null with no recipe, while a step waits
    ///     for its page, or while a move of the added item or the source item waits for the server
    ///     (<paramref name="isHeld" />): the slot could name another item there. The list stays open.
    /// </summary>
    public ManufacturePacket? Make(Func<byte, bool> isHeld)
    {
        if (AwaitsStep || Recipe is not { } recipe || SourceMoves(isHeld) || ((AddItemSlot != 0) && isHeld(AddItemSlot)))
            return null;

        return new MakeManufacturePacket
        {
            ManufactureType = Kind,
            Slot = SourceSlot,
            RecipeName = recipe.Name,
            AddSlotIndex = AddItemSlot
        };
    }

    /// <summary>The player is on the map <paramref name="mapId" />. A change of map closes the list; a refresh of the same map does not.</summary>
    public void EnterMap(int mapId)
    {
        if (MapId != mapId)
            Close();

        MapId = mapId;
    }

    public void Close()
    {
        if (!IsOpen)
            return;

        IsOpen = false;
        RecipeCount = 0;
        Recipe = null;
        ForgetAddItem();
        Changed?.Invoke();
    }

    //Hybrasyl opens a list that has no source item with a slot after the last one
    private static bool IsInventorySlot(byte slot) => slot is >= 1 and <= Inventory.MAX_SLOTS;

    private bool SourceMoves(Func<byte, bool> isHeld) => IsInventorySlot(SourceSlot) && isHeld(SourceSlot);

    //the list belongs to its source item, so it closes when that item goes, and an added item that is gone or replaced comes
    //off. A second item of the same name can have another colour or durability, so only the count of a stack can change. A
    //swap of two items updates each slot with no clear between, so both rules compare the item
    private void OnSlotChanged(byte slot)
    {
        if (!IsOpen)
            return;

        var item = Items.GetSlot(slot);

        if (slot == SourceSlot)
        {
            //a tool that wears is the same item
            if (IsSameItem(item with { CurrentDurability = SourceItem.CurrentDurability }, SourceItem) && (item.CurrentDurability <= SourceItem.CurrentDurability))
                SourceItem = item;
            else
                Close();
        } else if ((slot == AddItemSlot) && !IsSameItem(item, AddedItem))
            RemoveAddItem();
    }

    private static bool IsSameItem(in Inventory.InventorySlotData item, in Inventory.InventorySlotData other)
        => (item.Sprite, item.Color, item.Name, item.MaxDurability, item.CurrentDurability)
           == (other.Sprite, other.Color, other.Name, other.MaxDurability, other.CurrentDurability);

    private void ForgetAddItem()
    {
        AddItemSlot = 0;
        AddedItem = default;
    }

    private RequestManufacturePagePacket PageRequest(byte index)
        => new()
        {
            ManufactureType = Kind,
            Slot = SourceSlot,
            PageIndex = index
        };
}
