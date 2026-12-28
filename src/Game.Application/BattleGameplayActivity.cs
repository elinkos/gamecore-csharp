using Game.Foundation.Abstractions;
using Game.Core.Battle;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Model.Skills;

namespace Game.Application;

/// <summary>战斗活动的命令类别：宿主与活动之间的契约词汇（映射到 BattleEngine 现有命令）。</summary>
public static class BattleActivityCommandKinds
{
    public const string AdvanceTimeline = "advance_timeline";
    public const string BeginAction = "begin_action";
    public const string MoveTo = "move";
    public const string RollbackMove = "rollback_move";
    public const string Rest = "rest";
    public const string Wait = "wait";
    public const string Guard = "guard";
    public const string EndAction = "end_action";
    public const string CastSkill = "cast_skill";
    public const string SelectReaction = "select_reaction";
    public const string Retreat = "retreat";
    public const string InteractBattleObject = "interact_battle_object";
    public const string Surrender = "surrender";
    public const string UseItem = "use_item";
    public const string PlanAiTurn = "plan_ai_turn";
    public const string ExecuteAiMove = "execute_ai_move";
    public const string ExecuteAiMainAction = "execute_ai_main_action";
}

/// <summary>战斗活动的命令模型（映射到 <see cref="BattleEngine"/> 的现有命令 API）。</summary>
public sealed record BattleActivityCommand(
    string Kind,
    string UnitId,
    SkillInstance? Skill = null,
    GridPosition? Target = null,
    string? ReactionId = null,
    string? BattleObjectId = null,
    InventoryEntry? Item = null,
    string? TargetUnitId = null,
    BattleAiDecision? AiDecision = null) : IGameplayCommand;

/// <summary>战斗活动的结果快照（结果投影负载）。</summary>
public sealed record BattleActivitySnapshot(
    string ActivityId,
    BattleState? State,
    BattleCompletionResult? Completion,
    GameplayActivityPhase Phase)
{
    public bool IsCompleted => Phase == GameplayActivityPhase.Completed;
}

/// <summary>
/// 现有战斗对玩法生命周期 contract 的适配，并且是生产战斗的唯一结算入口：
/// 命令桥接 <see cref="BattleEngine"/> 的现有 API，完成结算桥接
/// <see cref="BattleService.CompleteBattle"/>；不改变战斗内部状态模型。
/// Godot <c>BattleScreen</c> 通过 <c>BattleEngineFactory</c> 创建本活动并只通过
/// <see cref="GameplayActivity.Complete"/> 触发结算；结算幂等由 BattleService 的
/// RunId 本地结算日志保证。战斗进行中不可存档（SavePolicy=CannotSave）。
/// </summary>
public sealed class BattleGameplayActivity : GameplayActivity, IGameplayResultProjection<BattleActivitySnapshot>
{
    private readonly BattleService _battleService;
    private readonly BattleEngine _engine;
    private readonly SpecialBattleRequest _request;
    private readonly BattleItemUseService? _itemUseService;
    private readonly BattleAiTurnService? _aiTurnService;

    private BattleState? _state;
    private BattleCompletionResult? _completion;

    public BattleGameplayActivity(
        BattleService battleService,
        BattleEngine engine,
        SpecialBattleRequest request,
        string? activityId = null,
        BattleItemUseService? itemUseService = null,
        BattleAiTurnService? aiTurnService = null)
        : base(ResolveActivityId(activityId, request), GameplayActivitySavePolicy.CannotSave)
    {
        _battleService = battleService ?? throw new ArgumentNullException(nameof(battleService));
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _itemUseService = itemUseService;
        _aiTurnService = aiTurnService;
        ArgumentNullException.ThrowIfNull(request);
        var runId = request.RunId?.Trim();
        _request = string.IsNullOrWhiteSpace(runId)
            ? request with { RunId = battleService.CreateRunId() }
            : request with { RunId = runId };
    }

    private static string ResolveActivityId(string? activityId, SpecialBattleRequest? request) =>
        activityId ?? (string.IsNullOrWhiteSpace(request?.RunId)
            ? $"battle:{Guid.NewGuid():N}"
            : $"battle:{request!.RunId}");

    public BattleState? State => _state;

    /// <summary>活动持有的引擎只供同一次战斗内的查询/AI 规划使用；生命周期与结算仍由本活动负责。</summary>
    public BattleEngine Engine => _engine;

    public BattleActivitySnapshot ProjectResult() =>
        new(ActivityId, _state, _completion, Phase);

    protected override void OnStarted() =>
        _state = _battleService.BuildBattleState(_request);

    protected override void OnCompleted()
    {
        // 正常完成：走既有结算（历史/战报/投影由 BattleService 负责）。
        // 胜负不硬编码：按引擎/评估器的真实终局推导（见 ResolveOutcome），
        // 经 CompleteBattle 的字符串 outcome 重载进入既有 win/lose/timeout/retreat 结算路径。
        // 基类只在本次钩子成功返回后才提交 Completed；若结算抛异常，活动转 Failed 且不自动重试。
        // BattleService 的 RunId 本地结算日志会记录已完成的副作用阶段，重试/读档恢复只补齐缺失阶段。
        var state = _state ?? throw new InvalidOperationException("Battle activity has no state.");
        _completion = _battleService.CompleteBattle(state, _request, ResolveOutcome(state));
    }

    /// <summary>
    /// Complete 时的胜负推导，与引擎自动终局（<see cref="BattleEngine"/> 在动作结束后经
    /// <see cref="BattleCompletionEvaluator"/> + <see cref="BattleState.TryEnd"/>）和真实宿主流程
    /// （BattleFlowOrchestrator → <see cref="BattleService.EvaluateCompletion"/>）同源：
    /// 1) 引擎已终局（投降=lose、胜负条件达成、超时等）→ <see cref="BattleState.Outcome"/>；
    /// 2) 未终局但完成定义的胜负/超时条件已满足 → 同一评估器判定；
    /// 3) 仅一方存活 → 按存活方定胜负（与 EvaluateCompletion 的存活回退一致）；
    /// 4) 双方存活且无任何终局条件 → 拒绝提前完成，不产生任何结算副作用。
    /// </summary>
    private static string ResolveOutcome(BattleState state)
    {
        if (state.IsEnded && state.Outcome is { } endedOutcome)
        {
            return endedOutcome;
        }

        if (state.Completion is { } completion)
        {
            var evaluation = BattleCompletionEvaluator.Evaluate(completion, state, state.PlayerTeam);
            if (evaluation.IsCompleted)
            {
                return evaluation.Outcome;
            }
        }

        var playerAlive = state.Units.Any(unit => unit.Team == state.PlayerTeam && unit.IsAlive);
        var enemyAlive = state.Units.Any(unit => unit.Team != state.PlayerTeam && unit.IsAlive);
        if (!playerAlive || !enemyAlive)
        {
            return playerAlive
                ? BattleResultProjectionOutcomes.Win
                : BattleResultProjectionOutcomes.Lose;
        }

        throw new InvalidOperationException(
            "[battle_activity_not_completed] Battle activity cannot complete while both sides " +
            "still have living units and no completion condition is met.");
    }

    protected override GameplayCommandResult DispatchCore(IGameplayCommand command)
    {
        if (_state is null)
        {
            return new GameplayCommandResult(
                false,
                GameplayCommandResult.RejectionNotAcceptingCommands,
                Token);
        }

        if (command is not BattleActivityCommand battleCommand)
        {
            return new GameplayCommandResult(
                false,
                GameplayCommandResult.RejectionUnknownCommand,
                Token);
        }

        if (battleCommand.Kind == BattleActivityCommandKinds.PlanAiTurn)
        {
            if (_aiTurnService is null)
            {
                return new GameplayCommandResult(
                    false,
                    "battle_ai_service_unavailable",
                    Token);
            }

            return new GameplayCommandResult(
                true,
                null,
                Token,
                _aiTurnService.PlanTurn(_state, _engine, battleCommand.UnitId));
        }

        if (battleCommand.Kind is BattleActivityCommandKinds.ExecuteAiMove or
            BattleActivityCommandKinds.ExecuteAiMainAction)
        {
            if (_aiTurnService is null || battleCommand.AiDecision is null)
            {
                return new GameplayCommandResult(
                    false,
                    "battle_ai_service_unavailable",
                    Token);
            }

            object? execution = battleCommand.Kind == BattleActivityCommandKinds.ExecuteAiMove
                ? _aiTurnService.ExecutePlannedMove(_state, _engine, battleCommand.AiDecision)
                : _aiTurnService.ExecutePlannedMainAction(_state, _engine, battleCommand.AiDecision);
            return new GameplayCommandResult(true, null, Token, execution);
        }

        var actionResult = battleCommand.Kind switch
        {
            BattleActivityCommandKinds.AdvanceTimeline => TimelineAdvanced(
                _engine.AdvanceUntilNextAction(_state)),
            BattleActivityCommandKinds.BeginAction => StartedAction(_engine.BeginAction(_state, battleCommand.UnitId)),
            BattleActivityCommandKinds.MoveTo when battleCommand.Target is { } destination =>
                _engine.MoveTo(_state, battleCommand.UnitId, destination),
            BattleActivityCommandKinds.RollbackMove => _engine.RollbackMove(_state, battleCommand.UnitId),
            BattleActivityCommandKinds.Rest => _engine.Rest(_state, battleCommand.UnitId),
            BattleActivityCommandKinds.Wait => _engine.Wait(_state, battleCommand.UnitId),
            BattleActivityCommandKinds.Guard => _engine.Guard(_state, battleCommand.UnitId),
            BattleActivityCommandKinds.EndAction => _engine.EndAction(_state, battleCommand.UnitId),
            BattleActivityCommandKinds.CastSkill when battleCommand.Skill is { } skill && battleCommand.Target is { } target =>
                _engine.CastSkill(_state, battleCommand.UnitId, skill, target),
            BattleActivityCommandKinds.SelectReaction when !string.IsNullOrWhiteSpace(battleCommand.ReactionId) =>
                _engine.SelectReaction(_state, battleCommand.UnitId, battleCommand.ReactionId),
            BattleActivityCommandKinds.Retreat => _engine.Retreat(_state, battleCommand.UnitId),
            BattleActivityCommandKinds.InteractBattleObject when !string.IsNullOrWhiteSpace(battleCommand.BattleObjectId) =>
                _engine.InteractBattleObject(_state, battleCommand.UnitId, battleCommand.BattleObjectId),
            BattleActivityCommandKinds.Surrender => _engine.Surrender(_state, battleCommand.UnitId),
            BattleActivityCommandKinds.UseItem
                when battleCommand.Item is { } item && !string.IsNullOrWhiteSpace(battleCommand.TargetUnitId) =>
                _itemUseService?.Use(_engine, _state, battleCommand.UnitId, item, battleCommand.TargetUnitId)
                ?? BattleActionResult.Failed("battle_item_service_unavailable"),
            _ => null,
        };

        if (actionResult is null)
        {
            return new GameplayCommandResult(
                false,
                GameplayCommandResult.RejectionUnknownCommand,
                Token);
        }

        return new GameplayCommandResult(
            actionResult.Success,
            actionResult.Success ? null : "battle_command_failed",
            Token,
            actionResult);
    }

    private static BattleActionResult StartedAction(BattleActionContext context) =>
        BattleActionResult.Succeeded($"Action started for '{context.ActingUnitId}'.");

    private static BattleActionResult TimelineAdvanced(BattleUnit nextUnit) =>
        BattleActionResult.Succeeded(
            nextUnit.IsAlive
                ? $"Timeline advanced; next acting unit '{nextUnit.Id}'."
                : $"Timeline advanced; acting unit '{nextUnit.Id}' was defeated during action start and its action collapsed.",
            affectedUnitIds: [nextUnit.Id]);
}
