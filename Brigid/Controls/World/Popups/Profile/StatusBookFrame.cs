#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Definitions;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.World.Popups.Profile;

/// <summary>
///     The frame of the status book of the retail layouts (BRIG-156 E4): the frame, the title row and the X of a window of
///     New, and a column of tabs at the right. The player's own book (<see cref="StatusBookControl" />) and the book of
///     another player (<see cref="OtherProfileBook" />) add their pages. X and Escape close it; it lets the other keys
///     through. It is over the HUD, so it draws the tooltips of its parts itself.
/// </summary>
internal abstract class StatusBookFrame : FramePanel, ITooltipHost
{
    private readonly OverlayTooltip Tooltip = new();
    private readonly UILabel Title;
    private readonly TabStrip Strip;
    private readonly (StatusBookTab Tab, UIElement Page)[] Pages;

    protected StatusBookFrame(string name, string title, params (StatusBookTab Tab, string Title, UIElement Page)[] pages)
    {
        Name = name;
        UseTheme = true;
        Visible = false;
        UsesControlStack = true;
        SetBounds(StatusBookLayout.Window);

        Title = ThemedText.Label("title", ThemeRoles.TextTitle, HorizontalAlignment.Center);
        Title.Text = title;
        Title.SetBounds(StatusBookLayout.Title);
        AddChild(Title);

        GroupButton = TitleButton("group", "G", StatusBookLayout.Group);

        CloseButton = TitleButton("close", "X", StatusBookLayout.Close);
        CloseButton.TooltipLines = ButtonTooltip.Text("Close");
        CloseButton.Clicked += Close;

        Pages = [.. pages.Select(page => (page.Tab, page.Page))];

        foreach (var (tab, page) in Pages)
        {
            page.Visible = false;
            page.SetBounds(tab is StatusBookTab.Legend or StatusBookTab.Album ? StatusBookLayout.PageWithNoHeader : StatusBookLayout.Page);
            AddChild(page);
        }

        Strip = new TabStrip(
            [.. pages.Select(page => page.Title)],
            StatusBookLayout.TAB_WIDTH,
            StatusBookLayout.TAB_HEIGHT,
            StatusBookLayout.TAB_GAP,
            TabOrientation.Vertical)
        {
            Name = "tabs",
            X = StatusBookLayout.Tabs.X,
            Y = StatusBookLayout.Tabs.Y
        };

        Strip.TabClicked += index => SwitchTab(Pages[index].Tab);
        AddChild(Strip);
        SwitchTab(Pages[0].Tab);
    }

    /// <summary>The book closed: X, Escape, or a close by the world screen. A hidden book does not raise it.</summary>
    public event Action? Closed;

    public StatusBookTab ActiveTab { get; private set; }

    internal TextButton CloseButton { get; }

    /// <summary>The group button at the left end of the title row; each book gives it its action.</summary>
    internal TextButton GroupButton { get; }

    internal string TitleShown => Title.Text;

    /// <summary>The lines of the tooltip that shows, or none. Internal for the tests.</summary>
    internal IReadOnlyList<TooltipLine> TooltipLinesShown => Tooltip.LinesShown;

    protected void SetTitle(string title) => Title.Text = title;

    /// <summary>Shows the page of <paramref name="tab" />; a tab that the book does not have changes nothing.</summary>
    public void SwitchTab(StatusBookTab tab)
    {
        var index = Array.FindIndex(Pages, page => page.Tab == tab);

        if (index < 0)
            return;

        ActiveTab = tab;
        Strip.SetSelected(index);

        for (var i = 0; i < Pages.Length; i++)
            Pages[i].Page.Visible = i == index;
    }

    public virtual void Show()
    {
        InputDispatcher.Instance?.PushControl(this);
        Visible = true;
    }

    public void Close()
    {
        if (!Visible)
            return;

        InputDispatcher.Instance?.RemoveControl(this);
        Visible = false;
        Tooltip.Clear();
        OnClosed();
        Closed?.Invoke();
    }

    /// <summary>Runs at a close, before <see cref="Closed" />.</summary>
    protected virtual void OnClosed() { }

    public void ShowTooltip(UIElement anchor, Func<IReadOnlyList<TooltipLine>> lines) => Tooltip.Show(anchor, lines);

    public void HideTooltip(UIElement anchor) => Tooltip.Hide(anchor);

    public override void OnKeyDown(KeyDownEvent e)
    {
        if (e.Key != Keys.Escape)
            return;

        Close();
        e.Handled = true;
    }

    //a wheel turn that no list uses must not scroll the chat lines under the book
    public override void OnMouseScroll(MouseScrollEvent e)
    {
        base.OnMouseScroll(e);
        e.Handled = true;
    }

    public override void Draw(SpriteBatch spriteBatch)
    {
        if (!Visible)
            return;

        base.Draw(spriteBatch);
        Tooltip.Draw(spriteBatch);
    }

    public override void Dispose()
    {
        Tooltip.Dispose();
        base.Dispose();
    }

    private TextButton TitleButton(string name, string text, Rectangle bounds)
    {
        var button = new TextButton(text, bounds.Width, bounds.Height)
        {
            Name = name,
            X = bounds.X,
            Y = bounds.Y
        };

        AddChild(button);

        return button;
    }
}
