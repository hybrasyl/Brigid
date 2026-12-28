#region
using Brigid.Controls.Generic;
using Brigid.Rendering;
using Microsoft.Xna.Framework;
#endregion

namespace Brigid.Controls.World.Popups.Dialog;

/// <summary>
///     The places of the NPC dialogue of the retail layouts (BRIG-156 E4), on the screen, from the retail wireframe and the
///     control files <c>lnpcd</c>, <c>lnpcd2</c> and <c>lnpcd4</c>. The panels end at the top of the frame
///     (<see cref="FRAME_TOP" />).
/// </summary>
internal static class RetailDialogueLayout
{
    public const int FRAME_TOP = 372;

    /// <summary>The frame, over the bottom area of the HUD.</summary>
    public static readonly Rectangle Frame = new(0, FRAME_TOP, ChaosGame.VIRTUAL_WIDTH, ChaosGame.VIRTUAL_HEIGHT - FRAME_TOP);

    public static readonly Rectangle Name = new(20, 382, 388, 16);

    /// <summary>Four lines, so no part of a fifth line shows.</summary>
    public static readonly Rectangle Text = new(26, 400, 580, 4 * TextRenderer.CHAR_HEIGHT);

    public static readonly Rectangle ScrollUp = new(606, 400, 11, 12);
    public static readonly Rectangle ScrollDown = new(606, 437, 11, 12);

    private const int BUTTON_WIDTH = 61;

    //the middle of the retail buttons, which are 22 px high
    private const int BUTTON_Y = 452;

    public static readonly Rectangle Previous = new(20, BUTTON_Y, BUTTON_WIDTH, ButtonTiers.NORMAL);
    public static readonly Rectangle Next = new(84, BUTTON_Y, BUTTON_WIDTH, ButtonTiers.NORMAL);
    public static readonly Rectangle Top = new(495, BUTTON_Y, BUTTON_WIDTH, ButtonTiers.NORMAL);
    public static readonly Rectangle Close = new(559, BUTTON_Y, BUTTON_WIDTH, ButtonTiers.NORMAL);

    /// <summary>The box of a sprite portrait.</summary>
    public static readonly Rectangle Portrait = new(0, 254, 132, 118);

    /// <summary>The place of an illustration: its own size, at the left, on the frame. One that is too high becomes smaller.</summary>
    public static Rectangle IllustrationOf(Point image)
    {
        if ((image.X <= 0) || (image.Y <= 0))
            return Rectangle.Empty;

        var height = Math.Min(image.Y, FRAME_TOP);
        var width = Math.Max(1, image.X * height / image.Y);

        return new Rectangle(0, FRAME_TOP - height, width, height);
    }

    // ── The options ──

    /// <summary>The distance of two options, and the height of the row that takes the click.</summary>
    public const int OPTION_PITCH = 18;

    private const int OPTIONS_SIDE = 20;
    private const int OPTIONS_PAD = 8;
    private const int OPTIONS_MIN_WIDTH = 225;

    //a long option goes over the portrait
    private const int OPTIONS_MAX_WIDTH = ChaosGame.VIRTUAL_WIDTH;

    /// <summary>The most options that show at once; more options scroll.</summary>
    public const int OPTIONS_MAX_ROWS = (FRAME_TOP - 2 * OPTIONS_PAD) / OPTION_PITCH;

    /// <summary>
    ///     The options panel for <paramref name="count" /> options whose widest row is <paramref name="rowWidth" /> px: it fits
    ///     them, ends at the right of the screen, and grows up from the frame.
    /// </summary>
    public static Rectangle OptionsOf(int count, int rowWidth)
    {
        var width = Math.Clamp(rowWidth + 2 * OPTIONS_SIDE, OPTIONS_MIN_WIDTH, OPTIONS_MAX_WIDTH);
        var height = 2 * OPTIONS_PAD + Math.Clamp(count, 1, OPTIONS_MAX_ROWS) * OPTION_PITCH;

        return new Rectangle(ChaosGame.VIRTUAL_WIDTH - width, FRAME_TOP - height, width, height);
    }

    /// <summary>The row <paramref name="index" /> in an options panel <paramref name="panelWidth" /> px wide.</summary>
    public static Rectangle OptionAt(int index, int panelWidth)
        => new(OPTIONS_SIDE, OPTIONS_PAD + index * OPTION_PITCH, panelWidth - 2 * OPTIONS_SIDE, OPTION_PITCH);

    /// <summary>The slim scroll bar in an options panel of <paramref name="panel" />'s size.</summary>
    public static Rectangle OptionsBar(Rectangle panel)
        => new(panel.Width - 6 - SCROLL_WIDTH, OPTIONS_PAD, SCROLL_WIDTH, panel.Height - 2 * OPTIONS_PAD);

    // ── The list ──

    public const int SCROLL_WIDTH = 8;
    public const int LIST_COLUMNS = 2;
    public const int LIST_ROWS = 5;

    private const int LIST_ROW_HEIGHT = 32;
    private const int LIST_COLUMN_PITCH = 190;
    private const int LIST_ENTRY_WIDTH = 188;

    public static readonly Rectangle List = new(214, 178, 426, 194);

    /// <summary>The entry <paramref name="index" /> of those that show, in the list panel: across each row.</summary>
    public static Rectangle EntryAt(int index)
        => new(
            15 + index % LIST_COLUMNS * LIST_COLUMN_PITCH,
            6 + index / LIST_COLUMNS * LIST_ROW_HEIGHT,
            LIST_ENTRY_WIDTH,
            LIST_ROW_HEIGHT);

    public static readonly Rectangle ListBar = new(405, 6, SCROLL_WIDTH, LIST_ROWS * LIST_ROW_HEIGHT);
    public static readonly Rectangle ListOk = InPanel(List);

    // ── The entry ──

    public static readonly Rectangle Entry = new(214, 270, 426, 102);

    //in the entry panel
    public static readonly Rectangle Caption = new(23, 12, 380, 16);
    public static readonly Rectangle Field = new(23, 30, 380, 20);
    public static readonly Rectangle Epilog = new(23, 52, 380, 16);

    /// <summary>The ID and the password take the place of the caption, the field and the epilog.</summary>
    public static readonly Rectangle ProtectedFields = new(23, 20, 380, DialogueProtectedPrompt.HEIGHT);

    public static readonly Rectangle EntryOk = InPanel(Entry);

    //the OK button is at one place of the screen in each panel
    private static Rectangle InPanel(Rectangle panel) => new(559 - panel.X, 349 - panel.Y, BUTTON_WIDTH, ButtonTiers.NORMAL);

    // ── The notice ──

    private const int NOTICE_HEIGHT = 22;
    private const int NOTICE_GAP = 4;

    /// <summary>The notice of a pick with no answer, over a panel whose top is <paramref name="panelTop" />.</summary>
    public static Rectangle NoticeOver(int panelTop, int textWidth)
    {
        var width = Math.Min(textWidth + 2 * OPTIONS_PAD, ChaosGame.VIRTUAL_WIDTH);

        return new Rectangle(ChaosGame.VIRTUAL_WIDTH - width, Math.Max(0, panelTop - NOTICE_GAP - NOTICE_HEIGHT), width, NOTICE_HEIGHT);
    }
}
