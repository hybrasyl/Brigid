#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.ViewModel;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Popups;

/// <summary>
///     The Manufacture window (BRIG-156 E4), at the places of the retail control file <c>lmanu</c>: one recipe of the
///     <see cref="Manufacture" /> list that the server opened, with its materials and the slot of the item that the player can
///     add. Each layout shows it. It opens and closes with the list. The world screen sends the requests. X, Cancel and
///     Escape close the list with no packet, as on retail. The player drags the item from the inventory, so the window lets
///     the keys that it does not use through.
/// </summary>
public sealed class ManufactureControl : TooltipModal
{
    private const int LEFT = 6;
    private const int TEXT_X = 71;
    private const int TEXT_WIDTH = 210;
    private const int TEXT_HEIGHT = 63;
    private const int TEXT_PADDING = 3;
    private const int TEXT_LINES = 5;
    private const int LABEL_HEIGHT = 14;
    private const int SLOT = 32;
    private const int SLOT_X = 21;
    private const int PAGE_Y = 100;
    private const int PAGE_BUTTON = 14;
    private const int ACTION_WIDTH = 82;

    private readonly Manufacture List;
    private readonly Func<ushort, DisplayColor, IconTexture?> ItemIcon;
    private readonly ManufactureSlot RecipeSlot;
    private readonly ManufactureSlot AddSlot;
    private readonly UILabel RecipeName;
    private readonly UILabel PageNumber;
    private readonly TextView Description = new();
    private readonly TextView Ingredients = new();
    private readonly TextButton Previous;
    private readonly TextButton Next;
    private readonly TextButton Make;
    private ManufactureRecipe? ShownRecipe;

    /// <param name="list">The list that the window shows.</param>
    /// <param name="itemIcon">Gives the icon of an item; null for the icons of the renderer.</param>
    public ManufactureControl(Manufacture list, Func<ushort, DisplayColor, IconTexture?>? itemIcon = null)
        : base("Manufacture", 288, 259)
    {
        Name = "manufacture";
        List = list;
        ItemIcon = itemIcon ?? HudItemSlotControl.ItemIcon;

        AddLabel("recipe_label", "Items you can make", 43);
        RecipeName = AddBox("recipe_name_box", 58, LABEL_HEIGHT).AddLabel("recipe_name", new Rectangle(TEXT_PADDING, 0, TEXT_WIDTH - 2 * TEXT_PADDING, LABEL_HEIGHT), HorizontalAlignment.Left);
        AddText(Description, "description", 77);
        AddLabel("ingredients_label", "Required materials", 148);
        AddText(Ingredients, "ingredients", 164);

        RecipeSlot = AddSlotAt("recipe", 59, takesItem: false, () => List.Recipe is { } recipe ? Line(recipe.Name) : []);
        AddSlot = AddSlotAt("add_item", 170, takesItem: true, AddItemLines);
        AddSlot.ItemDropped += slot => List.AddItem(slot);
        AddSlot.RemoveRequested += List.RemoveAddItem;

        Previous = AddButton("previous", "<", new Point(LEFT, PAGE_Y), PAGE_BUTTON, ButtonTier.Small, () => StepRequested?.Invoke(-1));
        Previous.TooltipLines = ButtonTooltip.Text("Previous recipe");
        Next = AddButton("next", ">", new Point(54, PAGE_Y), PAGE_BUTTON, ButtonTier.Small, () => StepRequested?.Invoke(1));
        Next.TooltipLines = ButtonTooltip.Text("Next recipe");

        PageNumber = ThemedText.Label("page", ThemeRoles.Text, HorizontalAlignment.Center);
        PageNumber.TextSize = TextSize.Small;
        PageNumber.SetBounds(new Rectangle(LEFT + PAGE_BUTTON, PAGE_Y, 54 - LEFT - PAGE_BUTTON, PAGE_BUTTON));
        AddChild(PageNumber);

        var actionY = Height - PADDING - BAR_BUTTON_H;
        AddButton("cancel", "Cancel", new Point(LEFT, actionY), ACTION_WIDTH, ButtonTier.Normal, CloseByPlayer);
        Make = AddButton("ok", "OK", new Point(Width - PADDING - ACTION_WIDTH, actionY), ACTION_WIDTH, ButtonTier.Normal, () => MakeRequested?.Invoke());

        List.Changed += OnListChanged;
    }

    protected override bool LetsKeysThrough => true;

    /// <summary>The player asks for the recipe this many places from the one that shows.</summary>
    public event Action<int>? StepRequested;

    /// <summary>The player asks to make the recipe that shows.</summary>
    public event Action? MakeRequested;

    public override void Dispose()
    {
        List.Changed -= OnListChanged;
        base.Dispose();
    }

    protected override void CloseByPlayer() => List.Close();

    public override void Update(GameTime gameTime)
    {
        if (Visible)
        {
            Description.Rewrap();
            Ingredients.Rewrap();
        }

        base.Update(gameTime);
    }

    //the wheel over the materials scrolls them, and over the rest of the window the description
    public override void OnMouseScroll(MouseScrollEvent e)
    {
        var text = Ingredients.Scroll.ContainsPoint(e.ScreenX, e.ScreenY) ? Ingredients : Description;
        text.Scroll.OnMouseScroll(e);
        e.Handled = true;
    }

    private void OnListChanged()
    {
        if (!List.IsOpen)
        {
            Hide();

            return;
        }

        ShowList();
        Show();
    }

    private void ShowList()
    {
        var recipe = List.Recipe;

        //an added item changes the list too, and must not scroll the texts back
        if (!ReferenceEquals(recipe, ShownRecipe))
        {
            ShownRecipe = recipe;
            RecipeName.Text = recipe?.Name ?? string.Empty;
            Description.Show(recipe?.Description ?? string.Empty, centered: false);
            Ingredients.Show(recipe?.Ingredients ?? string.Empty, centered: false);
            RecipeSlot.Show(recipe is null ? null : ItemIcon(recipe.Sprite, DisplayColor.Default));
        }

        PageNumber.Text = $"{(recipe is null ? 0 : recipe.Index + 1)}/{List.RecipeCount}";
        AddSlot.Visible = recipe is { TakesAddItem: true };
        AddSlot.Show(List.AddItemSlot == 0 ? null : ItemIcon(List.AddedItem.Sprite, List.AddedItem.Color));
        Previous.SetEnabled(List.HasPrevious);
        Next.SetEnabled(List.HasNext);
        Make.SetEnabled(List.CanMake);
    }

    private IReadOnlyList<TooltipLine> AddItemLines()
        => List.AddItemSlot == 0
            ? Line("Drop an item here to add it")
            : [TooltipLine.Themed(List.AddedItem.Name ?? string.Empty, ThemeRoles.Text), TooltipLine.Themed("Double-click to take it off", ThemeRoles.TextDisabled)];

    private static IReadOnlyList<TooltipLine> Line(string text) => [TooltipLine.Themed(text, ThemeRoles.Text)];

    private void AddLabel(string name, string text, int y)
    {
        var label = ThemedText.Label(name, ThemeRoles.TextTitle);
        label.Text = text;
        label.SetBounds(new Rectangle(TEXT_X, y, TEXT_WIDTH, LABEL_HEIGHT));
        AddChild(label);
    }

    private HudBox AddBox(string name, int y, int height)
    {
        var box = new HudBox(name, new Rectangle(TEXT_X, y, TEXT_WIDTH, height));
        AddChild(box);

        return box;
    }

    private void AddText(TextView text, string name, int y)
    {
        AddBox($"{name}_box", y, TEXT_HEIGHT).AddChild(text.Scroll);
        
        //whole lines, so the last one is not cut
        const int HEIGHT = TEXT_LINES * TextRenderer.CHAR_HEIGHT;
        text.Layout(new Rectangle(TEXT_PADDING, (TEXT_HEIGHT - HEIGHT) / 2 + 1, TEXT_WIDTH - 2 * TEXT_PADDING, HEIGHT));
    }

    private ManufactureSlot AddSlotAt(string name, int y, bool takesItem, Func<IReadOnlyList<TooltipLine>> tooltip)
    {
        var slot = new ManufactureSlot(name, takesItem) { TooltipLines = tooltip };
        slot.SetBounds(new Rectangle(SLOT_X, y, SLOT, SLOT));
        AddChild(slot);

        return slot;
    }

    private TextButton AddButton(string name, string text, Point place, int width, ButtonTier tier, Action clicked)
    {
        var button = new TextButton(text, width, tier)
        {
            Name = name,
            X = place.X,
            Y = place.Y
        };
        button.Clicked += () => clicked();
        AddChild(button);

        return button;
    }
}
