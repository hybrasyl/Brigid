namespace Brigid.Controls.World.Popups;

/// <summary>What the gold of a <see cref="GoldAmountControl" /> is for. The title and the question name it.</summary>
public enum GoldAction
{
    /// <summary>A drop on the ground or on an entity.</summary>
    Drop,

    /// <summary>Gold to put in the open exchange.</summary>
    Trade,

    /// <summary>Gold to put in the vault of an NPC: the answer to the NPC's text entry.</summary>
    Deposit,

    /// <summary>Gold to take from the vault of an NPC: the answer to the NPC's text entry.</summary>
    Withdraw
}

/// <summary>
///     The Gold modal (BRIG-122, the layout of BRIG-203): one prompt for each <see cref="GoldAction" />, whose title and
///     question name the action ("Trade Gold", "Trade how much gold?"). It keeps the target, so that the caller only shows
///     it and handles <see cref="AmountPromptPanel.OnConfirm" />. A deposit or a withdraw answers an NPC's text entry
///     (<see cref="ShowForNpc" />), and its question is the NPC's text, which gives the gold in the vault.
/// </summary>
public sealed class GoldAmountControl : AmountPromptPanel
{
    private const int MAX_DIGITS = 10;

    public GoldAmountControl()
        : base("goldamount", TitleOf(GoldAction.Drop), QuestionOf(GoldAction.Drop), MAX_DIGITS) { }

    /// <summary>What the gold is for.</summary>
    public GoldAction Action { get; private set; }

    /// <summary>True when the gold goes into the open exchange, not onto the ground or an entity.</summary>
    public bool ForExchange => Action == GoldAction.Trade;

    /// <summary>The entity to drop the gold on, or null to drop it on the ground.</summary>
    public uint? TargetEntityId { get; private set; }

    public int TargetTileX { get; private set; }
    public int TargetTileY { get; private set; }

    private static string TitleOf(GoldAction action) => $"{action} Gold";

    private static string QuestionOf(GoldAction action) => $"{action} how much gold?";

    /// <summary>Shows the prompt for a drop on <paramref name="entityId" />, or on the tile when the entity is null.</summary>
    public void ShowForTarget(uint? entityId, int tileX, int tileY)
    {
        Open(GoldAction.Drop);
        TargetEntityId = entityId;
        TargetTileX = tileX;
        TargetTileY = tileY;
        Show();
    }

    /// <summary>Shows the prompt for gold to put in the open exchange.</summary>
    public void ShowForExchange()
    {
        Open(GoldAction.Trade);
        Show();
    }

    /// <summary>
    ///     Shows the prompt for an NPC's text entry: <paramref name="action" /> is <see cref="GoldAction.Deposit" /> or
    ///     <see cref="GoldAction.Withdraw" />. The question is <paramref name="question" />, the NPC's text, or the question of
    ///     the action when the NPC gives none.
    /// </summary>
    public void ShowForNpc(GoldAction action, string? question)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(action is GoldAction.Deposit or GoldAction.Withdraw, true);
        Open(action);

        if (!string.IsNullOrWhiteSpace(question))
            SetText(TitleOf(action), question);

        Show();
    }

    private void Open(GoldAction action)
    {
        Action = action;
        TargetEntityId = null;
        TargetTileX = 0;
        TargetTileY = 0;
        SetText(TitleOf(action), QuestionOf(action));
    }
}
