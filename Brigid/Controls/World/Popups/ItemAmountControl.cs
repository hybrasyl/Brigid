namespace Brigid.Controls.World.Popups;

/// <summary>
///     The item amount prompt (BRIG-122). Shown when the player puts a stackable item in an exchange: the server asks for a
///     quantity, and this prompt collects it. The world screen centres it on the exchange window. The amount goes in one
///     byte, so the largest amount is 255. A request for another item while the prompt shows starts it again, so that a
///     half-typed amount does not go to the other item.
/// </summary>
public sealed class ItemAmountControl : AmountPromptPanel
{
    private const int MAX_DIGITS = 3;

    /// <summary>The 1-based inventory slot of the stackable item in the exchange.</summary>
    public byte ItemSlot { get; private set; }

    public ItemAmountControl()
        : base("itemamount", "Give Items", "How many will you give?", MAX_DIGITS, byte.MaxValue) { }

    /// <summary>Shows the prompt for the item in <paramref name="slot" />.</summary>
    public void ShowForSlot(byte slot)
    {
        if (Visible && (slot != ItemSlot))
            Hide();

        ItemSlot = slot;
        Show();
    }
}
