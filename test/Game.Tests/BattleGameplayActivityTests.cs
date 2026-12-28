using Game.Application;
using Game.Foundation.Abstractions;
using Game.Core.Affix;
using Game.Core.Battle;
using Game.Core.Definitions;
using Game.Core.Model;
using Xunit;

namespace Game.Tests;

/// <summary>
/// 玩法生命周期 contract 验收（roadmap Step 7）：
/// 现有战斗适配 lifecycle（start/dispatch/query/pause/resume/cancel/complete/save policy/result projection）；
/// 生命周期版本推进、取消后的输入拒绝、过期令牌输入拒绝均被结构化处理；
/// 不把战斗内部状态模型并入 contract。
/// </summary>
public sealed class BattleGameplayActivityTests
{
    private static (BattleGameplayActivity Activity, BattleState State) CreateStartedActivity(
        BattleCompletionDefinition? completion = null,
        string? activityId = "battle_smoke_run")
    {
        var (activity, state, _) = CreateStartedActivityWithSession(completion, activityId);
        return (activity, state);
    }

    private static (BattleGameplayActivity Activity, BattleState State, GameSession Session) CreateStartedActivityWithSession(
        BattleCompletionDefinition? completion = null,
        string? activityId = "battle_smoke_run")
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero");
        var enemyDefinition = TestContentFactory.CreateCharacterDefinition("enemy", level: 3);
        var battle = new BattleDefinition
        {
            Id = "battle_smoke",
            Name = "Smoke Battle",
            MapId = "test_map",
            Participants =
            [
                new BattleParticipantDefinition
                {
                    Team = 1,
                    PartyIndex = 0,
                    UnitId = "hero",
                    Position = new GridPosition(0, 0),
                },
                new BattleParticipantDefinition
                {
                    Team = 2,
                    CharacterId = "enemy",
                    UnitId = "enemy",
                    Position = new GridPosition(3, 0),
                },
            ],
            // BattleDefinition.Completion 不可为空（BattleDefinition.cs:19 默认全灭胜/全败负），
            // 未显式给完成定义时保持该默认，与既有用例一致。
            Completion = completion ?? new BattleCompletionDefinition(),
        };
        var repository = TestContentFactory.CreateRepository(
            characters: [heroDefinition, enemyDefinition],
            battles: [battle]);
        var state = new GameState();
        var hero = TestContentFactory.CreateCharacterInstance("hero", heroDefinition, state.EquipmentInstanceFactory);
        state.Party.AddMember(hero);
        var session = new GameSession(
            state,
            repository,
            config: new GameConfig
            {
                BattleGoldDropChance = 0d,
                OrdinaryBattleDropChance = 0d,
            });
        var request = new OrdinaryBattleRequest("battle_smoke", ["hero"]);
        var activity = new BattleGameplayActivity(
            session.BattleService,
            new BattleEngine(),
            request,
            activityId: activityId);
        activity.Start();
        return (activity, activity.State!, session);
    }

    private static BattleGameplayActivity CreateUnstartedActivity()
    {
        var repository = TestContentFactory.CreateRepository();
        var session = new GameSession(new GameState(), repository);
        return new BattleGameplayActivity(
            session.BattleService,
            new BattleEngine(),
            new OrdinaryBattleRequest("battle_missing", ["hero"]));
    }

    [Fact]
    public void Start_WhenBattleContentMissing_TransitionsToFailedWithoutState()
    {
        var activity = CreateUnstartedActivity();

        Assert.ThrowsAny<Exception>(activity.Start);

        Assert.Equal(GameplayActivityPhase.Failed, activity.Phase);
        Assert.Equal(1, activity.LifecycleVersion);
        Assert.Null(activity.State);
        Assert.False(activity.IsSaveable);
        var failure = Assert.IsType<GameplayActivityFailure>(activity.Failure);
        Assert.Equal(nameof(GameplayActivity.Start), failure.Operation);
        Assert.Equal(GameplayActivityPhase.NotStarted, failure.PhaseBeforeFailure);
        Assert.False(string.IsNullOrWhiteSpace(failure.Detail));

        // Failed 是终态：不自动重试、不回到 NotStarted，版本不再变化。
        Assert.Throws<InvalidOperationException>(activity.Start);
        Assert.Equal(GameplayActivityPhase.Failed, activity.Phase);
        Assert.Equal(1, activity.LifecycleVersion);
    }

    [Fact]
    public void DefaultActivityId_WhenRunIdMissing_IsInstanceUniqueAndOldTokenStale()
    {
        var (first, _) = CreateStartedActivity(activityId: null);
        var (second, _) = CreateStartedActivity(activityId: null);

        Assert.NotEqual(first.ActivityId, second.ActivityId);
        Assert.NotEqual(first.Token, second.Token);

        var stale = second.Dispatch(
            new BattleActivityCommand(BattleActivityCommandKinds.AdvanceTimeline, "hero"),
            first.Token);
        Assert.False(stale.Accepted);
        Assert.Equal(GameplayCommandResult.RejectionStaleInput, stale.RejectionCode);
    }

    [Fact]
    public void Start_TransitionsToRunningAndBumpsVersion()
    {
        var (activity, state) = CreateStartedActivity();

        Assert.Equal(GameplayActivityPhase.Running, activity.Phase);
        Assert.Equal(1, activity.LifecycleVersion);
        Assert.NotNull(state);
        Assert.Equal("battle_smoke_run", activity.ActivityId);
        var snapshot = activity.Query();
        Assert.True(snapshot.CanAcceptCommands);
        Assert.Equal(GameplayActivitySavePolicy.CannotSave, snapshot.SavePolicy);
    }

    [Fact]
    public void Dispatch_BeforeStart_IsRejected()
    {
        var activity = CreateUnstartedActivity();

        var result = activity.Dispatch(new BattleActivityCommand(
            BattleActivityCommandKinds.BeginAction, "hero"));

        Assert.False(result.Accepted);
        Assert.Equal(GameplayCommandResult.RejectionNotAcceptingCommands, result.RejectionCode);
    }

    [Fact]
    public void Dispatch_BridgesEngineCommand()
    {
        var (activity, state) = CreateStartedActivity();

        // 真实宿主时序：推进时间线（自动开始下一个可行动单位的行动），再对其执行命令。
        var advance = activity.Dispatch(new BattleActivityCommand(
            BattleActivityCommandKinds.AdvanceTimeline, "hero"));
        Assert.True(advance.Accepted);
        var advanced = Assert.IsType<BattleActionResult>(advance.Payload);
        var nextUnitId = Assert.Single(advanced.AffectedUnitIds);

        var rest = activity.Dispatch(new BattleActivityCommand(
            BattleActivityCommandKinds.Rest, nextUnitId));

        Assert.True(rest.Accepted);
        var engineResult = Assert.IsType<BattleActionResult>(rest.Payload);
        Assert.True(engineResult.Success);
        // 引擎副作用真实发生（命令轨迹进入战斗状态）。
        Assert.NotEmpty(state.CommandTrace);
    }

    [Fact]
    public void Dispatch_WithStaleToken_IsRejectedWithoutStateChange()
    {
        var (activity, state) = CreateStartedActivity();
        var staleToken = activity.Token;
        var traceCountBefore = state.CommandTrace.Count;

        activity.Pause();
        var result = activity.Dispatch(
            new BattleActivityCommand(BattleActivityCommandKinds.BeginAction, "hero"),
            staleToken);

        Assert.False(result.Accepted);
        Assert.Equal(GameplayCommandResult.RejectionStaleInput, result.RejectionCode);
        Assert.Equal(staleToken.Version + 1, result.Token.Version);
        Assert.Equal(traceCountBefore, state.CommandTrace.Count);
    }

    [Fact]
    public void Pause_RejectsCommands_AndResume_RestoresDispatch()
    {
        var (activity, _) = CreateStartedActivity();

        activity.Pause();
        Assert.Equal(GameplayActivityPhase.Paused, activity.Phase);
        var paused = activity.Dispatch(new BattleActivityCommand(
            BattleActivityCommandKinds.AdvanceTimeline, "hero"));
        Assert.False(paused.Accepted);
        Assert.Equal(GameplayCommandResult.RejectionNotAcceptingCommands, paused.RejectionCode);

        activity.Resume();
        Assert.Equal(GameplayActivityPhase.Running, activity.Phase);
        var resumed = activity.Dispatch(new BattleActivityCommand(
            BattleActivityCommandKinds.AdvanceTimeline, "hero"));
        Assert.True(resumed.Accepted);
    }

    [Fact]
    public void Cancel_RejectsFurtherCommandsAndTerminalTransitions()
    {
        var (activity, _) = CreateStartedActivity();

        activity.Cancel();

        Assert.Equal(GameplayActivityPhase.Cancelled, activity.Phase);
        var late = activity.Dispatch(new BattleActivityCommand(
            BattleActivityCommandKinds.BeginAction, "hero"));
        Assert.False(late.Accepted);
        Assert.Equal(GameplayCommandResult.RejectionNotAcceptingCommands, late.RejectionCode);
        Assert.Throws<InvalidOperationException>(activity.Complete);
        Assert.Throws<InvalidOperationException>(activity.Cancel);
    }

    [Fact]
    public void Complete_ProjectsResultAndClosesLifecycle()
    {
        var (activity, state) = CreateStartedActivity();
        var advance = activity.Dispatch(new BattleActivityCommand(
            BattleActivityCommandKinds.AdvanceTimeline, "hero"));
        Assert.True(advance.Accepted);
        var advanced = Assert.IsType<BattleActionResult>(advance.Payload);
        var nextUnitId = Assert.Single(advanced.AffectedUnitIds);
        activity.Dispatch(new BattleActivityCommand(
            BattleActivityCommandKinds.EndAction, nextUnitId));

        // Complete 只接受真实终局：先让敌方全灭，满足默认完成定义。
        var enemy = state.Units.Single(unit => unit.Team != state.PlayerTeam);
        enemy.TakeDamage(enemy.Hp);

        activity.Complete();

        Assert.Equal(GameplayActivityPhase.Completed, activity.Phase);
        var projection = activity.ProjectResult();
        Assert.True(projection.IsCompleted);
        Assert.NotNull(projection.Completion);
        Assert.True(projection.Completion!.IsWin);
        Assert.NotNull(projection.Completion.HistoryEntry);
        var late = activity.Dispatch(new BattleActivityCommand(
            BattleActivityCommandKinds.AdvanceTimeline, "hero"));
        Assert.False(late.Accepted);
    }

    [Fact]
    public void Complete_WhenBattleNotTerminal_IsRejectedWithZeroRewards()
    {
        var (activity, state, session) = CreateStartedActivityWithSession();
        var hero = session.State.Party.GetMember("hero");
        var experienceBefore = hero.Experience;
        var silverBefore = session.State.Currency.Silver;

        var error = Assert.Throws<InvalidOperationException>(activity.Complete);

        Assert.Contains("battle_activity_not_completed", error.Message, StringComparison.Ordinal);
        Assert.Equal(GameplayActivityPhase.Failed, activity.Phase);
        Assert.Null(activity.ProjectResult().Completion);
        Assert.Empty(session.State.BattleHistory.Entries);
        Assert.Empty(session.State.BattleSettlementLedger.Entries);
        Assert.Empty(session.State.OnlineBattleReports.Entries);
        Assert.Equal(experienceBefore, hero.Experience);
        Assert.Equal(silverBefore, session.State.Currency.Silver);
        Assert.False(state.IsEnded);
    }

    [Fact]
    public void Dispatch_UnknownCommandKind_IsRejected()
    {
        var (activity, _) = CreateStartedActivity();

        var result = activity.Dispatch(new BattleActivityCommand("teleport", "hero"));

        Assert.False(result.Accepted);
        Assert.Equal(GameplayCommandResult.RejectionUnknownCommand, result.RejectionCode);
    }

    [Fact]
    public void LifecycleVersion_BumpsOnEveryTransition()
    {
        var (activity, _) = CreateStartedActivity();
        var versionAfterStart = activity.LifecycleVersion;

        activity.Pause();
        activity.Resume();
        activity.Pause();
        activity.Resume();

        Assert.Equal(versionAfterStart + 4, activity.LifecycleVersion);
    }

    [Fact]
    public void Complete_AfterSurrender_SettlesLoseWithoutVictorySettlement()
    {
        // 真实规则链：Surrender → BattleEngine.Surrender → BattleState.TryEnd(Lose)
        // （BattleEngine.Actions.cs）；Complete 时按 state.Outcome 结算，不再硬编码 isWin:true。
        var (activity, _) = CreateStartedActivity();

        var surrender = activity.Dispatch(new BattleActivityCommand(
            BattleActivityCommandKinds.Surrender, "hero"));
        Assert.True(surrender.Accepted);

        activity.Complete();

        Assert.Equal(GameplayActivityPhase.Completed, activity.Phase);
        var projection = activity.ProjectResult();
        Assert.NotNull(projection.Completion);
        Assert.Equal(BattleResultProjectionOutcomes.Lose, projection.Completion!.Outcome);
        Assert.False(projection.Completion.IsWin);
        Assert.Null(projection.Completion.Settlement);
        Assert.NotNull(projection.Completion.HistoryEntry);
        Assert.Equal(BattleResultProjectionOutcomes.Lose, projection.Completion.HistoryEntry!.Outcome);
    }

    [Fact]
    public void Complete_AfterMaxActionCount_SettlesEngineTimeoutOutcome()
    {
        // 真实规则链：完成定义 MaxActionCount=1 → 动作结束后 BattleEngine.TryCompleteBattle
        // 经 BattleCompletionEvaluator 判定超时（默认 TimeoutOutcome=timeout）并 TryEnd；
        // Complete 时按引擎终局结算（timeout 非胜利 → 无胜利结算，只记历史/战报）。
        var (activity, _) = CreateStartedActivity(new BattleCompletionDefinition
        {
            MaxActionCount = 1,
        });

        var advance = activity.Dispatch(new BattleActivityCommand(
            BattleActivityCommandKinds.AdvanceTimeline, "hero"));
        Assert.True(advance.Accepted);
        var advanced = Assert.IsType<BattleActionResult>(advance.Payload);
        var actingUnitId = Assert.Single(advanced.AffectedUnitIds);
        var endAction = activity.Dispatch(new BattleActivityCommand(
            BattleActivityCommandKinds.EndAction, actingUnitId));
        Assert.True(endAction.Accepted);
        Assert.True(activity.State!.IsEnded);

        activity.Complete();

        var projection = activity.ProjectResult();
        Assert.NotNull(projection.Completion);
        Assert.Equal(BattleResultProjectionOutcomes.Timeout, projection.Completion!.Outcome);
        Assert.False(projection.Completion.IsWin);
        Assert.Null(projection.Completion.Settlement);
        Assert.NotNull(projection.Completion.HistoryEntry);
        Assert.Equal(BattleResultProjectionOutcomes.Timeout, projection.Completion.HistoryEntry!.Outcome);
    }

    [Fact]
    public void Complete_WhenWinConditionMet_SettlesRealWin()
    {
        // 真实规则链：完成定义默认 WinConditions=[AllEnemiesDefeated] → 敌方全灭后
        // BattleCompletionEvaluator 判定 win；Complete 按真实胜利结算（与硬编码 isWin:true 的
        // 区别：失败/超时/撤退按同一推导链得到各自结果，此处胜利来自评估器而非硬编码）。
        var (activity, state) = CreateStartedActivity(new BattleCompletionDefinition());
        var enemy = state.Units.Single(unit => unit.Team != state.PlayerTeam);
        enemy.TakeDamage(enemy.Hp);
        Assert.False(state.IsEnded);

        activity.Complete();

        Assert.Equal(GameplayActivityPhase.Completed, activity.Phase);
        var projection = activity.ProjectResult();
        Assert.NotNull(projection.Completion);
        Assert.Equal(BattleResultProjectionOutcomes.Win, projection.Completion!.Outcome);
        Assert.True(projection.Completion.IsWin);
        Assert.NotNull(projection.Completion.Settlement);
        Assert.NotNull(projection.Completion.HistoryEntry);
        Assert.Equal(BattleResultProjectionOutcomes.Win, projection.Completion.HistoryEntry!.Outcome);
    }

    // ---- 本批新增回归：行动开始触发器致死的活动桥接 ----

    private static (BattleGameplayActivity Activity, BattleState State) CreateStartedActivityWithActionStartMine(
        BattleCompletionDefinition? completion = null,
        bool withAlly = false)
    {
        // Ghost 天赋（ActionSpeed=3.5，绕过 2.5 钳制）：保证英雄先于敌人行动
        // （行动开始地雷只覆盖英雄站位 (0,0)，半径 0）。
        var ghostTalent = new TalentDefinition
        {
            Id = "test_ghost",
            Name = "test_ghost",
            Affixes = [new TraitAffix(TraitId.Ghost)],
        };
        var heroDefinition = TestContentFactory.CreateCharacterDefinition(
            "hero",
            stats: new Dictionary<StatType, int> { [StatType.MaxHp] = 100 },
            talents: [ghostTalent]);
        var enemyDefinition = TestContentFactory.CreateCharacterDefinition(
            "enemy",
            level: 3,
            stats: new Dictionary<StatType, int> { [StatType.MaxHp] = 500 });
        // 队友用无 Ghost 的独立定义（速度 1.0 < hero 3.5）：保证 hero 先行动、踩中地雷。
        var allyDefinition = TestContentFactory.CreateCharacterDefinition(
            "ally_char",
            stats: new Dictionary<StatType, int> { [StatType.MaxHp] = 100 });
        var battle = new BattleDefinition
        {
            Id = "battle_action_start_death",
            Name = "Action Start Death Battle",
            MapId = "test_map",
            Participants =
            [
                new BattleParticipantDefinition
                {
                    Team = 1,
                    PartyIndex = 0,
                    UnitId = "hero",
                    Position = new GridPosition(0, 0),
                },
                ..(withAlly
                    ? [new BattleParticipantDefinition
                    {
                        Team = 1,
                        CharacterId = "ally_char",
                        UnitId = "ally",
                        Position = new GridPosition(0, 1),
                    }]
                    : Array.Empty<BattleParticipantDefinition>()),
                new BattleParticipantDefinition
                {
                    Team = 2,
                    CharacterId = "enemy",
                    UnitId = "enemy",
                    Position = new GridPosition(3, 0),
                },
            ],
            Field = new BattleFieldDefinition
            {
                Triggers =
                [
                    new BattleFieldTriggerDefinition
                    {
                        Id = "entry_mine",
                        Name = "Entry Mine",
                        Timing = BattleFieldTriggerTimings.ActionStart,
                        Position = new GridPosition(0, 0),
                        SingleUse = false,
                        Effects =
                        [
                            new DamageBattleEffectDefinition(
                                new SelfBattleTargetSelectorDefinition(),
                                500),
                        ],
                    },
                ],
            },
            Completion = completion ?? new BattleCompletionDefinition(),
        };
        var repository = TestContentFactory.CreateRepository(
            characters: [heroDefinition, enemyDefinition, allyDefinition],
            talents: [ghostTalent],
            battles: [battle]);
        var state = new GameState();
        var hero = TestContentFactory.CreateCharacterInstance("hero", heroDefinition, state.EquipmentInstanceFactory);
        state.Party.AddMember(hero);
        var session = new GameSession(
            state,
            repository,
            config: new GameConfig
            {
                BattleGoldDropChance = 0d,
                OrdinaryBattleDropChance = 0d,
            });
        var request = new OrdinaryBattleRequest("battle_action_start_death", ["hero"]);
        var activity = new BattleGameplayActivity(
            session.BattleService,
            new BattleEngine(),
            request,
            activityId: "battle_action_start_death_run");
        activity.Start();
        return (activity, activity.State!);
    }

    [Fact]
    public void AdvanceTimeline_AfterActionStartDeath_CollapsesActionAndRejectsDeadUnitCommands()
    {
        var (activity, state) = CreateStartedActivityWithActionStartMine(withAlly: true);
        var hero = state.Units.First(unit => unit.Team == state.PlayerTeam);

        var advance = activity.Dispatch(new BattleActivityCommand(
            BattleActivityCommandKinds.AdvanceTimeline, string.Empty));

        // 行动开始触发器杀死先行动的 hero：活动命令链照常推进，时间轴落在存活单位上，
        // 收束事实由事件承载。
        Assert.True(advance.Accepted);
        var advanceResult = Assert.IsType<BattleActionResult>(advance.Payload);
        var actingUnitId = Assert.Single(advanceResult.AffectedUnitIds);
        Assert.NotEqual(hero.Id, actingUnitId);
        Assert.False(hero.IsAlive);
        Assert.True(state.Units.Single(unit => unit.Id == actingUnitId).IsAlive);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.ActionStarted && battleEvent.UnitId == hero.Id);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.UnitDefeated && battleEvent.UnitId == hero.Id);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.ActionEnded && battleEvent.UnitId == hero.Id);

        var move = activity.Dispatch(new BattleActivityCommand(
            BattleActivityCommandKinds.MoveTo,
            hero.Id,
            Target: new GridPosition(1, 0)));
        Assert.False(move.Accepted);

        var rollback = activity.Dispatch(new BattleActivityCommand(
            BattleActivityCommandKinds.RollbackMove, hero.Id));
        Assert.False(rollback.Accepted);

        // 活着的一方继续行动：结束当前行动后再推进，时间轴不卡死。
        var endAction = activity.Dispatch(new BattleActivityCommand(
            BattleActivityCommandKinds.EndAction, actingUnitId));
        Assert.True(endAction.Accepted);
        var nextAdvance = activity.Dispatch(new BattleActivityCommand(
            BattleActivityCommandKinds.AdvanceTimeline, string.Empty));
        Assert.True(nextAdvance.Accepted);
        var nextResult = Assert.IsType<BattleActionResult>(nextAdvance.Payload);
        var nextUnitId = Assert.Single(nextResult.AffectedUnitIds);
        Assert.NotEqual(hero.Id, nextUnitId);
        Assert.True(state.Units.Single(unit => unit.Id == nextUnitId).IsAlive);
    }

    [Fact]
    public void AdvanceTimeline_AfterActionStartDeathWipe_ProjectsRealLoseOutcome()
    {
        var (activity, state) = CreateStartedActivityWithActionStartMine();
        var hero = state.Units.Single(unit => unit.Team == state.PlayerTeam);

        var advance = activity.Dispatch(new BattleActivityCommand(
            BattleActivityCommandKinds.AdvanceTimeline, string.Empty));

        Assert.True(advance.Accepted);
        Assert.False(hero.IsAlive);
        // 引擎侧默认完成定义（全败负）在收束时即评估终局，活动可按真实终局结算。
        Assert.True(state.IsEnded);
        Assert.Equal(BattleResultProjectionOutcomes.Lose, state.Outcome);

        activity.Complete();

        var projection = activity.ProjectResult();
        Assert.Equal(GameplayActivityPhase.Completed, activity.Phase);
        Assert.NotNull(projection.Completion);
        Assert.Equal(BattleResultProjectionOutcomes.Lose, projection.Completion!.Outcome);
        Assert.False(projection.Completion.IsWin);
    }

    // ---- 本批新增回归（审查残留 3）：交互对象致死的活动命令链收束 ----

    private static (BattleGameplayActivity Activity, BattleState State) CreateStartedActivityWithLethalObject()
    {
        // Ghost 天赋（ActionSpeed=3.5）保证 hero 先行动。
        var ghostTalent = new TalentDefinition
        {
            Id = "test_ghost",
            Name = "test_ghost",
            Affixes = [new TraitAffix(TraitId.Ghost)],
        };
        var heroDefinition = TestContentFactory.CreateCharacterDefinition(
            "hero",
            stats: new Dictionary<StatType, int> { [StatType.MaxHp] = 100 },
            talents: [ghostTalent]);
        var enemyDefinition = TestContentFactory.CreateCharacterDefinition(
            "enemy",
            level: 3,
            stats: new Dictionary<StatType, int> { [StatType.MaxHp] = 500 });
        // 队友用无 Ghost 的独立定义（速度低于 hero）：hero 死后玩家方不全灭，战斗继续。
        var allyDefinition = TestContentFactory.CreateCharacterDefinition(
            "ally_char",
            stats: new Dictionary<StatType, int> { [StatType.MaxHp] = 100 });
        var battle = new BattleDefinition
        {
            Id = "battle_interact_death",
            Name = "Interact Death Battle",
            MapId = "test_map",
            Participants =
            [
                new BattleParticipantDefinition
                {
                    Team = 1,
                    PartyIndex = 0,
                    UnitId = "hero",
                    Position = new GridPosition(0, 0),
                },
                new BattleParticipantDefinition
                {
                    Team = 1,
                    CharacterId = "ally_char",
                    UnitId = "ally",
                    Position = new GridPosition(0, 2),
                },
                new BattleParticipantDefinition
                {
                    Team = 2,
                    CharacterId = "enemy",
                    UnitId = "enemy",
                    Position = new GridPosition(3, 0),
                },
            ],
            Field = new BattleFieldDefinition
            {
                Objects =
                [
                    new BattleFieldObjectDefinition
                    {
                        Id = "lethal_shrine",
                        Name = "Lethal Shrine",
                        Position = new GridPosition(0, 1),
                        Interactable = true,
                        InteractionRange = 1,
                        ConsumeMainAction = false,
                        SingleUse = true,
                        Effects =
                        [
                            new DamageBattleEffectDefinition(
                                new SelfBattleTargetSelectorDefinition(),
                                999),
                        ],
                    },
                ],
            },
            Completion = new BattleCompletionDefinition(),
        };
        var repository = TestContentFactory.CreateRepository(
            characters: [heroDefinition, enemyDefinition, allyDefinition],
            talents: [ghostTalent],
            battles: [battle]);
        var state = new GameState();
        var hero = TestContentFactory.CreateCharacterInstance("hero", heroDefinition, state.EquipmentInstanceFactory);
        state.Party.AddMember(hero);
        var session = new GameSession(
            state,
            repository,
            config: new GameConfig
            {
                BattleGoldDropChance = 0d,
                OrdinaryBattleDropChance = 0d,
            });
        var request = new OrdinaryBattleRequest("battle_interact_death", ["hero"]);
        var activity = new BattleGameplayActivity(
            session.BattleService,
            new BattleEngine(),
            request,
            activityId: "battle_interact_death_run");
        activity.Start();
        return (activity, activity.State!);
    }

    [Fact]
    public void InteractBattleObject_DeathCollapsesActionAndTimelineContinues()
    {
        var (activity, state) = CreateStartedActivityWithLethalObject();
        var hero = state.Units.First(unit => unit.Team == state.PlayerTeam);

        var advance = activity.Dispatch(new BattleActivityCommand(
            BattleActivityCommandKinds.AdvanceTimeline, string.Empty));
        Assert.True(advance.Accepted);
        var advanceResult = Assert.IsType<BattleActionResult>(advance.Payload);
        Assert.Equal(hero.Id, Assert.Single(advanceResult.AffectedUnitIds));

        var interact = activity.Dispatch(new BattleActivityCommand(
            BattleActivityCommandKinds.InteractBattleObject,
            hero.Id,
            BattleObjectId: "lethal_shrine"));
        Assert.True(interact.Accepted);
        Assert.False(hero.IsAlive);
        // 对象效果致死且不消耗主行动：行动必须收束，时间轴不得卡在死者上。
        Assert.Null(state.CurrentAction);
        Assert.Contains(state.Events, battleEvent =>
            battleEvent.Kind == BattleEventKind.UnitDefeated && battleEvent.UnitId == hero.Id);

        var endAction = activity.Dispatch(new BattleActivityCommand(
            BattleActivityCommandKinds.EndAction, hero.Id));
        Assert.False(endAction.Accepted);

        var nextAdvance = activity.Dispatch(new BattleActivityCommand(
            BattleActivityCommandKinds.AdvanceTimeline, string.Empty));
        Assert.True(nextAdvance.Accepted);
        var nextResult = Assert.IsType<BattleActionResult>(nextAdvance.Payload);
        var nextUnitId = Assert.Single(nextResult.AffectedUnitIds);
        Assert.NotEqual(hero.Id, nextUnitId);
        Assert.True(state.Units.Single(unit => unit.Id == nextUnitId).IsAlive);
        Assert.False(state.IsEnded);
    }
}
