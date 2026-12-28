#region
using Brigid.Controls.Components;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>Which way a <see cref="TabStrip" /> stacks its tabs.</summary>
public enum TabOrientation
{
    /// <summary>Left-to-right along the top of the content area.</summary>
    Horizontal,

    /// <summary>Top-to-bottom down a column beside the content area.</summary>
    Vertical
}

/// <summary>
///     A row or column of <see cref="SelectableTab" />s with exactly one selected. Replaces the tab array +
///     <c>SelectTab</c> loop each modal had hand-rolled.
///     <para>
///         <b>Clicked and selected are deliberately separate.</b> <see cref="TabClicked" /> fires on every click;
///         the selection only moves when someone calls <see cref="SetSelected" />. A modal whose tabs switch
///         locally calls it straight from the handler; one whose content the server owns (the boards modal, where
///         a tab click is a request) leaves the selection alone until the reply lands.
///     </para>
/// </summary>
public sealed class TabStrip : UIPanel
{
    private readonly SelectableTab[] Tabs;

    /// <summary>Raised on every tab click with the tab's index — including a click on the selected tab.</summary>
    public event Action<int>? TabClicked;

    /// <summary>The selected tab index, or -1 when none is.</summary>
    public int SelectedIndex { get; private set; } = -1;

    /// <param name="titles">Tab labels, in order. Also fixes the tab count.</param>
    /// <param name="tabWidth">Width of one tab.</param>
    /// <param name="tier">Height of one tab, and the size of its label.</param>
    /// <param name="gap">Space between adjacent tabs.</param>
    /// <param name="orientation">Whether tabs run across or down.</param>
    public TabStrip(
        IReadOnlyList<string> titles,
        int tabWidth,
        ButtonTier tier,
        int gap = 4,
        TabOrientation orientation = TabOrientation.Horizontal)
        : this(
            [.. titles.Select((title, i) => new SelectableTab(title, tabWidth, tier) { Name = NameOf(i) })],
            tabWidth,
            tier.Height,
            gap,
            orientation) { }

    /// <summary>
    ///     A strip with a tab height that is not a tier, for the Options modal, whose tab column still has the retail layout. A
    ///     new strip takes a <see cref="ButtonTier" />.
    /// </summary>
    internal static TabStrip WithFreeHeight(
        IReadOnlyList<string> titles,
        int tabWidth,
        int tabHeight,
        int gap,
        TabOrientation orientation)
        => new(
            [.. titles.Select((title, i) => SelectableTab.WithFreeHeight(NameOf(i), title, tabWidth, tabHeight))],
            tabWidth,
            tabHeight,
            gap,
            orientation);

    private TabStrip(SelectableTab[] tabs, int tabWidth, int tabHeight, int gap, TabOrientation orientation)
    {
        Tabs = tabs;
        var stride = (orientation == TabOrientation.Horizontal ? tabWidth : tabHeight) + gap;

        for (var i = 0; i < tabs.Length; i++)
        {
            var index = i;
            var tab = tabs[i];

            tab.X = orientation == TabOrientation.Horizontal ? i * stride : 0;
            tab.Y = orientation == TabOrientation.Horizontal ? 0 : i * stride;
            tab.Clicked += () => TabClicked?.Invoke(index);
            AddChild(tab);
        }

        //the strip sizes to its tabs, so a host positions it as one control.
        var span = tabs.Length > 0 ? tabs.Length * stride - gap : 0;
        Width = orientation == TabOrientation.Horizontal ? span : tabWidth;
        Height = orientation == TabOrientation.Horizontal ? tabHeight : span;
    }

    private static string NameOf(int index) => $"tab_{index}";

    /// <summary>Enables or greys out the tab at <paramref name="index" />; a disabled tab takes no click.</summary>
    public void SetTabEnabled(int index, bool enabled)
    {
        if ((index >= 0) && (index < Tabs.Length))
            Tabs[index].SetEnabled(enabled);
    }

    /// <summary>True when the tab at <paramref name="index" /> is enabled.</summary>
    public bool IsTabEnabled(int index) => (index >= 0) && (index < Tabs.Length) && Tabs[index].Enabled;

    /// <summary>Moves the selection. Pass -1 to clear it. Out-of-range indices clear it too.</summary>
    public void SetSelected(int index)
    {
        SelectedIndex = (index >= 0) && (index < Tabs.Length) ? index : -1;

        for (var i = 0; i < Tabs.Length; i++)
            Tabs[i].IsSelected = i == SelectedIndex;
    }

}
