using Game.Application;
using Game.Foundation.Abstractions;
using Game.Core.Battle;
using Game.Foundation.Engine;
using Game.Core.Model;
using Game.Core.Persistence;
using Xunit;

namespace Game.Tests;

/// <summary>
/// 能力端口收敛（roadmap Step 3）验收：
/// 领域规则在固定时钟/固定种子下行为可复现，不再直接读取系统时间或全局随机源。
/// 炼金/探索等其他 Application 随机调用点的迁移由源码守卫的显式豁免清单追踪
/// （ArchitectureSourceBoundaryGuardTests），逐批收敛。
/// </summary>
public sealed class CapabilityPortTests
{
    private static readonly DateTimeOffset Day1 = new(2026, 3, 10, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Day2 = new(2026, 3, 11, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ActivityState_WithFixedClock_IsDeterministicAcrossDayBoundary()
    {
        var state = new Game.Core.Activity.ActivityState();
        state.DailyActivityPoints = 40;
        state.Records["daily_spar"] = new Game.Core.Activity.ActivityRecord("daily_spar");
        state.LastDailyReset = Day1.Date;

        // 同一天重复重置是幂等的。
        Assert.False(state.TryDailyReset(Day1));
        Assert.Equal(40, state.DailyActivityPoints);

        // 跨日重置清空并记录日期。
        Assert.True(state.TryDailyReset(Day2));
        Assert.Equal(0, state.DailyActivityPoints);
        Assert.Empty(state.Records);
        Assert.Equal(Day2.Date, state.LastDailyReset);
    }

    [Fact]
    public void ActivityState_WeeklyReset_HappensOnMondayBoundaryOnly()
    {
        // 2026-03-09 是周一；2026-03-10 是周二。
        var monday = new DateTimeOffset(2026, 3, 9, 12, 0, 0, TimeSpan.Zero);
        var sameWeekTuesday = new DateTimeOffset(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);
        var sameWeekSunday = new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero);
        var nextWeekMonday = new DateTimeOffset(2026, 3, 16, 12, 0, 0, TimeSpan.Zero);

        var state = new Game.Core.Activity.ActivityState
        {
            WeeklyActivityPoints = 90,
            LastWeeklyReset = monday.DateTime,
        };

        Assert.False(state.TryWeeklyReset(sameWeekTuesday));
        Assert.Equal(90, state.WeeklyActivityPoints);

        // 周日不能把“下周一”当作本周一而重复重置。
        Assert.False(state.TryWeeklyReset(sameWeekSunday));
        Assert.Equal(90, state.WeeklyActivityPoints);

        Assert.True(state.TryWeeklyReset(nextWeekMonday));
        Assert.Equal(0, state.WeeklyActivityPoints);
    }

    [Fact]
    public void ActivityService_UsesInjectedClock()
    {
        var clock = new FixedClock(Day1);
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository(), clock: clock);
        var state = session.State.Activities;
        state.DailyActivityPoints = 25;
        state.LastDailyReset = Day1.Date.AddDays(-1);

        session.ActivityService.EnsurePeriodReset();

        Assert.Equal(0, state.DailyActivityPoints);
        Assert.Equal(Day1.Date, state.LastDailyReset);

        // 时钟未推进到新的一天时再次调用不再变化。
        clock.AdvanceTo(Day1.AddHours(1));
        session.ActivityService.EnsurePeriodReset();
        Assert.Equal(Day1.Date, state.LastDailyReset);
    }

    [Fact]
    public void EventState_RandomSeed_IsInjectedNotGlobal()
    {
        // 新状态种子为 0（未播种），由装配方显式播种。
        var fresh = new Game.Core.Event.EventState();
        Assert.Equal(0, fresh.RandomSeed);

        // EnsureRandomSeed 取注入随机源的序列值（固定种子 → 确定值，不是全局随机）。
        var expectedSeed = new DeterministicRandomService(42).Next(1, int.MaxValue);
        fresh.EnsureRandomSeed(new DeterministicRandomService(42));
        Assert.Equal(expectedSeed, fresh.RandomSeed);

        // 已播种时 EnsureRandomSeed 不覆盖。
        fresh.EnsureRandomSeed(new DeterministicRandomService(7));
        Assert.Equal(expectedSeed, fresh.RandomSeed);

        // 相同种子的事件序列可复现。
        var a = new Game.Core.Event.EventState();
        var b = new Game.Core.Event.EventState();
        a.SetRandomSeed(123);
        b.SetRandomSeed(123);
        for (var i = 0; i < 10; i++)
        {
            a.RecordEvent("event_x");
            b.RecordEvent("event_x");
            Assert.Equal(a.NextRandomValue(97), b.NextRandomValue(97));
        }
    }

    [Fact]
    public void GameSession_SeedsFreshEventState_WithInjectedRandom()
    {
        var expectedSeed = new DeterministicRandomService(42).Next(1, int.MaxValue);
        var session = new GameSession(
            new GameState(),
            TestContentFactory.CreateRepository(),
            randomService: new DeterministicRandomService(42));

        Assert.Equal(expectedSeed, session.State.Events.RandomSeed);
    }

    [Fact]
    public void SaveGame_RestoreState_KeepsSeededRandomSeedAndFallsBackToInjectedRandom()
    {
        var repository = TestContentFactory.CreateRepository();

        // 有种子：round-trip 保持原值。
        var source = new GameState();
        source.Events.EnsureRandomSeed(new DeterministicRandomService(2026));
        var seeded = source.Events.RandomSeed;
        var saveGame = SaveGame.Create(source);
        var restored = saveGame.RestoreState(repository);
        Assert.Equal(seeded, restored.Events.RandomSeed);

        // 记录中无种子：使用注入随机源的序列值兜底（确定），而不是 Core 内部的全局随机。
        var unseededRecord = SaveGame.Create(new GameState()) with { EventState = null };
        var expectedFallback = new DeterministicRandomService(9).Next(1, int.MaxValue);
        var restoredUnseeded = unseededRecord.RestoreState(
            repository, randomService: new DeterministicRandomService(9));
        Assert.Equal(expectedFallback, restoredUnseeded.Events.RandomSeed);
    }

    [Fact]
    public void OrdinaryBattleVictorySettlement_WithBattleRandom_IsReproducible()
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero");
        var enemyDefinition = TestContentFactory.CreateCharacterDefinition("enemy", level: 3);

        BattleState BuildState()
        {
            var hero = TestContentFactory.CreateCharacterInstance("hero", heroDefinition);
            var enemy = TestContentFactory.CreateCharacterInstance("enemy", enemyDefinition);
            return new BattleState(
                new BattleGrid(4, 4),
                [
                    new BattleUnit("hero", hero, 1, new GridPosition(0, 0)),
                    new BattleUnit("enemy", enemy, 2, new GridPosition(3, 0)),
                ],
                randomSeed: 99);
        }

        var settlementA = OrdinaryBattleVictorySettlementCalculator.Calculate(
            BuildState(), goldDropChance: 0.5d);
        var settlementB = OrdinaryBattleVictorySettlementCalculator.Calculate(
            BuildState(), goldDropChance: 0.5d);

        Assert.Equal(settlementA, settlementB);
    }

    [Fact]
    public void GameSession_BattleService_UsesInjectedRandomService()
    {
        var hero = TestContentFactory.CreateCharacterDefinition("hero");
        var battle = new Game.Core.Definitions.BattleDefinition
        {
            Id = "battle_port_random",
            Name = "battle_port_random",
            MapId = "map",
            Participants =
            [
                new Game.Core.Definitions.BattleParticipantDefinition
                {
                    Position = new GridPosition(0, 0),
                    Team = 1,
                    PartyIndex = 0,
                },
            ],
        };
        var repository = TestContentFactory.CreateRepository(characters: [hero], battles: [battle]);
        var config = new GameConfig
        {
            InitialPartyCharacterIds = ["hero"],
            CampaignPartyCharacterIds = ["hero"],
        };

        GameSession CreateSession(int seed)
        {
            var state = new NewGameStateFactory(repository, config).Create(["hero"]);
            return new GameSession(state, repository, config: config, randomService: new DeterministicRandomService(seed));
        }

        var sessionA = CreateSession(20261208);
        var sessionB = CreateSession(20261208);
        var sessionC = CreateSession(99999999);

        var battleA = sessionA.BattleService.BuildBattleState(battle, ["hero"]);
        var battleB = sessionB.BattleService.BuildBattleState(battle, ["hero"]);
        var battleC = sessionC.BattleService.BuildBattleState(battle, ["hero"]);

        Assert.Equal(battleA.RandomSeed, battleB.RandomSeed);
        Assert.NotEqual(battleA.RandomSeed, battleC.RandomSeed);
    }

    [Fact]
    public void SessionFlowService_StartNewGame_ReSeedsEventStateWithInjectedRandom()
    {
        var hero = TestContentFactory.CreateCharacterDefinition("hero");
        var repository = TestContentFactory.CreateRepository(characters: [hero]);
        var config = new GameConfig
        {
            InitialPartyCharacterIds = ["hero"],
            CampaignPartyCharacterIds = ["hero"],
        };
        var sessionA = new GameSession(
            new GameState(),
            repository,
            config: config,
            randomService: new DeterministicRandomService(777));
        var sessionB = new GameSession(
            new GameState(),
            repository,
            config: config,
            randomService: new DeterministicRandomService(777));

        sessionA.SessionFlowService.StartNewGame();
        sessionB.SessionFlowService.StartNewGame();

        Assert.True(sessionA.State.Events.RandomSeed > 0);
        Assert.Equal(sessionA.State.Events.RandomSeed, sessionB.State.Events.RandomSeed);
    }
}
