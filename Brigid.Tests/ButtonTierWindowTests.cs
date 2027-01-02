#region
using System.Reflection;
using System.Text.RegularExpressions;
using Brigid.Collections;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.LobbyLogin;
using Brigid.Controls.World.Hud;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Controls.World.Popups;
using Brigid.Controls.World.Popups.Boards;
using Brigid.Controls.World.Popups.Dialog;
using Brigid.Controls.World.Popups.Exchange;
using Brigid.Controls.World.Popups.Options;
using Brigid.Controls.World.Popups.Profile;
using Brigid.Controls.World.Popups.Social;
using Brigid.Controls.World.Popups.WorldList;
using Brigid.Definitions;
using Brigid.DevModules;
using Brigid.Models;
using Brigid.Rendering;
using Brigid.Systems;
using Brigid.ViewModel;
using DALib.Networking.Packets.Server;
using Microsoft.Xna.Framework;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The button tiers of BRIG-233 in each window: each button and tab has the height and the text size of a tier, holds its
///     label in each face, and stays clear of the buttons beside it.
/// </summary>
[Collection("FontEngine")]
public sealed class ButtonTierWindowTests : IDisposable
{
    private const string DIARY_MODE = "diary_mode";

    //the smallest size of a text that is too wide for its button, as a part of the size of the tier
    private const float MIN_FIT = 0.75f;

    //the widest rim of a theme part, on each side
    private const float RIM = FontEngine.DESCENDER_CLEARANCE;

    //the modals and the window contents with no button or tab of their own, and the debug gallery
    private static readonly string[] WithNoButtons =
    [
        nameof(EquipmentWindowControl), nameof(EventsWindowControl), nameof(LegendWindowControl), nameof(MapWindowControl), nameof(PlaceholderWindowControl),
        nameof(PrimitiveGallery)
    ];

    private static readonly Rectangle Viewport = MainHudLayout.World;
    private static readonly float[] Scales = [1f, 1.5f, 2f, 2.25f, 3f];

    private readonly List<UIPanel> Windows;

    public ButtonTierWindowTests()
    {
        FontEngine.Initialize(0);
        Windows = [.. NewWindows()];
    }

    public void Dispose()
    {
        FontEngine.Instance.SetActiveFont(0);
        FontEngine.Instance.SetButtonFont(null);
        FontEngine.Instance.SetLayoutScale(1f, 1f);

        foreach (var window in Windows)
            window.Dispose();
    }

    //a new modal or window goes into NewWindows, or into the list of those with no button
    [Fact]
    public void EachModalAndWindow_IsInTheseTests()
    {
        var known = Windows.SelectMany(PanelsIn).Select(panel => panel.GetType().Name).Concat(WithNoButtons).ToHashSet();
        var missing = typeof(CenteredModalPanel).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && (type.IsSubclassOf(typeof(CenteredModalPanel)) || type.IsSubclassOf(typeof(HudWindowContent))))
            .Select(type => type.Name)
            .Where(name => !known.Contains(name))
            .ToArray();

        Assert.Empty(missing);
    }

    [Fact]
    public void EachButtonAndTab_HasATier()
    {
        var wrong = Boxes()
            .Where(box => !HasFreeHeight(box.Box))
            .Where(
                box => box.Box.Height switch
                {
                    ButtonTiers.SMALL                       => box.Label.TextSize != TextSize.Small,
                    ButtonTiers.NORMAL or ButtonTiers.LARGE => box.Label.TextSize != TextSize.Normal,
                    _                                       => true
                })
            .Select(box => $"{box.Path}: {box.Box.Height} px, {box.Label.TextSize}")
            .ToList();

        Assert.True(wrong.Count == 0, string.Join('\n', wrong));
    }

    //a text that is too wide in a font draws smaller (BRIG-251); it stays large enough to read, and most texts keep their size
    [Fact]
    public void EachButtonAndTab_HoldsItsLabelInEachButtonFont()
    {
        var engine = FontEngine.Instance;
        var boxes = Boxes().ToList();
        var wrong = new List<string>();
        Assert.True(boxes.Count > 150, $"{boxes.Count} boxes");

        var smaller = new HashSet<string>();

        foreach (var font in FontEngine.ButtonFontNames)
        {
            engine.SetButtonFont(font);

            foreach (var scale in Scales)
            {
                engine.SetLayoutScale(scale, scale);

                foreach (var (path, box, label) in boxes)
                    foreach (var text in TextsOf(box, label))
                    {
                        var shown = label.Text;
                        label.Text = text;
                        label.FitToWidth();
                        var (width, size) = label.FittedLine;
                        label.Text = shown;
                        var full = engine.SizeOf(label.TextSize, label.FontStyle);

                        if (width > MathF.Min(label.Width, box.Width - 2 * RIM))
                            wrong.Add($"{path} '{text}': {width} in {box.Width}, {font}, scale {scale}");

                        if (size < full * MIN_FIT)
                            wrong.Add($"{path} '{text}': size {size} of {full}, {font}, scale {scale}");

                        if (size < full)
                            smaller.Add($"{path} '{text}' {font}");
                    }
            }
        }

        Assert.True(wrong.Count == 0, string.Join('\n', wrong));
        Assert.True(smaller.Count < boxes.Count * FontEngine.ButtonFontNames.Count / 20, string.Join('\n', smaller));
    }

    [Fact]
    public void ButtonsAndTabs_DoNotOverlapAndStayInTheirPanel()
    {
        var wrong = new List<string>();

        foreach (var window in Windows)
            //an entry of the family has one of its two buttons in one place
            foreach (var panel in PanelsIn(window).Where(panel => window is not FamilyModal || !panel.Name.StartsWith("row_", StringComparison.Ordinal)))
            {
                var boxes = panel.Children.Where(child => child is { Visible: true, IsPassThrough: false } and (TextButton or SelectableTab or TabStrip or Stepper or DropDown or CheckBox or InputSlotPane)).ToList();

                foreach (var box in boxes)
                {
                    if (!new Rectangle(0, 0, panel.Width, panel.Height).Contains(BoundsOf(box)))
                        wrong.Add($"{window.Name}/{panel.Name}/{box.Name} {BoundsOf(box)} is not in {panel.Width} by {panel.Height}");

                    foreach (var other in boxes.TakeWhile(other => other != box))
                        if (BoundsOf(box).Intersects(BoundsOf(other)))
                            wrong.Add($"{window.Name}/{panel.Name}: {box.Name} {BoundsOf(box)} is over {other.Name} {BoundsOf(other)}");
                }
            }

        Assert.True(wrong.Count == 0, string.Join('\n', wrong));
    }

    //only the icon tabs of the retail layouts have a height that is not a tier
    [Fact]
    public void OnlyTheRetailTabs_HaveAFreeHeight()
    {
        var root = SourceFolder();
        var callers = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(file => !Regex.IsMatch(file, @"[\\/](bin|obj)[\\/]"))
            .Select(file => (Name: Path.GetFileName(file), Count: Regex.Count(File.ReadAllText(file), @"\w+\.WithFreeHeight\(")))
            .Where(file => file.Count > 0)
            .OrderBy(file => file.Name)
            .ToList();

        Assert.Equal([("RetailHudControl.cs", 1)], callers);
    }

    //the font buttons name the active face, and the mode button of the Diary has two texts
    private static IEnumerable<string> TextsOf(UIElement box, UILabel label)
        => label.Text.StartsWith(ClientChoices.FontLabel(string.Empty), StringComparison.Ordinal)
            ? ActiveFaceNames.Select(ClientChoices.FontLabel)
            : box.Name switch
            {
                "font"     => ActiveFaceNames,
                DIARY_MODE => ["Note", "Journal"],
                _          => [label.Text]
            };

    private static readonly string[] ActiveFaceNames = NamesOfActiveFaces();

    private static string[] NamesOfActiveFaces()
    {
        FontEngine.Initialize(0);
        var engine = FontEngine.Instance;
        var names = new string[engine.FontCount];

        for (var face = 0; face < names.Length; face++)
        {
            engine.SetActiveFont(face);
            names[face] = engine.ActiveFontName;
        }

        engine.SetActiveFont(0);

        return names;
    }

    private static bool HasFreeHeight(UIElement box) => box is SelectableTab { IconRole: not null, Parent: RetailHudControl };

    private IEnumerable<(string Path, UIElement Box, UILabel Label)> Boxes()
        => from window in Windows
           from panel in PanelsIn(window)
           from child in panel.Children
           where child is TextButton or SelectableTab
           //a chat tab takes the width of its text
           where child is not SelectableTab || panel is not ChatBoxControl
           select ($"{window.GetType().Name}/{panel.Name}/{child.Name}", child, ((UIPanel)child).Children.OfType<UILabel>().Single());

    private static IEnumerable<UIPanel> PanelsIn(UIPanel panel)
        => panel.Children.OfType<UIPanel>().SelectMany(PanelsIn).Prepend(panel);

    private static Rectangle BoundsOf(UIElement element) => new(element.X, element.Y, element.Width, element.Height);

    private static string SourceFolder([System.Runtime.CompilerServices.CallerFilePath] string file = "")
        => Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(file))!, "Brigid");

    private static UIPanel Sized(UIPanel content, bool large = false)
    {
        var panel = new HudPanel(large ? HudWindows.Mail : HudWindows.Community);
        content.SetBounds(new Rectangle(0, 0, panel.ContentBounds.Width, panel.ContentBounds.Height));

        return content;
    }

    //a reply under its original shows the form's toolbar and Send
    private static MailWindowControl MailWithReply()
    {
        var mail = new MailWindowControl(() => "Self", () => true, () => string.Empty);
        Sized(mail, large: true);
        mail.Opened();
        mail.ShowPostList(0, "Mail", [new MailEntry(1, "Kedian", 3, 9, "Hello", false)], isMail: true, allowHighlight: false);
        mail.ShowPost(0, true, new BoardPost(1, "Kedian", 3, 9, "Hello", "Text", true));
        Click(mail, "reply");
        Assert.True(mail.FindChild<TextButton>("send")!.Visible);

        return mail;
    }

    private static MerchantWindowControl MerchantWithStock()
    {
        var merchant = new MerchantWindowControl(_ => true);
        Sized(merchant);
        merchant.ShowBuy([.. Enumerable.Range(1, 20).Select(i => new MerchantStockEntry($"Item {i}", null, (uint)i, $"Kind {i:D2}"))]);

        return merchant;
    }

    private static TradeWindowControl AcceptedTrade()
    {
        var exchange = new Exchange();
        var trade = new TradeWindowControl(exchange, () => "Self");
        trade.SetBounds(new Rectangle(Point.Zero, MainHudLayout.TradeSize));
        exchange.Start(7, "Ana");
        exchange.RequestAccept();
        trade.Refresh();
        Assert.Equal("Accepted", trade.FindChild<TextButton>("accept")!.Text);

        return trade;
    }

    private static MainMenuControl MenuWithAlerts()
    {
        var menu = new MainMenuControl();
        menu.Alerts.Add(MenuAlerts.NoSound(linux: true));
        menu.Alerts.Add(MenuAlerts.Offline(() => { }));
        menu.Alerts.Add(MenuAlerts.LegacyImport(() => { }, () => { }));

        return menu;
    }

    private static HudPanel InspectInItsPanel()
    {
        var panel = new HudPanel(HudWindows.Inspect);
        var inspect = new InspectWindowControl();
        panel.SetContent(inspect);
        inspect.AddTitleButtons(panel);

        return panel;
    }

    private static HudFloatingWindow MovableInventory(PlayerAttributes attributes)
    {
        var window = new HudFloatingWindow("movable", "Inventory", MainHudLayout.MovableInventorySize, docks: true, MainHudLayout.MovableInventoryTitleClear);
        window.SetContent(new InventoryWindowControl(new Inventory(), attributes, form: InventoryForm.Window));

        return window;
    }

    private static void Click(UIPanel window, string name)
        => window.FindChild<TextButton>(name)!.OnClick(new ClickEvent { Button = MouseButton.Left });

    private static IEnumerable<UIPanel> NewWindows()
    {
        var attributes = new PlayerAttributes();
        var tooltip = new HudTooltip();
        var profile = new SelfProfile();
        var hud = new MainHudControl(attributes: attributes, chat: new Chat());

        hud.Windows.LinkPanels(HudWindows.Quests, HudWindows.Events);
        hud.Windows.LinkPanels(HudWindows.Mail, HudWindows.Diary);
        hud.Windows.PanelFor(HudWindows.Diary).AddTitleTextButton(DIARY_MODE, "Note", () => [], width: MainHudLayout.DIARY_MODE_WIDTH, atLeft: true);

        yield return hud;

        //the windows of the new HUD
        yield return Sized(new AbilitiesWindowControl(new SkillBook(), new SpellBook(), attributes, () => null));
        yield return Sized(new CommunityWindowControl(new WorldList(), tooltip, hybrasyl: true, () => "Self", new SocialLists(), profile));
        yield return Sized(new DetailsWindowControl(profile, attributes, new ActivityLog(attributes, profile), tooltip));
        yield return Sized(new DiaryWindowControl(), large: true);
        yield return Sized(new GroupRecruitmentWindowControl(new GroupState()));

        var viewer = new GroupRecruitmentWindowControl(new GroupState());
        viewer.ShowViewer("Ana", new GroupRecruitInfo { RecruiterName = "Ana", GroupName = "Hunt", Note = string.Empty });

        yield return Sized(viewer);
        yield return Sized(new HelpWindowControl([]), large: true);
        yield return Sized(new InventoryWindowControl(new Inventory(), attributes));
        yield return MovableInventory(attributes);
        yield return InspectInItsPanel();
        yield return MailWithReply();
        yield return MerchantWithStock();
        yield return Sized(new NpcListWindowControl(_ => true, new SkillBook(), new SpellBook(), new Inventory()));
        yield return Sized(new ReputationWindowControl());
        yield return Sized(new VaultWindowControl(_ => true));

        var trade = new TradeWindowControl(new Exchange(), () => "Self");
        trade.SetBounds(new Rectangle(Point.Zero, MainHudLayout.TradeSize));

        yield return trade;
        yield return AcceptedTrade();
        yield return new DevMenuControl([], _ => { });

        //the lobby
        yield return MenuWithAlerts();
        yield return new StoryView();
        yield return new LoginFormControl();
        yield return new PasswordFormControl();
        yield return new AddServerFormControl();
        yield return new CharacterCreatorControl();
        yield return new SavedServersControl();
        yield return new WorldSelectControl();
        yield return new ServerGreetingControl();
        yield return new CertificateTrustPromptControl();
        yield return new InsecureConnectionPromptControl();

        //the popups
        yield return new InventoryListModal();
        yield return new AbilityMetadataDetailsControl();
        yield return new EventMetadataDetailsControl();
        yield return new OkPopupMessageControl("Notice", showCancel: true);
        yield return new TextPopupControl();
        yield return new PaperControl();
        yield return new MarkdownView(Viewport);
        yield return new GoldAmountControl();
        yield return new ItemAmountControl();
        yield return new SpellPromptControl(static _ => CastBlock.None);
        yield return new BoardsModalControl();
        yield return new CastablePopupControl();
        yield return new ChatTabEditorControl((_, _) => true);
        yield return new BankShopPanel();
        yield return new DialogueWindowControl(new NpcDialogue());
        yield return new ExchangeControl(Viewport);
        yield return new GroupBoxViewerControl();
        yield return new GroupTabControl();
        yield return new KeybindCaptureControl();
        yield return new OptionsModalControl(retailTabs: true);
        yield return new PauseMenuControl();
        yield return ReportWindowTests.NewWindow();
        yield return new SelfProfileTextEditorControl();
        yield return new ServerInfoControl();
        yield return new FamilyModal();
        yield return new FamilyAddModal();
        yield return new NoteEditorModal();
        yield return new SocialListModal("friends", "Friends", string.Empty);
        yield return new WorldListControl("Dark Ages");

        //the windows of the retail layouts
        foreach (var window in RetailWindowThemeTests.All())
            yield return window;
    }
}
