using Game.Foundation.Abstractions;
using Game.Core.Duel;
using Game.Foundation.Engine;

namespace Game.Application;

/// <summary>
/// 卡牌对决的统一宿主流程（roadmap Step 8 第二玩法切片）：
/// 经 Step 7 的生命周期 contract 启动、分发命令、保存、恢复与结束；
/// 快照经 <see cref="Game.Core.Persistence.CardDuelStateOwner"/> 进入存档（RunFeatureStates）。
/// </summary>
public sealed class CardDuelService
{
    private readonly GameSession _session;
    private readonly IRandomService _random;
    private CardDuelActivity? _active;
    private bool _restoreRequired;

    public CardDuelService(GameSession session, IRandomService? random = null)
    {
        _session = session;
        _random = random ?? SystemRandomService.Instance;
        // 以已有快照构造会话（例如从读档状态直接装配）同样要求先显式恢复。
        _restoreRequired = session.State.CardDuel is not null;
    }

    /// <summary>当前活动（未开始/进行中/已结束），无活动时为 null。</summary>
    public CardDuelActivity? Active => _active;

    /// <summary>开始新一局。已有未完成活动时拒绝（结构化）。</summary>
    public CardDuelActivity StartDuel(string? activityId = null) =>
        StartDuelWithDeck(deckCards: null, activityId);

    /// <summary>以指定牌组构成开始一局（内容驱动；确定性场景与第二包内容使用同一入口）。</summary>
    public CardDuelActivity StartDuelWithDeck(IReadOnlyList<int>? deckCards, string? activityId = null)
    {
        EnsureRestoreNotRequired();
        return StartDuelWithActivity(new CardDuelActivity(_random, activityId, deckCards: deckCards));
    }

    /// <summary>
    /// 启动一个已构建的活动（第二游戏包经 <c>CardDuelGamePackage.CreateActivity</c> 构建）。
    /// 读档后必须先 <see cref="RestoreDuel"/>，否则拒绝新的启动以免覆盖待恢复快照。
    /// </summary>
    public CardDuelActivity StartDuelWithActivity(CardDuelActivity activity)
    {
        ArgumentNullException.ThrowIfNull(activity);
        EnsureRestoreNotRequired();
        if (_active is { Phase: GameplayActivityPhase.Running or GameplayActivityPhase.Paused })
        {
            throw new InvalidOperationException(
                "[card_duel_already_active] A card duel is already in progress; finish or cancel it first.");
        }

        try
        {
            activity.Start();
        }
        catch
        {
            // 启动钩子失败（活动已进入 Failed 终态）：绝不把半启动/失败活动写成可恢复快照。
            // 仅保留 Failed 活动供宿主读取 Failure；非法转换（活动仍 Running）不归本服务所有。
            _active = activity.Phase == GameplayActivityPhase.Failed ? activity : null;
            _session.State.SetCardDuel(null);
            throw;
        }

        _active = activity;
        _session.State.SetCardDuel(activity.State);
        return activity;
    }

    /// <summary>分发命令到当前活动，并把局面同步到会话状态（存档随取）。</summary>
    public GameplayCommandResult Dispatch(CardDuelCommand command, GameplayActivityToken? expectedToken = null)
    {
        EnsureRestoreNotRequired();
        var activity = RequireActive();
        GameplayCommandResult result;
        try
        {
            result = activity.Dispatch(command, expectedToken);
        }
        catch
        {
            // 分发/完成钩子抛异常时，内存局面可能已部分变化：清除快照，避免下次存档保存半成品。
            _session.State.SetCardDuel(null);
            throw;
        }

        if (activity.Phase is GameplayActivityPhase.Completed or GameplayActivityPhase.Failed)
        {
            // 玩法已收口：清除进行中快照（结果经活动投影读取，失败事实经 Failure 读取）。
            _session.State.SetCardDuel(null);
        }
        else if (result.Accepted)
        {
            _session.State.SetCardDuel(activity.State);
        }
        // 结构化拒绝（含 stale token / 牌库不足）不写回任何部分状态。

        return result;
    }

    /// <summary>取消当前局（不产生结果），清除进行中快照。</summary>
    public void CancelDuel()
    {
        EnsureRestoreNotRequired();
        var activity = RequireActive();
        try
        {
            activity.Cancel();
        }
        catch
        {
            _session.State.SetCardDuel(null);
            throw;
        }

        _session.State.SetCardDuel(null);
    }

    /// <summary>
    /// 读档后恢复进行中的卡局（局面来自 GameState.CardDuel）。
    /// 每次恢复使用新的 generation 活动 ID，旧活动的令牌必然过期。
    /// 若快照已是 Resolved（历史/异常中断留下的终局局面），恢复后显式 Complete 收口生命周期。
    /// </summary>
    public CardDuelActivity? RestoreDuel()
    {
        if (_active is { Phase: GameplayActivityPhase.Running or GameplayActivityPhase.Paused })
        {
            throw new InvalidOperationException(
                "[card_duel_restore_while_active] A card duel is already running; " +
                "finish or cancel it before restoring another duel.");
        }

        var snapshot = _session.State.CardDuel;
        _restoreRequired = false;
        if (snapshot is null)
        {
            // 只有在没有进行中活动时才允许清空；Running/Paused 已在上方拒绝，
            // 不会用 null 快照丢弃仍可执行的旧活动。
            _active = null;
            return null;
        }

        // 跨会话/跨进程也必须唯一：同一存档在两个会话中恢复不能共享 activity id。
        _active = CardDuelActivity.Resume(snapshot, $"card_duel_restored_{Guid.NewGuid():N}");
        try
        {
            _active.Start();
            if (_active.State?.Phase == CardDuelPhase.Resolved)
            {
                _active.Complete();
            }
        }
        catch
        {
            // 恢复/完成失败不保留待恢复快照，避免反复恢复出同一个坏局面。
            _session.State.SetCardDuel(null);
            throw;
        }

        if (_active.Phase == GameplayActivityPhase.Completed)
        {
            _session.State.SetCardDuel(null);
        }

        return _active;
    }

    /// <summary>
    /// 会话状态被整体替换（读档/换局）时由 <see cref="GameSession.ReplaceState"/> 调用。
    /// 旧的 active 活动继续持有旧状态引用，必须丢弃；有快照时要求显式恢复。
    /// </summary>
    public void OnStateReplaced()
    {
        _active = null;
        _restoreRequired = _session.State.CardDuel is not null;
    }

    private void EnsureRestoreNotRequired()
    {
        if (_restoreRequired)
        {
            throw new InvalidOperationException(
                "[card_duel_restore_required] The session state was replaced with an in-progress card duel " +
                "snapshot; call RestoreDuel() before dispatching or starting another duel.");
        }
    }

    private CardDuelActivity RequireActive() =>
        _active ?? throw new InvalidOperationException(
            "[card_duel_not_active] No card duel activity is running; start one first.");
}
