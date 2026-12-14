using Game.Application;
using Game.Core.Affix;
using Game.Core.Battle;
using Game.Core.Definitions;
using Game.Core.Event;
using Game.Core.Model;
using Game.Core.Persistence;
using Xunit;

namespace Game.Tests;

/// <summary>
/// RunId 本地结算日志验收：同 RunId 同结果返回同一历史条目，不同结果冲突；
/// 部分失败重试与读档恢复不重复经验/货币/掉落/历史/outbox。
/// </summary>
public sealed class BattleSettlementIdempotencyTests
{
    private static (GameSession Session, BattleState BattleState, OrdinaryBattleRequest Request) CreateBattle(
        string runId,
        bool winState = true,
        IEnumerable<ItemDefinition>? items = null,
        double dropChance = 0d)
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition(
            "hero",
            level: 1,
            stats: new Dictionary<StatType, int>
            {
                [StatType.MaxHp] = 300,
                [StatType.MaxMp] = 90,
            });
        var enemyDefinition = TestContentFactory.CreateCharacterDefinition("enemy", level: 1);
        var battle = new BattleDefinition
        {
            Id = "battle_settlement",
            Name = "battle_settlement",
            MapId = "map",
            Participants = [],
        };
        var repository = TestContentFactory.CreateRepository(
            characters: [heroDefinition, enemyDefinition],
            items: items,
            battles: [battle]);
        var state = new GameState();
        var hero = TestContentFactory.CreateCharacterInstance(
            "hero",
            heroDefinition,
            state.EquipmentInstanceFactory);
        state.Party.AddMember(hero);
        var enemy = TestContentFactory.CreateCharacterInstance("enemy", enemyDefinition);
        var battleState = new BattleState(
            new BattleGrid(4, 4),
            [
                new BattleUnit("hero", hero, 1, new GridPosition(0, 0), hp: 80, mp: 12),
                new BattleUnit("enemy", enemy, 2, new GridPosition(3, 0), hp: winState ? 0 : 1),
            ]);
        var session = new GameSession(
            state,
            repository,
            config: new GameConfig
            {
                BattleGoldDropChance = 0d,
                OrdinaryBattleDropChance = dropChance,
            });
        var request = new OrdinaryBattleRequest(battle.Id, ["hero"])
        {
            RunId = runId,
        };
        return (session, battleState, request);
    }

    [Theory]
    [InlineData(BattleResultProjectionOutcomes.Win, true)]
    [InlineData(BattleResultProjectionOutcomes.Lose, false)]
    [InlineData(BattleResultProjectionOutcomes.Timeout, false)]
    [InlineData(BattleResultProjectionOutcomes.Retreat, false)]
    public void CompleteBattle_SameRunIdAndOutcome_SettlesExactlyOnce(
        string outcome,
        bool winState)
    {
        var (session, battleState, request) = CreateBattle(
            $"battle_run_settle_{outcome}",
            winState);
        var hero = session.State.Party.GetMember("hero");

        var first = session.BattleService.CompleteBattle(battleState, request, outcome);
        var experienceAfterFirst = hero.Experience;
        var silverAfterFirst = session.State.Currency.Silver;
        var second = session.BattleService.CompleteBattle(battleState, request, outcome);

        Assert.Equal(outcome, first.Outcome);
        Assert.NotNull(first.HistoryEntry);
        Assert.Same(first.HistoryEntry, second.HistoryEntry);
        Assert.Equal(first.HistoryEntry!.EntryNumber, second.HistoryEntry!.EntryNumber);
        Assert.Equal(experienceAfterFirst, hero.Experience);
        Assert.Equal(silverAfterFirst, session.State.Currency.Silver);
        Assert.Single(session.State.BattleHistory.Entries);
        Assert.Single(session.State.BattleSettlementLedger.Entries);
        Assert.Single(session.State.OnlineBattleReports.Entries);
        if (string.Equals(outcome, BattleResultProjectionOutcomes.Win, StringComparison.Ordinal))
        {
            Assert.NotNull(first.Settlement);
            Assert.NotNull(second.Settlement);
            Assert.Equal(first.Settlement!.ExperiencePerMember, hero.Experience);
            Assert.Equal(first.Settlement.Silver, session.State.Currency.Silver);
        }
        else
        {
            Assert.Null(first.Settlement);
            Assert.Null(second.Settlement);
        }
    }

    [Fact]
    public void CompleteBattle_PartialFailureThenSaveLoad_RetryCompletesWithoutDuplicates()
    {
        var (session, battleState, request) = CreateBattle("battle_run_partial_reload");
        var hero = session.State.Party.GetMember("hero");
        using (session.Events.Subscribe<BattleHistoryChangedEvent>(_ =>
                   throw new InvalidOperationException("injected history failure")))
        {
            Assert.Throws<InvalidOperationException>(
                () => session.BattleService.CompleteBattle(battleState, request, isWin: true));
        }

        var experience = hero.Experience;
        var silver = session.State.Currency.Silver;
        Assert.Single(session.State.BattleHistory.Entries);
        Assert.Empty(session.State.OnlineBattleReports.Entries);

        var restoredState = session.SaveGameService.CreateSave()
            .RestoreState(session.ContentRepository, session.Config, session.RandomService);
        var restoredSession = new GameSession(
            restoredState,
            session.ContentRepository,
            config: session.Config,
            randomService: session.RandomService);
        var restoredHero = restoredSession.State.Party.GetMember("hero");

        var retried = restoredSession.BattleService.ResumeBattle(request);

        Assert.NotNull(retried.HistoryEntry);
        Assert.Equal(experience, restoredHero.Experience);
        Assert.Equal(silver, restoredState.Currency.Silver);
        Assert.Single(restoredState.BattleHistory.Entries);
        Assert.Single(restoredState.OnlineBattleReports.Entries);
        var ledgerEntry = Assert.Single(restoredState.BattleSettlementLedger.Entries);
        Assert.True(ledgerEntry.HistoryRecorded);
        Assert.Equal(
            restoredState.BattleHistory.Entries[0].EntryNumber,
            ledgerEntry.HistoryEntryNumber);
        Assert.Equal(BattleSettlementLedgerStatuses.Completed, ledgerEntry.Status);
    }

    [Fact]
    public void ResumeBattle_AfterResourceSyncFailure_UsesPersistedContextWithoutBattleState()
    {
        var (session, battleState, request) = CreateBattle("battle_run_resource_failure_reload");
        var hero = session.State.Party.GetMember("hero");
        using (session.Events.Subscribe<CharacterChangedEvent>(_ =>
                   throw new InvalidOperationException("injected resource sync failure")))
        {
            Assert.Throws<InvalidOperationException>(
                () => session.BattleService.CompleteBattle(battleState, request, isWin: true));
        }

        Assert.Empty(session.State.BattleHistory.Entries);
        Assert.Empty(session.State.OnlineBattleReports.Entries);
        var pending = Assert.Single(session.State.BattleSettlementLedger.Entries);
        Assert.False(pending.ResourcesSynced);
        Assert.True(pending.HasSettlementContext);

        var restoredState = session.SaveGameService.CreateSave()
            .RestoreState(session.ContentRepository, session.Config, session.RandomService);
        var restoredSession = new GameSession(
            restoredState,
            session.ContentRepository,
            config: session.Config,
            randomService: session.RandomService);
        var restoredHero = restoredSession.State.Party.GetMember("hero");

        var resumed = restoredSession.BattleService.ResumeBattle(request);

        Assert.NotNull(resumed.Settlement);
        Assert.Equal(resumed.Settlement!.ExperiencePerMember, restoredHero.Experience);
        Assert.Equal(resumed.Settlement.Silver, restoredState.Currency.Silver);
        Assert.Single(restoredState.BattleHistory.Entries);
        Assert.Single(restoredState.OnlineBattleReports.Entries);
        var ledgerEntry = Assert.Single(restoredState.BattleSettlementLedger.Entries);
        Assert.True(ledgerEntry.HasSettlementContext);
        Assert.True(ledgerEntry.ResourcesSynced);
        Assert.True(ledgerEntry.ExperienceApplied);
        Assert.Equal(BattleSettlementLedgerStatuses.Completed, ledgerEntry.Status);
    }

    [Fact]
    public void CompleteBattle_PartialFailureAfterExperienceEvent_RetryDoesNotDuplicateExperience()
    {
        var (session, battleState, request) = CreateBattle("battle_run_experience_failure");
        var hero = session.State.Party.GetMember("hero");
        // 预先标记资源同步，让注入的 CharacterChangedEvent 异常落在经验阶段。
        session.State.BattleSettlementLedger
            .GetOrCreate(request.RunId!, request.BattleId, BattleResultProjectionOutcomes.Win)
            .MarkResourcesSynced();
        using (session.Events.Subscribe<CharacterChangedEvent>(_ =>
                   throw new InvalidOperationException("injected experience event failure")))
        {
            var error = Assert.Throws<InvalidOperationException>(
                () => session.BattleService.CompleteBattle(battleState, request, isWin: true));
            Assert.Contains("injected experience event failure", error.Message, StringComparison.Ordinal);
        }

        var experienceAfterFailure = hero.Experience;
        Assert.True(experienceAfterFailure > 0);
        Assert.Empty(session.State.BattleHistory.Entries);

        var retried = session.BattleService.CompleteBattle(battleState, request, isWin: true);

        Assert.NotNull(retried.HistoryEntry);
        Assert.Equal(experienceAfterFailure, hero.Experience);
        Assert.Single(session.State.BattleHistory.Entries);
        Assert.Single(session.State.OnlineBattleReports.Entries);
        var ledgerEntry = Assert.Single(session.State.BattleSettlementLedger.Entries);
        Assert.True(ledgerEntry.HasExperienceApplied("hero"));
        Assert.True(ledgerEntry.ExperienceApplied);
        Assert.Equal(BattleSettlementLedgerStatuses.Completed, ledgerEntry.Status);
    }

    [Fact]
    public void CompleteBattle_WithDrop_RetryDoesNotDuplicateInventory()
    {
        var dropItem = new NormalItemDefinition
        {
            Id = "drop_item",
            Name = "Drop Item",
            Level = 1,
            CanDrop = true,
        };
        var (session, battleState, request) = CreateBattle(
            "battle_run_drop",
            items: [dropItem],
            dropChance: 1d);

        var first = session.BattleService.CompleteBattle(battleState, request, isWin: true);
        var second = session.BattleService.CompleteBattle(battleState, request, isWin: true);

        Assert.NotNull(first.Settlement);
        Assert.Single(first.Settlement!.Drops);
        Assert.NotNull(second.Settlement);
        Assert.Single(second.Settlement!.Drops);
        Assert.Equal(1, session.State.Inventory.GetStack(dropItem).Quantity);
        var ledgerEntry = Assert.Single(session.State.BattleSettlementLedger.Entries);
        Assert.NotNull(ledgerEntry.Rewards);
        Assert.Single(ledgerEntry.Rewards!.Drops);
        Assert.Equal(1, ledgerEntry.AppliedDropCount);
        Assert.True(ledgerEntry.RewardsApplied);
        Assert.Single(session.State.BattleHistory.Entries);
        Assert.Single(session.State.OnlineBattleReports.Entries);
    }

    [Fact]
    public void CompleteBattle_SameRunIdDifferentOutcome_ThrowsConflictWithoutRewriting()
    {
        var (session, battleState, request) = CreateBattle("battle_run_conflict");
        var hero = session.State.Party.GetMember("hero");
        var win = session.BattleService.CompleteBattle(battleState, request, isWin: true);
        var experience = hero.Experience;
        var silver = session.State.Currency.Silver;

        var error = Assert.Throws<InvalidOperationException>(
            () => session.BattleService.CompleteBattle(battleState, request, isWin: false));

        Assert.Contains("battle_settlement_conflict", error.Message, StringComparison.Ordinal);
        Assert.Equal(experience, hero.Experience);
        Assert.Equal(silver, session.State.Currency.Silver);
        Assert.Single(session.State.BattleHistory.Entries);
        Assert.Single(session.State.BattleSettlementLedger.Entries);
        Assert.Equal(BattleResultProjectionOutcomes.Win, win.Outcome);
        Assert.Equal(
            BattleResultProjectionOutcomes.Win,
            session.State.BattleSettlementLedger.Entries[0].Outcome);
    }

    [Fact]
    public void CompleteBattle_PartialFailureAfterHistoryAppend_RetryDoesNotDuplicateRewardsOrHistory()
    {
        var (session, battleState, request) = CreateBattle("battle_run_partial");
        var hero = session.State.Party.GetMember("hero");
        using (session.Events.Subscribe<BattleHistoryChangedEvent>(_ =>
                   throw new InvalidOperationException("injected history failure")))
        {
            var error = Assert.Throws<InvalidOperationException>(
                () => session.BattleService.CompleteBattle(battleState, request, isWin: true));
            Assert.Contains("injected history failure", error.Message, StringComparison.Ordinal);
        }

        // 失败发生前奖励与历史已经落地：日志必须记住这两个事实，重试只补 outbox 与状态推进。
        var experienceAfterFailure = hero.Experience;
        var silverAfterFailure = session.State.Currency.Silver;
        Assert.Single(session.State.BattleHistory.Entries);
        Assert.Empty(session.State.OnlineBattleReports.Entries);

        var retried = session.BattleService.CompleteBattle(battleState, request, isWin: true);

        Assert.NotNull(retried.HistoryEntry);
        Assert.Equal(experienceAfterFailure, hero.Experience);
        Assert.Equal(silverAfterFailure, session.State.Currency.Silver);
        Assert.Single(session.State.BattleHistory.Entries);
        Assert.Single(session.State.BattleSettlementLedger.Entries);
        Assert.Single(session.State.OnlineBattleReports.Entries);
        Assert.Equal(
            session.State.BattleHistory.Entries[0].EntryNumber,
            retried.HistoryEntry!.EntryNumber);
        Assert.Equal(
            BattleSettlementLedgerStatuses.Completed,
            session.State.BattleSettlementLedger.Entries[0].Status);
    }

    [Fact]
    public void CompleteBattle_WhenLedgerMissingButHistoryExists_DoesNotReapplyRewards()
    {
        var (session, battleState, request) = CreateBattle("battle_run_history_without_ledger");
        var hero = session.State.Party.GetMember("hero");
        var first = session.BattleService.CompleteBattle(battleState, request, isWin: true);
        var experience = hero.Experience;
        var silver = session.State.Currency.Silver;

        session.State.SetBattleSettlementLedger(new BattleSettlementLedgerState());
        var adopted = session.BattleService.CompleteBattle(battleState, request, isWin: true);

        Assert.Equal(first.HistoryEntry!.EntryNumber, adopted.HistoryEntry!.EntryNumber);
        Assert.Equal(experience, hero.Experience);
        Assert.Equal(silver, session.State.Currency.Silver);
        Assert.Single(session.State.BattleHistory.Entries);
        Assert.Single(session.State.OnlineBattleReports.Entries);
        var ledgerEntry = Assert.Single(session.State.BattleSettlementLedger.Entries);
        Assert.True(ledgerEntry.HistoryRecorded);
        Assert.True(ledgerEntry.RewardsApplied);
        Assert.Equal(BattleSettlementLedgerStatuses.Completed, ledgerEntry.Status);
    }

    [Fact]
    public void CompleteBattle_OutboxEventFailure_RetryCompletesWithoutDuplicateOutbox()
    {
        var (session, battleState, request) = CreateBattle("battle_run_outbox_failure");
        using (session.Events.Subscribe<OnlineBattleReportQueueChangedEvent>(_ =>
                   throw new InvalidOperationException("injected outbox failure")))
        {
            var error = Assert.Throws<InvalidOperationException>(
                () => session.BattleService.CompleteBattle(battleState, request, isWin: true));
            Assert.Contains("injected outbox failure", error.Message, StringComparison.Ordinal);
        }

        var pending = Assert.Single(session.State.BattleSettlementLedger.Entries);
        Assert.False(pending.OutboxEnqueued);
        Assert.Equal(BattleSettlementLedgerStatuses.Pending, pending.Status);
        Assert.Single(session.State.OnlineBattleReports.Entries);

        var retried = session.BattleService.CompleteBattle(battleState, request, isWin: true);

        Assert.NotNull(retried.HistoryEntry);
        Assert.Single(session.State.OnlineBattleReports.Entries);
        var completed = Assert.Single(session.State.BattleSettlementLedger.Entries);
        Assert.True(completed.OutboxEnqueued);
        Assert.Equal(BattleSettlementLedgerStatuses.Completed, completed.Status);
    }

    [Fact]
    public void CompleteBattle_AfterSaveLoad_ReusesPersistedLedgerWithoutRewardsOrHistory()
    {
        var (session, battleState, request) = CreateBattle("battle_run_reload");
        var settlement = session.BattleService.CompleteBattle(battleState, request, isWin: true);
        var experience = session.State.Party.GetMember("hero").Experience;
        var silver = session.State.Currency.Silver;

        var save = session.SaveGameService.CreateSave();
        Assert.Equal(SaveGame.CurrentVersion, save.Version);
        Assert.Equal(46, save.Version);

        var restoredState = save.RestoreState(
            session.ContentRepository,
            session.Config,
            session.RandomService);
        var restoredSession = new GameSession(
            restoredState,
            session.ContentRepository,
            config: session.Config,
            randomService: session.RandomService);
        var restoredHero = restoredSession.State.Party.GetMember("hero");

        Assert.Single(restoredState.BattleHistory.Entries);
        Assert.Single(restoredState.BattleSettlementLedger.Entries);
        Assert.Single(restoredState.OnlineBattleReports.Entries);

        var replay = restoredSession.BattleService.ResumeBattle(request);

        Assert.NotNull(replay.HistoryEntry);
        Assert.Equal(settlement.HistoryEntry!.EntryNumber, replay.HistoryEntry!.EntryNumber);
        Assert.Equal(experience, restoredHero.Experience);
        Assert.Equal(silver, restoredState.Currency.Silver);
        Assert.Single(restoredState.BattleHistory.Entries);
        Assert.Single(restoredState.BattleSettlementLedger.Entries);
        Assert.Single(restoredState.OnlineBattleReports.Entries);
    }

    [Fact]
    public void ResumeBattle_RestoredGrantTalentAffix_ResolvesTalentBeforeCreatingEquipment()
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero");
        var talent = new TalentDefinition
        {
            Id = "talent_v45",
            Name = "talent_v45",
        };
        var equipment = TestContentFactory.CreateEquipment("equipment_v45");
        var repository = TestContentFactory.CreateRepository(
            characters: [heroDefinition],
            talents: [talent],
            equipment: [equipment]);
        var state = new GameState();
        var hero = TestContentFactory.CreateCharacterInstance(
            "hero",
            heroDefinition,
            state.EquipmentInstanceFactory);
        state.Party.AddMember(hero);
        var session = new GameSession(state, repository, config: new GameConfig());
        var entry = state.BattleSettlementLedger.GetOrCreate(
            "battle_run_affix_reload",
            "battle_affix_reload",
            BattleResultProjectionOutcomes.Win);
        entry.SetRewards(new BattleSettlementLedgerRewards(
            ExperiencePerMember: 0,
            Silver: 0,
            Gold: 0,
            Drops:
            [
                new BattleSettlementLedgerRewardDrop(
                    BattleHistoryRewardDropKinds.Equipment,
                    equipment.Id,
                    Quantity: 1,
                    Rolls:
                    [
                        new BattleSettlementLedgerRewardRoll(
                            "roll_talent",
                            EquipmentRandomAffixKind.Talent,
                            [new GrantTalentAffix(talent.Id)]),
                    ]),
            ]));
        entry.EnsureSettlementContext(
            [hero.Id],
            [new BattleSettlementLedgerPlayerResource(hero.Id, hero.CurrentHp, hero.CurrentMp)]);

        var result = session.BattleService.ResumeBattle(
            new OrdinaryBattleRequest("battle_affix_reload", [hero.Id])
            {
                RunId = "battle_run_affix_reload",
            });

        Assert.NotNull(result.HistoryEntry);
        var restoredAffix = Assert.IsType<GrantTalentAffix>(
            Assert.Single(entry.Rewards!.Drops[0].Rolls[0].Affixes));
        Assert.Equal(talent.Id, restoredAffix.Talent.Id);
        Assert.IsType<EquipmentInstanceInventoryEntry>(Assert.Single(state.Inventory.Entries));
    }
}
