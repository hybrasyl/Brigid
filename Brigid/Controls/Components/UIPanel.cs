#region
using Chaos.Extensions.Common;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.Components;

public class UIPanel : UIElement
{
    internal bool ChildOrderDirty;

    public Texture2D? Background { get; set; }

    /// <summary>
    ///     Draws over each visible child just after the child draws, or null. The debug overlay sets it while it is on, so
    ///     that its boxes and names keep the z-order of the controls, and this namespace does not depend on the overlay.
    /// </summary>
    internal static Action<SpriteBatch, UIElement>? DrawOverChild { get; set; }

    /// <summary>
    ///     Marks a panel that must have the input while it is visible: nothing behind it takes a click or a key. The flag
    ///     has an effect only while the panel is on the control stack. The topmost visible modal there is
    ///     <see cref="InputDispatcher.TopModal" />. Keys go to the top of the stack after the explicit focus, for example the
    ///     chat input. A mouse event outside the modal is consumed only where a screen sets
    ///     <see cref="InputDispatcher.EnforceModals" />; the lobby does, the world does not.
    /// </summary>
    public bool IsModal { get; set; }

    /// <summary>
    ///     True for a popup that a press outside it closes, as a context menu or a details popup does. While it is visible on
    ///     the control stack, the dispatcher closes it before a press outside it: a left press closes the top such popup and
    ///     goes no further; a right press closes each one and goes on, so it still walks to the tile, as on retail. A press in
    ///     such a popup closes none under it.
    /// </summary>
    public bool DismissesOnPressOutside { get; set; }

    /// <summary>Closes the panel for a press outside it; by default it hides.</summary>
    protected internal virtual void DismissForPressOutside() => Visible = false;

    /// <summary>
    ///     The elements in this panel that draw over its other children, in draw order. The hit test tries them before the
    ///     children, the last first, so a click goes to what the player sees. By default there are none.
    /// </summary>
    protected internal virtual IReadOnlyList<UIElement> HitTestFirst => [];

    /// <summary>
    ///     When true, this panel participates in the InputDispatcher control stack. PrefabPanel.Show/Hide
    ///     automatically push/remove the panel. Non-PrefabPanel subclasses must push/remove manually.
    /// </summary>
    public bool UsesControlStack { get; set; }

    public List<UIElement> Children { get; } = [];

    public UIPanel()
        => VisibilityChanged += visible =>
        {
            if (!visible)
                ResetInteractionState();
        };

    public void AddChild(UIElement child)
    {
        child.Parent = this;
        Children.Add(child);
        ChildOrderDirty = true;
    }

    public override void Dispose()
    {
        Background?.Dispose();
        Background = null;

        foreach (var child in Children)
            child.Dispose();

        Children.Clear();

        base.Dispose();
    }

    public override void Draw(SpriteBatch spriteBatch)
    {
        if (!Visible)
            return;

        UpdateClipRect();

        if ((ClipRect.Width <= 0) || (ClipRect.Height <= 0))
            return;

        EnsureChildOrder();

        DrawChrome(spriteBatch, new Rectangle(ScreenX, ScreenY, Width, Height));

        foreach (var child in Children)
            if (child.Visible)
            {
                child.Draw(spriteBatch);
                DrawOverChild?.Invoke(spriteBatch, child);
            }
    }

    /// <summary>
    ///     Draws the flat look of the panel: the background fill and the 1px border. A themed control that has no part for
    ///     its role, and must not fall back to its base's part, calls it. A <c>FramePanel</c> that only draws another part
    ///     overrides <c>FrameRole</c> instead; that override also sets the frame border, and so the themed layout, which
    ///     the wooden sign must not change.
    /// </summary>
    protected void DrawFlatChrome(SpriteBatch spriteBatch, Rectangle bounds)
    {
        if (DrawnBackgroundColor is { } fill)
            DrawRectClipped(spriteBatch, bounds, fill);

        if (DrawnBorderColor is { } border)
            DrawBorderClipped(spriteBatch, bounds, border);
    }

    /// <summary>
    ///     Draws the panel itself, under its children: the background fill, the 1px border and the
    ///     <see cref="Background" /> texture. A control that draws theme art overrides this and calls the base only when
    ///     the theme has no part for it.
    /// </summary>
    protected virtual void DrawChrome(SpriteBatch spriteBatch, Rectangle bounds)
    {
        DrawFlatChrome(spriteBatch, bounds);

        if (Background is not null)
            DrawTexture(spriteBatch, Background, new Vector2(ScreenX, ScreenY), Color.White);
    }

    internal void EnsureChildOrder()
    {
        if (!ChildOrderDirty)
            return;

        StableSortByZIndex(Children);
        ChildOrderDirty = false;
    }

    public T? FindChild<T>(string name) where T: UIElement
    {
        foreach (var child in Children)
        {
            if (child is T typed && (typed.Name == name))
                return typed;

            if (child is UIPanel panel)
            {
                var found = panel.FindChild<T>(name);

                if (found is not null)
                    return found;
            }
        }

        return null;
    }

    /// <summary>Removes <paramref name="child" /> from this panel and disposes it. A child of another panel is not changed.</summary>
    public void RemoveChild(UIElement child)
    {
        if (Children.Remove(child))
            child.Dispose();
    }

    public void RemoveChild(string name)
    {
        for (var i = Children.Count - 1; i >= 0; i--)
            if (Children[i]
                .Name
                .EqualsI(name))
            {
                var child = Children[i];
                Children.RemoveAt(i);
                child.Dispose();
            }
    }

    public override void ResetInteractionState()
    {
        foreach (var child in Children)
            child.ResetInteractionState();
    }

    /// <summary>
    ///     Stable in-place insertion sort by ZIndex. O(n) when already sorted (common case), stable (preserves add-order for
    ///     equal ZIndex), zero allocations.
    /// </summary>
    private static void StableSortByZIndex(List<UIElement> list)
    {
        for (var i = 1; i < list.Count; i++)
        {
            var item = list[i];
            var key = item.ZIndex;
            var j = i - 1;

            while ((j >= 0) && (list[j].ZIndex > key))
            {
                list[j + 1] = list[j];
                j--;
            }

            list[j + 1] = item;
        }
    }

    //panels absorb their own click events by default so popups/dialogs don't leak clicks past their
    //visual bounds to whatever is rendered behind. opt out by overriding without calling base — the
    //Root panel does this so its OnClick can run world-level handlers. drag/move/scroll still bubble
    //normally since terminal handlers like OnRootDragDrop depend on reaching root unhandled.
    public override void OnClick(ClickEvent e) => e.Handled = true;

    public override void OnMouseDown(MouseDownEvent e) => e.Handled = true;

    public override void OnMouseUp(MouseUpEvent e) => e.Handled = true;

    public override void OnDoubleClick(DoubleClickEvent e) => e.Handled = true;

    public override void OnKeyDown(KeyDownEvent e)
    {
        if ((e.Key != Keys.Tab) || e.IsHeldFromElsewhere)
            return;

        //collect all visible istabstop textboxes, sorted by y then x
        List<UITextBox>? tabStops = null;

        foreach (var child in Children)
            if (child is UITextBox { Visible: true, Enabled: true, IsTabStop: true } textBox)
                (tabStops ??= []).Add(textBox);
            else if (child is UIPanel childPanel)
                CollectTabStops(childPanel, ref tabStops);

        if (tabStops is null || (tabStops.Count < 2))
            return;

        tabStops.Sort((a, b) =>
        {
            var cmp = a.ScreenY.CompareTo(b.ScreenY);

            return cmp != 0 ? cmp : a.ScreenX.CompareTo(b.ScreenX);
        });

        //find current and advance
        var currentIndex = -1;

        for (var i = 0; i < tabStops.Count; i++)
            if (tabStops[i].IsFocused)
            {
                currentIndex = i;

                break;
            }

        if (currentIndex < 0)
            return;

        var nextIndex = (currentIndex + (e.Shift ? tabStops.Count - 1 : 1)) % tabStops.Count;
        tabStops[currentIndex].IsFocused = false;
        tabStops[nextIndex].IsFocused = true;
        e.Handled = true;
    }

    private static void CollectTabStops(UIPanel panel, ref List<UITextBox>? tabStops)
    {
        if (!panel.Visible || !panel.Enabled)
            return;

        foreach (var child in panel.Children)
            if (child is UITextBox { Visible: true, Enabled: true, IsTabStop: true } textBox)
                (tabStops ??= []).Add(textBox);
            else if (child is UIPanel childPanel)
                CollectTabStops(childPanel, ref tabStops);
    }

    public override void Update(GameTime gameTime)
    {
        if (!Visible || !Enabled)
            return;

        EnsureChildOrder();

        var count = Children.Count;

        for (var i = 0; i < count; i++)
        {
            var child = Children[i];

            if (child is { Visible: true, Enabled: true })
                child.Update(gameTime);
        }
    }

}