using Game.Core.Model;
using Game.Core.Definitions;

namespace Game.Application;

public sealed record BattleCompletionPreview(
    bool IsCompleted,
    string Outcome)
{
    public bool IsWin => string.Equals(Outcome, BattleResultProjectionOutcomes.Win, StringComparison.Ordinal);

    public BattleCompletionPreview(
        bool IsCompleted,
        bool IsWin)
        : this(IsCompleted, IsWin ? BattleResultProjectionOutcomes.Win : BattleResultProjectionOutcomes.Lose)
    {
    }
}

/// <summary>
/// 结算结果的可用性语义。Settlement 为 null 时，调用方必须结合本状态区分：
/// 非胜利没有结算 vs. 历史已结算但本地没有可重放的奖励快照。
/// </summary>
public enum BattleCompletionSettlementStatus
{
    /// <summary>非胜利结果（或不存在胜利结算），Settlement 为 null 表示本来就没有结算。</summary>
    NotApplicable = 0,

    /// <summary>Settlement 是完整、可重放的胜利结算快照。</summary>
    Replayable = 1,

    /// <summary>
    /// 历史里已存在该 RunId 的完成记录，奖励已按历史结算完成；本地日志没有奖励快照，
    /// 因此 Settlement 为 null。该状态明确表示“不可重放、不得再次发奖”，不是“没有奖励”。
    /// </summary>
    SettledByHistory = 2,
}

public sealed record BattleCompletionResult(
    string Outcome,
    OrdinaryBattleVictorySettlement? Settlement,
    BattleHistoryEntry? HistoryEntry = null)
{
    public bool IsWin => string.Equals(Outcome, BattleResultProjectionOutcomes.Win, StringComparison.Ordinal);

    /// <summary>
    /// true 表示本次结果是通过“历史已存在、本地结算日志缺失/无奖励快照”认领的；
    /// 此时 Settlement 只能为 null，且调用方不得再调用 ApplyOrdinaryVictorySettlement 补发奖励。
    /// </summary>
    public bool SettlementAdoptedFromHistory { get; init; }

    public BattleCompletionSettlementStatus SettlementStatus =>
        Settlement is not null
            ? BattleCompletionSettlementStatus.Replayable
            : SettlementAdoptedFromHistory && IsWin
                ? BattleCompletionSettlementStatus.SettledByHistory
                : BattleCompletionSettlementStatus.NotApplicable;

    public BattleCompletionResult(
        bool IsWin,
        OrdinaryBattleVictorySettlement? Settlement,
        BattleHistoryEntry? HistoryEntry = null)
        : this(IsWin ? BattleResultProjectionOutcomes.Win : BattleResultProjectionOutcomes.Lose, Settlement, HistoryEntry)
    {
    }
}
