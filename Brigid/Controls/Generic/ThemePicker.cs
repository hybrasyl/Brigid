#region
using Brigid.Controls.Components;
using Brigid.Data.AssetPacks;
using Brigid.Definitions;
using Brigid.Rendering;
using Brigid.Systems;
#endregion

namespace Brigid.Controls.Generic;

/// <summary>
///     A primitive, asset-free theme choice: a label and a drop-down of theme entries, in one row. The host owns the value:
///     it gives the entries and the stored value, and handles <see cref="ThemeChosen" />. A stored value that no entry has
///     selects the first entry.
///     <para>
///         The row is as tall as the drop-down: while the list is open, the row grows with it, so the list draws and
///         takes clicks below the row. Give the row a <see cref="UIElement.ZIndex" /> above the siblings that the open list
///         covers. The children are named <c>label</c>, <c>choice</c>, <c>install</c> and <c>remove</c>.
///     </para>
///     <para>
///         After the drop-down, + asks for a theme file and - asks to remove the chosen theme (BRIG-133). - is dimmed when
///         the player did not install the chosen theme. The host handles both through <see cref="ThemeInstallFlow" />.
///     </para>
/// </summary>
public sealed class ThemePicker : UIPanel
{
    /// <summary>The width of the label column, and the place of the drop-down.</summary>
    internal const int LABEL_W = 56;

    /// <summary>The width of the drop-down.</summary>
    internal const int CHOICE_W = 180;

    //the space before each of the two buttons
    private const int BUTTON_GAP = 4;

    private UiThemeChoices.Entry[] Entries;
    private readonly UILabel Label;

    /// <summary>Raised when the player chooses an entry, with its value.</summary>
    public event Action<string?>? ThemeChosen;

    /// <summary>Raised when the player clicks +, and no install is in work.</summary>
    public event Action? InstallRequested;

    /// <summary>Raised when the player clicks -, with the chosen theme, which the player installed.</summary>
    public event Action<UiThemeChoices.Entry>? RemoveRequested;

    internal TextButton InstallButton { get; }
    internal TextButton RemoveButton { get; }

    /// <summary>The drop-down. Internal for the tests.</summary>
    internal DropDown Choice { get; }

    /// <summary>
    ///     The most rows that the open list shows (<see cref="DropDown.MaxVisibleRows" />). The host sets it from the space
    ///     below the row, so that the list stays inside the host with any number of themes.
    /// </summary>
    public int MaxListRows
    {
        get => Choice.MaxVisibleRows;
        set => Choice.MaxVisibleRows = value;
    }

    /// <param name="width">Width of the row.</param>
    /// <param name="rowHeight">Height of the row, and of the drop-down box and its list rows.</param>
    /// <param name="entries">The entries, in order (<see cref="UiThemeChoices.EntriesFor" />). The first entry is the default.</param>
    /// <param name="stored">The stored value. A value that no entry has (case ignored) selects the first entry.</param>
    public ThemePicker(
        int width,
        int rowHeight,
        IReadOnlyList<UiThemeChoices.Entry> entries,
        string? stored)
    {
        Width = width;
        Height = rowHeight;
        Entries = [.. entries];

        Label = new UILabel
        {
            Name = "label",
            Text = "Theme",
            X = 0,
            Y = 0,
            Width = LABEL_W,
            Height = rowHeight,
            PaddingLeft = 0,
            PaddingTop = 0,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };

        Choice = new DropDown(Entries.Select(entry => entry.Label).ToArray(), CHOICE_W, rowHeight) { Name = "choice", X = LABEL_W, Y = 0 };
        Choice.SelectionChanged += OnSelectionChanged;
        //the list is clipped to this row and a click outside the row does not reach it, so the row grows with the list at
        //once: a row that grows in Update misses a click on the list in the frame that opened it
        Choice.OpenChanged += () => Height = Choice.Height;

        Label.SetForegroundRole(ThemeRoles.Text);

        InstallButton = new TextButton("+", ButtonTiers.NORMAL, ButtonTier.Normal)
        {
            Name = "install",
            X = LABEL_W + CHOICE_W + BUTTON_GAP,
            TooltipLines = ButtonTooltip.Text(() => InstallButton!.Dimmed ? "A theme install is in progress" : "Install a theme file")
        };

        InstallButton.Clicked += () =>
        {
            if (!InstallButton.Dimmed)
                InstallRequested?.Invoke();
        };

        RemoveButton = new TextButton("-", ButtonTiers.NORMAL, ButtonTier.Normal)
        {
            Name = "remove",
            X = InstallButton.X + InstallButton.Width + BUTTON_GAP,
            TooltipLines = ButtonTooltip.Text(() => RemoveButton!.Dimmed ? "Only a theme that you installed can be removed" : "Remove this theme")
        };

        RemoveButton.Clicked += () =>
        {
            if (!RemoveButton.Dimmed)
                RemoveRequested?.Invoke(Entries[Choice.SelectedIndex]);
        };

        AddChild(Label);
        AddChild(Choice);
        AddChild(InstallButton);
        AddChild(RemoveButton);
        ShowStored(stored);
    }

    /// <summary>Replaces the entries and shows the stored value, after an install or a remove. Raises no event.</summary>
    public void SetEntries(IReadOnlyList<UiThemeChoices.Entry> entries, string? stored)
    {
        Entries = [.. entries];
        Choice.SetItems(Entries.Select(entry => entry.Label).ToArray());
        ShowStored(stored);
    }

    /// <summary>Dims + while a theme file is in work.</summary>
    public void SetInstalling(bool installing)
    {
        if (InstallButton.Dimmed != installing)
            InstallButton.SetDimmed(installing);
    }

    private void RefreshRemove() => RemoveButton.SetDimmed(!AssetPackRegistry.IsPlayerTheme(Entries[Choice.SelectedIndex].Value));

    /// <summary>Shows the entry of the stored value, and raises no event. A value that no entry has shows the first entry.</summary>
    public void ShowStored(string? stored)
    {
        Choice.SetSelected(UiThemeChoices.IndexOf(Entries, stored));
        RefreshRemove();
    }

    /// <summary>Chooses an entry, as a click on it does. Internal for the tests.</summary>
    internal void Choose(int index)
    {
        Choice.SetSelected(index);
        OnSelectionChanged(index);
    }

    private void OnSelectionChanged(int index)
    {
        RefreshRemove();
        ThemeChosen?.Invoke(Entries[index].Value);
    }
}
