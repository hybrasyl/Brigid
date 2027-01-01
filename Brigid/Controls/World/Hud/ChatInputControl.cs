#region
using Brigid.Collections;
using Brigid.Controls.Components;
using Brigid.Data.Models;
using Brigid.Networking;
using Chaos.Extensions.Common;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
#endregion

namespace Brigid.Controls.World.Hud;

public enum ChatMode
{
    None,
    Normal,
    Shout,
    WhisperName,
    WhisperMessage,
    IgnoreModeSelect,
    IgnoreAdd,
    IgnoreRemove,
    Prompt
}

public sealed class ChatInputControl : UIPanel
{
    private const int MAX_WHISPER_HISTORY = 5;
    private const int MAX_MESSAGE_HISTORY = 20;

    //retail (Kru) Dark Ages caps the say/shout/whisper input field at 55 characters (empirically verified against the
    //retail client — a flat cap, independent of the "Name: " echo prefix / player-name length). On those servers we
    //hold that limit so we don't emit messages a retail client can't enter; other servers take WireText.MESSAGE_MAX. Only the cap changes — the editing/history behavior is identical. Gated on GlobalSettings.IsCursed
    //(host ends in kru.com).
    private const int RETAIL_MESSAGE_LENGTH = 55;

    //the least width of the text box beside a prompt, so a long prompt in a narrow input leaves room to type
    internal const int MIN_TEXT_WIDTH = 64;

    private static readonly Color FocusedBackground = new(0, 0, 0, 160);

    private readonly int MessageMaxLength;
    private readonly List<string> MessageHistory = [];
    private readonly UILabel PrefixLabel;
    private readonly UITextBox TextBox;
    private readonly List<string> WhisperHistory = [];

    //in-progress text preserved when cycling into history, restored when cycling back past newest
    private string DraftMessage = string.Empty;

    //-1 = not cycling (live input / draft); 0 = most recent sent message
    private int MessageHistoryIndex = -1;
    private Action<string>? PromptCallback;

    private readonly FontGenerationStamp TextLaidOut = new();

    private int WhisperHistoryIndex;
    private string? WhisperTarget;

    public ChatMode Mode
    {
        get;

        private set
        {
            field = value;

            //a retail box keeps its cut: Enter does not check its 55 characters, because a macro can have more
            TextBox.PasteMaxLength = IsMessage && !GlobalSettings.IsCursed ? UITextBox.WHOLE_PASTE : null;
        }
    }

    private bool IsMessage => Mode is ChatMode.Normal or ChatMode.Shout or ChatMode.WhisperMessage;

    //the message that Enter refused; the notice goes when the player makes it fit
    private string? RefusedMessage;

    public bool IsFocused => TextBox.IsFocused;

    /// <summary>A chat input at <paramref name="rect" />, in the coordinates of its parent.</summary>
    public ChatInputControl(Rectangle rect)
    {
        Name = "chat_input";

        X = rect.X;
        Y = rect.Y;
        Width = rect.Width;
        Height = rect.Height;
        MessageMaxLength = GlobalSettings.IsCursed ? RETAIL_MESSAGE_LENGTH : WireText.MESSAGE_MAX;

        PrefixLabel = new UILabel
        {
            Name = "chat_prefix",
            X = 0,
            Y = 0,
            Width = 0,
            Height = rect.Height,
            BackgroundColor = Color.Black,
            PaddingLeft = 1,
            PaddingTop = 1,
            ShrinkToFit = false,
            Visible = false
        };

        AddChild(PrefixLabel);

        TextBox = new UITextBox
        {
            Name = "chat_text_box",
            X = 0,
            Y = 0,
            Width = rect.Width,
            Height = rect.Height,
            MaxLength = MessageMaxLength,
            PaddingLeft = 1,
            PaddingRight = 1,
            PaddingTop = 1,
            PaddingBottom = 1,
            FocusedBackgroundColor = FocusedBackground
        };

        AddChild(TextBox);

        //register the chat textbox so popups don't tear keyboard focus away while typing.
        if (InputDispatcher.Instance is { } dispatcher)
            dispatcher.ChatInputTextBox = TextBox;
    }

    //the box goes away with its world screen: after a logout, the lobby has no chat box
    public override void Dispose()
    {
        InputDispatcher.Instance?.ReleaseChatInput(TextBox);

        base.Dispose();
    }

    //--- events ---

    public event MessageSentHandler? MessageSent;
    public event ShoutSentHandler? ShoutSent;
    public event WhisperSentHandler? WhisperSent;
    public event IgnoreAddedHandler? IgnoreAdded;
    public event IgnoreRemovedHandler? IgnoreRemoved;
    public event IgnoreListRequestedHandler? IgnoreListRequested;
    public event MessageTooLongHandler? MessageTooLong;
    public event MessageReplacedHandler? MessageReplaced;
    public event FocusChangedHandler? FocusChanged;

    //--- layout ---

    /// <summary>
    ///     Moves the input to <paramref name="rect" /> in its parent: the chat input of focused chat is a full-width line
    ///     (BRIG-216). The prompt and the text stay.
    /// </summary>
    public void Place(Rectangle rect)
    {
        X = rect.X;
        Y = rect.Y;

        if ((Width == rect.Width) && (Height == rect.Height))
            return;

        Width = rect.Width;
        Height = rect.Height;
        PrefixLabel.Height = rect.Height;
        TextBox.Height = rect.Height;
        UpdateLayout(PrefixLabel.Visible ? PrefixLabel.Text : string.Empty, PrefixLabel.ForegroundColor);
    }

    private void UpdateLayout(string prefix, Color color)
    {
        if (prefix.Length == 0)
        {
            PrefixLabel.Visible = false;
            TextBox.X = 0;
            TextBox.Width = Width;

            return;
        }

        //measure at the size the label itself is set to, not at a size fetched separately — those are the same thing
        //only if the two lookups agree, and ApplyTextStyle re-runs this whenever it changes the label
        var measured = TextRenderer.MeasureWidth(prefix, PrefixLabel.FontSize)
                       + PrefixLabel.PaddingLeft;

        //a prompt wider than the input keeps MIN_TEXT_WIDTH for the text box: the label tightens its letters, and its
        //clip trims the rest
        var prefixWidth = Math.Min(measured, Math.Max(0, Width - MIN_TEXT_WIDTH));
        PrefixLabel.ShrinkToFit = measured > prefixWidth;
        PrefixLabel.Text = prefix;
        PrefixLabel.ForegroundColor = color;
        PrefixLabel.Width = prefixWidth;
        PrefixLabel.Visible = true;

        TextBox.X = prefixWidth;
        TextBox.Width = Width - prefixWidth;
    }

    //the normal UI size, as the chat lines above the input draw (ChatLogView)
    private void ApplyTextStyle()
    {
        //the generation also changes with the window scale, which moves the measured width of the prefix at the same size
        if (!TextLaidOut.Changed)
            return;

        TextLaidOut.Mark();

        var size = FontEngine.Instance.UiSize;
        TextBox.FontSize = size;
        PrefixLabel.FontSize = size;

        //the prefix width was measured at the previous size; re-lay it out at the new one
        if (Mode != ChatMode.None)
            UpdateLayout(PrefixLabel.Text, PrefixLabel.ForegroundColor);
    }

    //--- focus methods ---

    //claim the sticky-chat registration for this box: New and the retail layouts each have a ChatInputControl, and construction
    //order must not decide which box popups treat as the protected chat input — the one actually being focused is the
    //real one
    private void ClaimRegistration()
    {
        if (InputDispatcher.Instance is { } dispatcher)
            dispatcher.ChatInputTextBox = TextBox;
    }

    private void FocusInternal(ChatMode mode, string prefix, Color color)
    {
        ClaimRegistration();

        //a switch from a prompt to a chat mode (a whisper from the aisling menu while a prompt is open) is also an exit
        //from the prompt, and the prompt's text is not chat
        if (Mode == ChatMode.Prompt)
        {
            RestoreFromPrompt();
            TextBox.ResetText(string.Empty);
        }

        Mode = mode;

        TextBox.MaxLength = MessageMaxLength;
        MessageHistoryIndex = -1;
        DraftMessage = string.Empty;
        UpdateLayout(prefix, color);
        TextBox.ForegroundColor = color;
        TextBox.IsFocused = true;
        FocusChanged?.Invoke(true);
    }

    public void Focus(string prefix, Color color)
    {
        ChatMode mode;

        if (prefix.EndsWithI("! "))
            mode = ChatMode.Shout;
        else if (prefix.StartsWithI("-> ") && prefix.EndsWithI(": "))
        {
            mode = ChatMode.WhisperMessage;
            WhisperTarget = prefix[3..^2];
        } else
            mode = ChatMode.Normal;

        FocusInternal(mode, prefix, color);
    }

    /// <summary>Starts a whisper to <paramref name="name" />: the prompt <c>-&gt; Name: </c>, ready for the message.</summary>
    public void FocusWhisperTo(string name) => Focus($"-> {name}: ", TextColors.Whisper);

    public void FocusWhisper()
    {
        WhisperHistoryIndex = 0;
        var defaultName = WhisperHistory.Count > 0 ? WhisperHistory[0] : string.Empty;
        FocusInternal(ChatMode.WhisperName, $"to [{defaultName}]? ", TextColors.Whisper);
    }

    public void FocusIgnore()
    {
        FocusInternal(ChatMode.IgnoreModeSelect, "a: add, d: delete, ?: see list>", TextColors.Default);
        TextBox.IsReadOnly = true;
    }

    public void ShowPrompt(string prefix, int maxLength, Action<string> onConfirm)
    {
        ClaimRegistration();
        PromptCallback = onConfirm;

        TextBox.MaxLength = maxLength;
        TextBox.FocusedBackgroundColor = Color.White;
        TextBox.BackgroundColor = Color.White;
        TextBox.ForegroundColor = Color.Black;

        Mode = ChatMode.Prompt;
        PrefixLabel.BackgroundColor = Color.White;
        UpdateLayout(prefix, Color.Black);
        TextBox.ResetText(string.Empty);
        TextBox.IsFocused = true;
        FocusChanged?.Invoke(true);
    }

    public void Unfocus()
    {
        //every exit from a prompt goes through Unfocus or FocusInternal, so the prompt's white background and short
        //MaxLength cannot stay on the chat box
        if (Mode == ChatMode.Prompt)
            RestoreFromPrompt();

        Mode = ChatMode.None;
        TextBox.MaxLength = MessageMaxLength;
        WhisperTarget = null;
        TextBox.IsReadOnly = false;
        TextBox.IsFocused = false;
        TextBox.ResetText(string.Empty);
        TextBox.ForegroundColor = Color.White;
        UpdateLayout(string.Empty, Color.White);

        //only release explicit focus we actually hold — when unfocusing because keyboard routing
        //moved elsewhere (self-heal path), clearing would steal focus from its rightful owner
        if (InputDispatcher.Instance is { } dispatcher && (dispatcher.ExplicitFocus == TextBox))
            dispatcher.ClearExplicitFocus();

        FocusChanged?.Invoke(false);
    }

    public void SetText(string text, int cursorPosition)
    {
        //the text goes in whole, also when it is longer than the box takes from the keys: a retail macro
        TextBox.Text = text;
        TextBox.CursorPosition = Math.Min(cursorPosition, TextBox.Text.Length);
        TextBox.ClearSelection();

        //message-history swap replaced the contents wholesale — drop undo so Ctrl+Z can't resurrect a prior draft
        TextBox.ResetUndoHistory();
        MessageReplaced?.Invoke();
    }

    private void RestoreFromPrompt()
    {
        PromptCallback = null;
        TextBox.MaxLength = MessageMaxLength;
        TextBox.FocusedBackgroundColor = FocusedBackground;
        TextBox.BackgroundColor = null;
        PrefixLabel.BackgroundColor = Color.Black;
    }

    //--- message history ---

    //bounded MRU shared by message and whisper history: newest first, dedup by move-to-front, oldest trimmed
    private static void AddMru(List<string> list, string entry, int max)
    {
        if (entry.Length == 0)
            return;

        list.Remove(entry);
        list.Insert(0, entry);

        if (list.Count > max)
            list.RemoveAt(list.Count - 1);
    }

    private void AddMessageHistory(string message) => AddMru(MessageHistory, message, MAX_MESSAGE_HISTORY);

    /// <summary>
    ///     Cycles the input through previously sent messages. Positive direction = older; stepping past the
    ///     newest entry restores whatever was typed before cycling began.
    /// </summary>
    private void CycleMessageHistory(int direction)
    {
        if (MessageHistory.Count == 0)
            return;

        var newIndex = Math.Clamp(MessageHistoryIndex + direction, -1, MessageHistory.Count - 1);

        if (newIndex == MessageHistoryIndex)
            return;

        //entering history preserves the in-progress draft
        if (MessageHistoryIndex < 0)
            DraftMessage = TextBox.Text;

        MessageHistoryIndex = newIndex;
        var text = newIndex < 0 ? DraftMessage : MessageHistory[newIndex];
        SetText(text, text.Length);
    }

    //--- whisper history ---

    private void AddWhisperTarget(string name) => AddMru(WhisperHistory, name, MAX_WHISPER_HISTORY);

    private void CycleWhisperTarget(int direction)
    {
        if ((WhisperHistory.Count == 0) || (Mode != ChatMode.WhisperName))
            return;

        WhisperHistoryIndex = (WhisperHistoryIndex + direction + WhisperHistory.Count) % WhisperHistory.Count;
        UpdateLayout($"to [{WhisperHistory[WhisperHistoryIndex]}]? ", TextBox.ForegroundColor);
    }

    private string GetBracketedWhisperTarget()
    {
        // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
        var prefix = PrefixLabel.Text ?? string.Empty;
        var start = prefix.IndexOf('[') + 1;
        var end = prefix.IndexOf(']');

        if ((start <= 0) || (end < start))
            return string.Empty;

        return prefix[start..end];
    }

    //--- input handling ---

    public override void OnMouseDown(MouseDownEvent e)
    {
        //clicking anywhere on the chat bar while it is active reclaims keyboard focus — the escape
        //hatch for a focus desync (dispatcher routing lost while the box still shows a caret). the
        //redundant-set path in UITextBox.IsFocused re-fires the dispatcher bridge even when the
        //box already believes it is focused.
        if ((e.Button == MouseButton.Left) && (Mode != ChatMode.None))
            TextBox.IsFocused = true;
    }

    public override void OnKeyDown(KeyDownEvent e)
    {
        if (e.Key == Keys.Enter)
        {
            //a held Enter acts once: a repeat would send the next text of the box
            if (!e.IsRepeat)
                HandleEnter();

            e.Handled = true;

            return;
        }

        if (e.Key == Keys.Escape)
        {
            HandleEscape();
            e.Handled = true;
        }
    }

    //a message that the wire would cut stays in the box, so the player loses no letter of it
    private bool IsTooLong(string message)
    {
        if (!IsMessage)
            return false;

        //a paste can be longer than the box takes, and an ellipsis goes as three characters
        var excess = WireText.ExcessOf(message, WireText.MESSAGE_MAX);

        if (excess <= 0)
            return false;

        RefusedMessage = TextBox.Text;
        MessageTooLong?.Invoke(excess, message.Contains('…'), TextBox.IsPasteFull);

        return true;
    }

    //an edit that makes the refused message fit ends its notice
    private void CheckRefusedMessage()
    {
        if ((RefusedMessage is null) || (RefusedMessage == TextBox.Text))
            return;

        if (WireText.ExcessOf(TextBox.Text.Trim(), WireText.MESSAGE_MAX) > 0)
        {
            RefusedMessage = TextBox.Text;

            return;
        }

        RefusedMessage = null;
        MessageReplaced?.Invoke();
    }

    private void HandleEnter()
    {
        var message = TextBox.Text.Trim();

        if (IsTooLong(message))
            return;

        switch (Mode)
        {
            case ChatMode.Normal:
                AddMessageHistory(message);
                MessageSent?.Invoke(message);
                Unfocus();

                break;

            case ChatMode.Shout:
                AddMessageHistory(message);
                ShoutSent?.Invoke(message);
                Unfocus();

                break;

            case ChatMode.IgnoreModeSelect:
                Unfocus();

                break;

            case ChatMode.IgnoreAdd:
                if (message.Length > 0)
                    IgnoreAdded?.Invoke(message);

                Unfocus();

                break;

            case ChatMode.IgnoreRemove:
                if (message.Length > 0)
                    IgnoreRemoved?.Invoke(message);

                Unfocus();

                break;

            case ChatMode.WhisperName:
                var targetName = message.Length > 0 ? message : GetBracketedWhisperTarget();

                if (targetName.Length > 0)
                {
                    WhisperTarget = targetName;
                    Mode = ChatMode.WhisperMessage;
                    UpdateLayout($"-> {targetName}: ", TextBox.ForegroundColor);
                    TextBox.ResetText(string.Empty);
                }

                break;

            case ChatMode.WhisperMessage:
                if (WhisperTarget is not null)
                {
                    AddMessageHistory(message);
                    AddWhisperTarget(WhisperTarget);
                    WhisperSent?.Invoke(WhisperTarget, message);
                }

                Unfocus();

                break;

            case ChatMode.Prompt:
                var callback = PromptCallback;
                var text = TextBox.Text;
                Unfocus();
                callback?.Invoke(text);

                break;
        }
    }

    private void HandleEscape() => Unfocus();

    public override void OnTextInput(TextInputEvent e)
    {
        if (Mode != ChatMode.IgnoreModeSelect)
            return;

        switch (e.Character)
        {
            case 'a' or 'A':
                Mode = ChatMode.IgnoreAdd;
                TextBox.IsReadOnly = false;
                UpdateLayout("ID of people you wish to reject whisper >", TextBox.ForegroundColor);
                TextBox.ResetText(string.Empty);
                e.Handled = true;

                break;

            case 'd' or 'D':
                Mode = ChatMode.IgnoreRemove;
                TextBox.IsReadOnly = false;
                UpdateLayout("ID of people you wish to cancel rejection of whisper >", TextBox.ForegroundColor);
                TextBox.ResetText(string.Empty);
                e.Handled = true;

                break;

            case '?':
                IgnoreListRequested?.Invoke();
                Unfocus();
                e.Handled = true;

                break;

            default:
                e.Handled = true;

                break;
        }
    }

    /// <summary>True while the host draws the input itself, after its other children (the new HUD, over its panels).</summary>
    internal bool HoldDraw { get; set; }

    public override void Draw(SpriteBatch spriteBatch)
    {
        if (!HoldDraw)
            base.Draw(spriteBatch);
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        ApplyTextStyle();
        CheckRefusedMessage();

        //self-heal a focus desync: the bar renders active (Mode set) but the box lost focus without
        //going through Unfocus. The bar is hit-invisible while unfocused (by design — idle clicks
        //fall through to the world), so no click can ever repair this state; the control must.
        if ((Mode != ChatMode.None) && !TextBox.IsFocused)
        {
            //keyboard genuinely owned elsewhere (another textbox, or a panel holding explicit
            //focus): stop pretending to be active. Otherwise nothing owns it — reclaim.
            if ((UITextBox.CurrentlyFocused is not null) || (InputDispatcher.Instance?.ExplicitFocus is not null))
                Unfocus();
            else
                TextBox.IsFocused = true;
        }

        if (!IsFocused)
            return;

        switch (Mode)
        {
            case ChatMode.WhisperName:
                if (InputBuffer.WasKeyPressed(Keys.Up))
                    CycleWhisperTarget(1);
                else if (InputBuffer.WasKeyPressed(Keys.Down))
                    CycleWhisperTarget(-1);

                break;

            case ChatMode.Normal or ChatMode.Shout or ChatMode.WhisperMessage:
                if (InputBuffer.WasKeyPressed(Keys.Up))
                    CycleMessageHistory(1);
                else if (InputBuffer.WasKeyPressed(Keys.Down))
                    CycleMessageHistory(-1);

                break;
        }
    }
}