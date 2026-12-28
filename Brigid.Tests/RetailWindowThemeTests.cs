#region
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Controls.World.Popups;
using Brigid.Controls.World.Popups.Dialog;
using Brigid.Controls.World.Popups.Profile;
using Brigid.Data.AssetPacks;
using Brigid.Definitions;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.Systems;
using Brigid.ViewModel;
using DALib.Networking.Packets.Server;
using Microsoft.Xna.Framework;
using Xunit;
using static Brigid.Tests.TestIcons;
using SocialStatus = Chaos.DarkAges.Definitions.SocialStatus;
#endregion

namespace Brigid.Tests;

/// <summary>
///     BRIG-156 E4: the retail windows under a theme whose frame art has a wide border (11 px). The theme fits the frame, so
///     each window and each part keep the place and the size that they have with no theme, and a click still reaches its
///     part. The town map is not here: it is an image with its own frame, and it draws no theme part.
/// </summary>
[Collection("FontEngine")]
public sealed class RetailWindowThemeTests : IDisposable
{
    private const int THEMED_BORDER = 11;

    private readonly UiThemePack Theme;
    private readonly InputDispatcher Dispatcher = new(registerAsInstance: false);

    public RetailWindowThemeTests()
    {
        FontEngine.Initialize(0);

        string[] roles = [ThemeRoles.FramePanel, ThemeRoles.FramePopup, ThemeRoles.HudBottomBar, ThemeRoles.HudBox, ThemeRoles.InputSlot];
        var parts = string.Join(", ", roles.Select(role => $$""" "{{role}}": { "file": "frame.png", "slice": [44, 44, 44, 44] } """));
        Theme = UiThemeTests.BuildPack($$"""{ "density": 4, "parts": { {{parts}} } }""", ("frame.png", UiThemeTests.Png(128, 128)));
        AssetPackRegistry.SetUiThemeForTests(Theme);
    }

    public void Dispose()
    {
        Dispatcher.Dispose();
        AssetPackRegistry.SetUiThemeForTests(null);
        Theme.Dispose();
    }

    public static TheoryData<string> Windows
        =>
        [
            "book_equipment", "book_legend", "book_skills", "book_events", "book_album", "book_family", "other_profile", "dialogue_text",
            "dialogue_options", "dialogue_list", "dialogue_entry", "dialogue_protected", "social_status", "hotkey_help", "manufacture"
        ];

    [Theory]
    [MemberData(nameof(Windows))]
    public void AWindowKeepsThePlacesOfItsPartsUnderAWideThemedFrame(string window)
    {
        using var themed = Create(window);
        var themedPlaces = PlacesOf(themed);

        AssetPackRegistry.SetUiThemeForTests(null);
        using var flat = Create(window);
        AssetPackRegistry.SetUiThemeForTests(Theme);

        Assert.True(themed.IsThemed);
        Assert.Equal(THEMED_BORDER, FrameOf(themed).FrameBorder);
        Assert.True(FrameOf(themed).DrawsThemeFrame);
        Assert.Equal(PlacesOf(flat), themedPlaces);
    }

    [Fact]
    public void AClickOnATabShowsItsPageAndXClosesTheThemedBook()
    {
        using var book = Book();
        book.Show();

        Click(book, book.FindChild<TabStrip>("tabs")!.FindChild<SelectableTab>("tab_1")!);
        Assert.Equal(StatusBookTab.Legend, book.ActiveTab);

        Click(book, book.CloseButton);
        Assert.False(book.Visible);
    }

    [Fact]
    public void AClickPicksAnOptionAndCloseClosesTheThemedDialogue()
    {
        using var dialogue = Dialogue("dialogue_options");
        var picks = new List<int>();
        var closes = 0;
        dialogue.OptionPicked += picks.Add;
        dialogue.CloseRequested += () => closes++;

        Click(dialogue, dialogue.FindChild<UIPanel>("options")!.FindChild<UIElement>("option_1")!);
        Click(dialogue, dialogue.FindChild<UIPanel>("frame")!.FindChild<TextButton>("close")!);

        Assert.Equal([1], picks);
        Assert.Equal(1, closes);
    }

    [Fact]
    public void AClickPicksAStatusInTheThemedPicker()
    {
        using var picker = new SocialStatusControl();
        var picks = new List<SocialStatus>();
        picker.StatusPicked += picks.Add;
        picker.Show(SocialStatus.Awake);

        Click(picker, picker.FindChild<IconButton>($"status_{(byte)SocialStatus.NeedHelp}")!);

        Assert.Equal([SocialStatus.NeedHelp], picks);
        Assert.False(picker.Visible);
    }

    [Fact]
    public void AClickOnXClosesTheThemedHelp()
    {
        using var help = new HotkeyHelpControl();
        help.Show();

        Click(help, help.FindChild<TextButton>("close")!);

        Assert.False(help.Visible);
    }

    /// <summary>Each retail window, in each of its states.</summary>
    internal static IEnumerable<UIPanel> All() => ((IEnumerable<object[]>)Windows).Select(row => Create((string)row[0]));

    private static UIPanel Create(string window)
    {
        switch (window)
        {
            case "other_profile":
                var other = new OtherProfileBook(FakeIcon, _ => null, _ => null);
                other.Show(new InspectProfile(7, "Ana", "Priest", "", "Order", "Member", "Mileth", "Healer", null, "I heal.", [], [], true, 1, SocialStatus.Awake), null);

                return other;
            case "social_status":
                var picker = new SocialStatusControl();
                picker.Show(SocialStatus.Awake);

                return picker;
            case "manufacture":
                return ManufactureControlTests.Shown();
            case "hotkey_help":
                var help = new HotkeyHelpControl();
                help.Show();

                return help;
        }

        if (window.StartsWith("dialogue", StringComparison.Ordinal))
            return Dialogue(window);

        var book = Book();
        book.SwitchTab(
            window switch
            {
                "book_legend" => StatusBookTab.Legend,
                "book_skills" => StatusBookTab.Skills,
                "book_events" => StatusBookTab.Events,
                "book_album"  => StatusBookTab.Album,
                "book_family" => StatusBookTab.Family,
                _             => StatusBookTab.Equipment
            });
        book.Show();

        return book;
    }

    private static StatusBookControl Book()
    {
        var attributes = new PlayerAttributes();

        return new StatusBookControl(
            new StatusBookSources(new Equipment(), new SelfProfile(), attributes, new EventList(attributes), new SkillBook(), new SpellBook())
            {
                ItemIcon = FakeIcon,
                NationBadge = _ => null,
                MarkIcon = _ => null,
                AbilityState = _ => AbilityIconState.Known,
                AbilityIcon = (_, _) => null
            });
    }

    private static RetailDialogueControl Dialogue(string window)
    {
        var state = new NpcDialogue();

        if (window == "dialogue_list")
            state.Show(
                NpcDialogueTests.Menu(
                    Chaos.DarkAges.Definitions.MenuType.ShowSkills,
                    new SkillListMenu { PursuitId = 0xFF30, Skills = Enumerable.Range(0, 30).Select(i => new NpcMenuCastable(3, 1, 1, $"Skill {i:D2}")).ToList() }));
        else
            state.Show(
                window switch
                {
                    "dialogue_options"   => DialogueWindowTests.Dialog(Chaos.DarkAges.Definitions.DialogType.DialogMenu, new OptionsDialog { Options = ["Yes", "No", "Maybe"] }),
                    "dialogue_entry"     => DialogueWindowTests.Dialog(Chaos.DarkAges.Definitions.DialogType.TextEntry, new TextInputDialog { TopCaption = "Name:", InputLength = 20, BottomCaption = "Think." }),
                    "dialogue_protected" => DialogueWindowTests.Dialog(Chaos.DarkAges.Definitions.DialogType.Protected),
                    _                    => DialogueWindowTests.Dialog(Chaos.DarkAges.Definitions.DialogType.Normal, previous: true)
                });

        var control = new RetailDialogueControl(state, new NpcListIcons(_ => null, _ => null, (_, _) => null));
        control.ShowDialogue();

        return control;
    }

    //the dialogue is as large as the screen and has no frame of its own; its panels have one
    private static FramePanel FrameOf(UIPanel window) => window as FramePanel ?? window.FindChild<FramePanel>("options")!;

    //the place of each part that shows, by its path. The shop grows around a themed frame: ThemedModalLayoutTests has it
    private static List<(string Path, Rectangle Bounds)> PlacesOf(UIPanel window)
    {
        List<(string Path, Rectangle Bounds)> places = [];
        Add(window, window.Name);

        return places;

        void Add(UIElement element, string path)
        {
            places.Add((path, new Rectangle(element.ScreenX, element.ScreenY, element.Width, element.Height)));

            if (element is UIPanel panel)
                foreach (var child in panel.Children.Where(child => child.Visible && (child is not BankShopPanel)))
                    Add(child, $"{path}/{child.Name}");
        }
    }

    //a click through the dispatcher, so it reaches the element that a player hits
    private void Click(UIPanel window, UIElement target)
    {
        UiClips.Lay(window);
        var (x, y) = (target.ScreenX + target.Width / 2, target.ScreenY + target.Height / 2);
        Dispatcher.DispatchMouseButton(window, x, y, 0, KeyModifiers.None, MouseButton.Left, isPress: true);
        Dispatcher.DispatchMouseButton(window, x, y, 0, KeyModifiers.None, MouseButton.Left, isPress: false);
    }
}
