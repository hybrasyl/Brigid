#region
using Brigid.Controls.Components;
using Brigid.Rendering;
using Brigid.ViewModel;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Hud.Main;

/// <summary>
///     The newest message of a chat tab on one line, in its colour, for the bar of the hidden chat box (BRIG-230). A message
///     wider than the line ends in an ellipsis. It takes no mouse.
/// </summary>
internal sealed class ChatNewestLine : UILabel
{
    private readonly FontGenerationStamp Fitted = new();
    private readonly Chat Log;
    private bool Dirty = true;
    private int FittedWidth = -1;

    //the log removes its oldest entries at its limit, and tells no one: a tab with few messages can lose the one that shows
    private long? ShownSequence;
    private ChatTab Tab = ChatTab.Chat;

    public ChatNewestLine(Chat log)
    {
        Name = "newest_line";
        PaddingLeft = 0;
        PaddingRight = 0;
        PaddingTop = 0;
        PaddingBottom = 0;
        VerticalAlignment = VerticalAlignment.Center;
        ShrinkToFit = false;
        IsHitTestVisible = false;
        Log = log;
        Log.EntryAdded += OnEntryAdded;
        Log.Cleared += Invalidate;
    }

    /// <summary>Shows the newest message of <paramref name="tab" />.</summary>
    public void ShowTab(ChatTab tab)
    {
        Tab = tab;
        Dirty = true;
    }

    public override void Update(GameTime gameTime)
    {
        if (!Visible)
            return;

        base.Update(gameTime);
        Refresh();
    }

    /// <summary>Brings the text up to date after a change of the log, the tab, the width or the face.</summary>
    internal void Refresh()
    {
        if (!Dirty && !Fitted.Changed && (FittedWidth == Width) && !(ShownSequence < Log.FirstSequence))
            return;

        Dirty = false;
        Fitted.Mark();
        FittedWidth = Width;
        ShownSequence = null;

        for (var i = Log.Entries.Count - 1; i >= 0; i--)
            if (Tab.Shows(Log.Entries[i]))
            {
                var entry = Log.Entries[i];
                ShownSequence = Log.FirstSequence + i;
                ForegroundColor = entry.Color;
                Text = TextRenderer.FitWithEllipsis(entry.Text.ReplaceLineEndings(" "), Width, MeasureText);

                return;
            }

        Text = string.Empty;
    }

    public override void Dispose()
    {
        Log.EntryAdded -= OnEntryAdded;
        Log.Cleared -= Invalidate;

        base.Dispose();
    }

    private void OnEntryAdded(ChatEntry entry) => Dirty |= Tab.Shows(entry);

    private void Invalidate() => Dirty = true;
}
