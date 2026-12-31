#region
using Brigid.Collections;
using Brigid.Controls.Components;
using Brigid.Controls.Generic;
using Brigid.Controls.Scrolling;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Extensions;
using Brigid.Networking;
using Brigid.Rendering.Models;
using Brigid.Systems;
using Chaos.DarkAges.Definitions;
using DALib.Networking.Packets.Server;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.World.Popups.Dialog;

/// <summary>
///     The NPC dialogue of the retail layouts (BRIG-156 E4), at the places of <see cref="RetailDialogueLayout" />: the frame
///     over the bottom area with the name, the text and the buttons, the large portrait at the left, and over the frame at
///     the right the options, the list or the entry. It shows the state of the same <see cref="NpcDialogue" /> as the
///     Dialogue window of New (<see cref="DialogueWindowControl" />) and raises an event for each step of the player; the
///     world screen sends the reply. A list of the NPC's items shows in the <see cref="BankShopPanel" /> alone.
///     <para>
///         While a reply waits (<see cref="NpcDialogue.Waiting" />), the buttons and the options take nothing but Close.
///         Escape and Close close the dialogue. Up and Down move the key focus through the options (BRIG-219), and
///         Enter and Space pick the option with it, the selected entry of a list (with no selection they do nothing) or the selected item of the shop (with no selection they close it), else go
///         to the next page, else close a text; Enter is OK in an entry, and Tab goes between its fields. Top shows only for a menu, as on retail. The control is as
///         large as the screen, so a click beside its parts does not reach the world.
///     </para>
/// </summary>
internal sealed class RetailDialogueControl : UIPanel, INpcDialogueView, INpcPortraitHost
{
    private const double NOTICE_MS = 5000;

    private readonly NpcDialogue Dialogue;
    private readonly NpcListIcons Icons;
    private readonly HudBarPanel Frame;
    private readonly UILabel NameText = ThemedText.Label("name", ThemeRoles.TextTitle);
    private readonly UILabel Text;
    private readonly LabelScrollSource TextSource;
    private readonly ScrollModel TextScroll = new();
    private readonly ArrowButton ScrollUp = new(ArrowDirection.Up) { Name = "scroll_up" };
    private readonly ArrowButton ScrollDown = new(ArrowDirection.Down) { Name = "scroll_down" };
    private readonly TextButton Previous;
    private readonly TextButton Next;
    private readonly TextButton Top;
    private readonly FramePanel PortraitBox = new() { Name = "portrait_box" };
    private readonly NpcPortraitView Portrait = new() { Name = "portrait", IsHitTestVisible = false };
    private readonly RetailOptionsPanel Options = new();
    private readonly OptionArrows Arrows = new();
    private readonly RetailListPanel List = new();
    private readonly RetailEntryPanel Entry = new();
    private readonly BankShopPanel Shop = new();
    private readonly FramePanel Notice = new() { Name = "notice", Visible = false, IsHitTestVisible = false };
    private readonly UILabel NoticeText = ThemedText.Label("text", ThemeRoles.Text, HorizontalAlignment.Center);
    private readonly FontGenerationStamp Wrapped = new();
    private double NoticeLeftMs;

    //the list packet that shows, and the items that its slots held when it came
    private NpcMenuPacket? ListPacket;
    private Dictionary<byte, string>? ListedItems;

    /// <param name="dialogue">The state that the control shows.</param>
    /// <param name="icons">The icon sources of a list; the renderer by default.</param>
    public RetailDialogueControl(NpcDialogue dialogue, NpcListIcons? icons = null)
    {
        Name = "npc_dialogue";
        Dialogue = dialogue;
        Icons = icons ?? NpcListIcons.Renderer;
        Visible = false;
        UseTheme = true;
        UsesControlStack = true;
        SetBounds(new Rectangle(0, 0, ChaosGame.VIRTUAL_WIDTH, ChaosGame.VIRTUAL_HEIGHT));

        //the frame hides the bottom area of the HUD, so its flat fill is opaque
        Frame = new HudBarPanel(ThemeRoles.HudBottomBar, RetailDialogueLayout.Frame)
        {
            Name = "frame",
            BackgroundColor = new Color(DialogPalette.FrameFill, byte.MaxValue)
        };
        AddChild(Frame);

        Text = ThemedText.Label("text", ThemeRoles.Text);
        Text.WordWrap = true;
        Text.VerticalAlignment = VerticalAlignment.Top;
        Text.PaddingTop = 0;
        Text.PaddingBottom = 0;
        TextSource = new LabelScrollSource(Text);
        TextScroll.Changed += TextSource.ApplyOffset;

        OnFrame(NameText, RetailDialogueLayout.Name);
        OnFrame(Text, RetailDialogueLayout.Text);
        OnFrame(ScrollUp, RetailDialogueLayout.ScrollUp);
        OnFrame(ScrollDown, RetailDialogueLayout.ScrollDown);
        ScrollUp.Clicked += () => TextScroll.ScrollBy(-1);
        ScrollDown.Clicked += () => TextScroll.ScrollBy(1);

        Previous = FrameButton("previous", "Prev", RetailDialogueLayout.Previous, () => PreviousRequested?.Invoke());
        Next = FrameButton("next", "Next", RetailDialogueLayout.Next, () => NextRequested?.Invoke());
        Top = FrameButton("top", "Top", RetailDialogueLayout.Top, () => TopRequested?.Invoke());
        FrameButton("close", "Close", RetailDialogueLayout.Close, CloseByPlayer);

        PortraitBox.SetBounds(RetailDialogueLayout.Portrait);
        AddChild(PortraitBox);
        AddChild(Portrait);

        Options.Picked += index => IfNothingWaits(() => OptionPicked?.Invoke(index));
        AddChild(Options);

        List.Picked += entry => IfNothingWaits(() => EntryPicked?.Invoke(entry));
        AddChild(List);

        Entry.Submitted += Submit;
        AddChild(Entry);

        Shop.OnItemSelected += index =>
        {
            if (Shop.GetEntryName(index) is { } name)
                IfNothingWaits(() => ShopItemPicked?.Invoke(name));
        };
        Shop.OnClose += CloseByPlayer;
        AddChild(Shop);

        Notice.AddChild(NoticeText);
        AddChild(Notice);
    }

    public event Action? CloseRequested;
    public event Action? PreviousRequested;
    public event Action? NextRequested;

    /// <summary>The player asks for the main menu of the NPC.</summary>
    public event Action? TopRequested;

    /// <summary>The player picked the option of this index, from 0.</summary>
    public event Action<int>? OptionPicked;

    /// <summary>The player picked an entry of a list.</summary>
    public event Action<NpcListEntry>? EntryPicked;

    /// <summary>The player picked an item of the shop or the bank, by its name.</summary>
    public event Action<string>? ShopItemPicked;

    public event Action<string>? TextSubmitted;
    public event Action<string, string>? ProtectedSubmitted;

    /// <summary>The fields of the entry that shows, in order; a change of layout moves what the player typed in them.</summary>
    public IReadOnlyList<UITextBox> AnswerFields => Visible ? Entry.Fields : [];

    /// <summary>Shows the state of the dialogue, and opens the control when it is closed.</summary>
    public void ShowDialogue()
    {
        Entry.Unfocus();
        HideParts();

        var state = Dialogue.State;

        if (state == NpcDialogueState.None)
        {
            NoticeDebugLog.Write(
                $"[npc] a type that does not show: dialogue {Dialogue.CurrentDialogType?.ToString() ?? "-"}, menu {Dialogue.CurrentMenuType?.ToString() ?? "-"}");
            Hide();

            return;
        }

        var shop = state == NpcDialogueState.Merchant;
        Frame.Visible = !shop;
        NameText.Text = Dialogue.Name;
        Text.Text = Dialogue.Text;
        FitText();
        TextScroll.ScrollToStart();

        var pages = Dialogue.IsDialogOpcode && (state is NpcDialogueState.Text or NpcDialogueState.Options);
        Previous.Visible = pages;
        Next.Visible = pages;
        Top.Visible = !Dialogue.IsDialogOpcode;

        switch (state)
        {
            case NpcDialogueState.Options:
                Options.Show(Dialogue.Choices);
                Arrows.Reset();

                break;
            case NpcDialogueState.List:
                RefreshList();

                break;
            case NpcDialogueState.Prompt:
                //a menu gives its entry no caption
                Entry.ShowText(Dialogue.IsDialogOpcode ? Dialogue.PromptTop : "Enter:", Dialogue.PromptBottom, Dialogue.PromptLength);

                break;
            case NpcDialogueState.Protected:
                Entry.ShowProtected();

                break;
            case NpcDialogueState.Merchant when Dialogue.Menu is { } menu:
                Shop.ShowMerchant(menu);

                break;
        }

        Refresh();
        InputDispatcher.Instance?.PushControl(this);
        Visible = true;

        if (Entry.Fields is [var first, ..])
            first.IsFocused = true;
    }

    /// <summary>
    ///     Shows the entries of the list again from the books and the inventory: an item that moved out of its slot since the
    ///     list came leaves it.
    /// </summary>
    public void RefreshList()
    {
        if (Dialogue is not { State: NpcDialogueState.List, Menu: { } menu, CurrentMenuType: { } type })
            return;

        if (!ReferenceEquals(ListPacket, menu))
        {
            ListPacket = menu;
            ListedItems = null;
        }

        var entries = NpcListContent.Build(menu.Menu, type, WorldState.SkillBook, WorldState.SpellBook, WorldState.Inventory, Icons, ListedItems);
        ListedItems ??= NpcListContent.ListedItems(entries);
        List.Show(entries);
    }

    /// <summary>
    ///     Shows the notice of a pick that got no answer (<see cref="NpcDialogue.TimeoutNotice" />) over the options for a
    ///     time, or until the dialogue changes.
    /// </summary>
    public void ShowNotice(string text)
    {
        NoticeText.Text = text;
        Notice.SetBounds(RetailDialogueLayout.NoticeOver(Options.Visible ? Options.Y : RetailDialogueLayout.FRAME_TOP, NoticeText.MeasureText(text)));
        NoticeText.SetBounds(new Rectangle(0, 0, Notice.Width, Notice.Height));
        Notice.Visible = true;
        NoticeLeftMs = NOTICE_MS;
    }

    /// <summary>Hides the dialogue with no close event: the server ended it, or a window of New takes it.</summary>
    public void Hide()
    {
        if (!Visible)
            return;

        Entry.Unfocus();
        HideParts();
        SetPortrait(null, false);
        InputDispatcher.Instance?.RemoveControl(this);
        Visible = false;
    }

    //an illustration has its own size on the frame; any other image is in the portrait box
    public void SetPortrait(Texture2D? texture, bool ownsTexture)
    {
        var illustration = ownsTexture && texture is not null;
        Portrait.SetBounds(illustration ? RetailDialogueLayout.IllustrationOf(new Point(texture!.Width, texture.Height)) : RetailDialogueLayout.Portrait);
        Portrait.SetPortrait(texture, ownsTexture);
        PortraitBox.Visible = texture is not null && !illustration;
    }

    public void SetPortrait(SpriteFrame spriteFrame, Func<SpriteFrame?>? frameSource = null)
    {
        Portrait.SetBounds(RetailDialogueLayout.Portrait);
        Portrait.SetPortrait(spriteFrame, frameSource);
        PortraitBox.Visible = spriteFrame.Texture is not null;
    }

    public override void Update(GameTime gameTime)
    {
        if (!Visible)
            return;

        if (Wrapped.Changed)
            FitText();

        Refresh();

        if (Notice.Visible && ((NoticeLeftMs -= gameTime.ElapsedGameTime.TotalMilliseconds) <= 0))
            Notice.Visible = false;

        base.Update(gameTime);
    }

    public override void OnKeyDown(KeyDownEvent e)
    {
        if (e.Key == Keys.Escape)
        {
            CloseByPlayer();
            e.Handled = true;

            return;
        }

        //an arrow over the options never walks, also while a reply waits
        if (Options.Visible && Arrows.StepOf(e) is { } step)
        {
            if (step != 0)
                IfNothingWaits(() => Options.MoveFocus(step));

            e.Handled = true;

            return;
        }

        //Alt+Enter changes the window size
        var enter = (e.Key == Keys.Enter) && !e.Alt;

        if (!enter && (e.Key != Keys.Space))
        {
            //Tab goes to the next field
            base.OnKeyDown(e);

            return;
        }

        if (Dialogue.IgnoresHeldKey(e))
        {
            e.Handled = true;

            return;
        }

        switch (Dialogue.State)
        {
            case NpcDialogueState.Prompt or NpcDialogueState.Protected:
                if (!enter)
                    return;

                Submit();

                break;
            case NpcDialogueState.List:
                List.PickSelected();

                break;
            case NpcDialogueState.Merchant:
                Shop.Confirm();

                break;
            case NpcDialogueState.Options when Options.Visible:
                IfNothingWaits(() => OptionPicked?.Invoke(Options.Focused));

                break;
            case NpcDialogueState.Text or NpcDialogueState.Options:
                if (Dialogue.HasNext)
                    IfNothingWaits(() => NextRequested?.Invoke());
                else
                    IfNothingWaits(CloseByPlayer);

                break;
        }

        e.Handled = true;
    }

    //the wheel scrolls the part under the pointer, and never a part of the HUD under the dialogue
    public override void OnMouseScroll(MouseScrollEvent e)
    {
        if (Options.Visible && Options.ContainsPoint(e.ScreenX, e.ScreenY))
            Options.Wheel(e.Delta);
        else if (List.Visible && List.ContainsPoint(e.ScreenX, e.ScreenY))
            List.Wheel(e.Delta);
        else if (Frame.Visible && Frame.ContainsPoint(e.ScreenX, e.ScreenY))
            TextScroll.WheelBy(e.Delta);

        e.Handled = true;
    }

    private void OnFrame(UIElement part, Rectangle place)
    {
        part.SetBounds(place.RelativeTo(RetailDialogueLayout.Frame.Location));
        Frame.AddChild(part);
    }

    private TextButton FrameButton(string name, string text, Rectangle place, Action clicked)
    {
        var button = new TextButton(text, place.Width, ButtonTier.Normal) { Name = name };
        button.Clicked += () => clicked();
        OnFrame(button, place);

        return button;
    }

    private void CloseByPlayer()
    {
        if (!Visible)
            return;

        Hide();
        CloseRequested?.Invoke();
    }

    private void IfNothingWaits(Action step)
    {
        if (!Dialogue.Waiting)
            step();
    }

    //the text goes trimmed, and an empty answer does not go: the field stays for the player
    private void Submit()
    {
        if (Dialogue.Waiting)
            return;

        switch (DialogueFields.AnswersOf([.. Entry.Fields]))
        {
            case [var id, var password]:
                ProtectedSubmitted?.Invoke(id, password);

                break;
            case [var text]:
                TextSubmitted?.Invoke(text);

                break;
        }
    }

    private void FitText()
    {
        //the label wraps its text again at a set, so the scroll range is the one of the face and the size that show
        Text.Text = Text.Text;
        TextScroll.Configure(TextSource);
        Wrapped.Mark();
    }

    private void Refresh()
    {
        var waiting = Dialogue.Waiting;

        Previous.SetEnabled(Dialogue.HasPrevious && !waiting);
        Next.SetEnabled(Dialogue.HasNext && !waiting);
        Top.SetEnabled(!waiting);

        ScrollUp.Visible = TextScroll.CanScroll;
        ScrollDown.Visible = TextScroll.CanScroll;
        ScrollUp.SetEnabled(TextScroll.Offset > 0);
        ScrollDown.SetEnabled(TextScroll.Offset < TextScroll.Max);

        Options.Refresh(waiting);
        List.Refresh(waiting);
        Entry.Refresh(waiting);
    }

    private void HideParts()
    {
        Options.Visible = false;
        List.Visible = false;
        Entry.Visible = false;
        Notice.Visible = false;
        Shop.Hide();
    }
}
