using System.Text.Json;
using Game.Application;
using Game.Core.Affix;
using Game.Core.Battle;
using Game.Core.Definitions;
using Game.Core.Event;
using Game.Core.Model;
using Game.Core.Persistence;
using Game.Core.Serialization;
using Xunit;

using Game.Foundation.Persistence;
using Game.Foundation.Serialization;

namespace Game.Tests;

/// <summary>
/// RunId 结算日志的恢复边界验收：
/// 1) 真实读档（SaveGameService.LoadSave）自动恢复 Pending；
/// 2) 历史已存在但本地日志缺失时，outbox 失败重试不得重抽/重发奖励；
/// 3) 上下文缺失必须结构化失败，不能静默标记经验完成；
/// 4) GrantTalentAffix 必须经过真实 JSON 往返 + 生产读档重新绑定 definition；
/// 5) 每个副作用的“事件失败后重试”都不重放已落地事实。
/// </summary>
public sealed class BattleSettlementRecoveryTests
{
    private static (GameSession Session, BattleState BattleState, OrdinaryBattleRequest Request) CreateBattle(
        string runId,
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
            Id = "battle_recovery",
            Name = "battle_recovery",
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
                new BattleUnit("enemy", enemy, 2, new GridPosition(3, 0), hp: 0),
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

    private static SaveGame JsonRoundTrip(SaveGame saveGame)
    {
        var json = JsonSerializer.Serialize(saveGame, GameJson.Default);
        var roundTripped = JsonSerializer.Deserialize<SaveGame>(json, GameJson.Default);
        Assert.NotNull(roundTripped);
        return roundTripped!;
    }

    private static GameSession NewTargetSession(GameSession source) =>
        new(
            new GameState(),
            source.ContentRepository,
            config: source.Config,
            randomService: source.RandomService);

    [Fact]
    public void CompleteBattle_HistoryExistsButLedgerMissing_OutboxFailureRetry_DoesNotReapplyOrRerollRewards()
    {
        var dropItem = new NormalItemDefinition
        {
            Id = "recovery_drop",
            Name = "Recovery Drop",
            Level = 1,
            CanDrop = true,
        };
        var (session, battleState, request) = CreateBattle(
            "battle_run_history_adoption_outbox",
            items: [dropItem],
            dropChance: 1d);

        var first = session.BattleService.CompleteBattle(battleState, request, isWin: true);
        Assert.NotNull(first.Settlement);
        Assert.Single(first.Settlement!.Drops);
        Assert.Equal(1, session.State.Inventory.GetStack(dropItem).Quantity);

        // 独立审查探针场景：历史仍在，本地结算日志与 outbox 队列都丢失/被清理。
        session.State.SetBattleSettlementLedger(new BattleSettlementLedgerState());
        session.State.SetOnlineBattleReports(new OnlineBattleReportQueueState());

        using (session.Events.Subscribe<OnlineBattleReportQueueChangedEvent>(_ =>
                   throw new InvalidOperationException("injected adoption outbox failure")))
        {
            var error = Assert.Throws<InvalidOperationException>(
                () => session.BattleService.CompleteBattle(battleState, request, isWin: true));
            Assert.Contains("injected adoption outbox failure", error.Message, StringComparison.Ordinal);
        }

        // 认领历史后必须已经固定“无本地奖励快照”，重试不得重新 Preview / 重放掉落。
        var pending = Assert.Single(session.State.BattleSettlementLedger.Entries);
        Assert.True(pending.RewardsFinalized);
        Assert.Null(pending.Rewards);
        Assert.True(pending.HistoryRecorded);
        Assert.Equal(BattleSettlementLedgerStatuses.Pending, pending.Status);
        Assert.Equal(1, session.State.Inventory.GetStack(dropItem).Quantity);

        var saveAfterFailure = session.SaveGameService.CreateSave();

        var retried = session.BattleService.CompleteBattle(battleState, request, isWin: true);

        Assert.Null(retried.Settlement);
        Assert.Equal(BattleCompletionSettlementStatus.SettledByHistory, retried.SettlementStatus);
        Assert.Equal(1, session.State.Inventory.GetStack(dropItem).Quantity);
        Assert.Single(session.State.BattleHistory.Entries);
        Assert.Single(session.State.OnlineBattleReports.Entries);
        Assert.Equal(BattleSettlementLedgerStatuses.Completed, pending.Status);

        // 同一份“已认领历史 + outbox 未完成”的存档，真实读档也必须自动补齐且不重发奖励。
        var target = NewTargetSession(session);
        target.SaveGameService.LoadSave(JsonRoundTrip(saveAfterFailure));

        Assert.Equal(1, target.State.Inventory.GetStack(dropItem).Quantity);
        Assert.Single(target.State.BattleHistory.Entries);
        Assert.Single(target.State.OnlineBattleReports.Entries);
        var targetEntry = Assert.Single(target.State.BattleSettlementLedger.Entries);
        Assert.Equal(BattleSettlementLedgerStatuses.Completed, targetEntry.Status);
        Assert.True(targetEntry.OutboxEnqueued);
    }

    [Fact]
    public void SaveGameService_LoadSave_AutoResumesPendingSettlementWithoutBattleState()
    {
        var dropItem = new NormalItemDefinition
        {
            Id = "auto_resume_drop",
            Name = "Auto Resume Drop",
            Level = 1,
            CanDrop = true,
        };
        var (session, battleState, request) = CreateBattle(
            "battle_run_auto_resume",
            items: [dropItem],
            dropChance: 1d);

        // 资源同步事件失败：奖励已固定，但所有后续阶段尚未落地。
        using (session.Events.Subscribe<CharacterChangedEvent>(_ =>
                   throw new InvalidOperationException("injected auto-resume resource failure")))
        {
            Assert.Throws<InvalidOperationException>(
                () => session.BattleService.CompleteBattle(battleState, request, isWin: true));
        }

        var pending = Assert.Single(session.State.BattleSettlementLedger.Entries);
        Assert.False(pending.ResourcesSynced);
        Assert.NotNull(pending.Rewards);
        Assert.Empty(session.State.BattleHistory.Entries);
        Assert.Empty(session.State.OnlineBattleReports.Entries);

        var save = JsonRoundTrip(session.SaveGameService.CreateSave());
        var target = NewTargetSession(session);
        var saveLoadedCount = 0;

        using (target.Events.Subscribe<SaveLoadedEvent>(_ => saveLoadedCount++))
        {
            target.SaveGameService.LoadSave(save);
        }

        Assert.Equal(1, saveLoadedCount);

        var restoredHero = target.State.Party.GetMember("hero");
        var completed = Assert.Single(target.State.BattleSettlementLedger.Entries);
        Assert.NotNull(completed.Rewards);
        Assert.Equal(BattleSettlementLedgerStatuses.Completed, completed.Status);
        Assert.True(completed.ResourcesSynced);
        Assert.True(completed.ExperienceApplied);
        Assert.True(completed.CurrencyApplied);
        Assert.True(completed.RewardsApplied);
        Assert.True(completed.HistoryRecorded);
        Assert.True(completed.OutboxEnqueued);
        Assert.Equal(completed.Rewards!.ExperiencePerMember, restoredHero.Experience);
        Assert.Equal(completed.Rewards.Silver, target.State.Currency.Silver);
        Assert.Equal(1, target.State.Inventory.GetStack(dropItem).Quantity);
        var historyEntry = Assert.Single(target.State.BattleHistory.Entries);
        Assert.Equal(completed.RunId, historyEntry.RunId);
        Assert.Single(target.State.OnlineBattleReports.Entries);

        // 同 RunId 重入：自动恢复后再 Resume/Complete 只返回同一历史条目，不再发奖。
        var replayByResume = target.BattleService.ResumeBattle(request);
        var replayByComplete = target.BattleService.CompleteBattle(battleState, request, isWin: true);
        Assert.Equal(historyEntry.EntryNumber, replayByResume.HistoryEntry!.EntryNumber);
        Assert.Equal(historyEntry.EntryNumber, replayByComplete.HistoryEntry!.EntryNumber);
        Assert.Equal(completed.Rewards.ExperiencePerMember, restoredHero.Experience);
        Assert.Equal(1, target.State.Inventory.GetStack(dropItem).Quantity);
        Assert.Single(target.State.BattleHistory.Entries);
        Assert.Single(target.State.OnlineBattleReports.Entries);
    }

    [Fact]
    public void ResumeBattle_ContextMissingLegacyShape_ThrowsInsteadOfSilentlyCompletingExperience()
    {
        var (session, _, request) = CreateBattle("battle_run_context_missing");
        var hero = session.State.Party.GetMember("hero");
        var entry = session.State.BattleSettlementLedger.GetOrCreate(
            request.RunId!,
            request.BattleId,
            BattleResultProjectionOutcomes.Win);
        entry.SetRewards(new BattleSettlementLedgerRewards(
            ExperiencePerMember: 25,
            Silver: 40,
            Gold: 0,
            Drops: []));
        // 模拟 v45 损坏日志：资源阶段已标记，但上下文与奖励角色列表从未落盘。
        entry.MarkResourcesSynced();

        var error = Assert.Throws<InvalidOperationException>(
            () => session.BattleService.ResumeBattle(request));

        Assert.Contains("battle_settlement_context_missing", error.Message, StringComparison.Ordinal);
        Assert.False(entry.ExperienceApplied);
        Assert.False(entry.CurrencyApplied);
        Assert.False(entry.RewardsApplied);
        Assert.Equal(0, hero.Experience);
        Assert.Equal(0, session.State.Currency.Silver);
        Assert.Empty(session.State.BattleHistory.Entries);
        Assert.Empty(session.State.OnlineBattleReports.Entries);
        Assert.Equal(BattleSettlementLedgerStatuses.Pending, entry.Status);
    }

    [Fact]
    public void ResumeBattle_WinFinalizedWithoutRewardsOrHistory_ThrowsInsteadOfFabricatingZeroReward()
    {
        var (session, _, request) = CreateBattle("battle_run_zero_reward_corrupt");
        var hero = session.State.Party.GetMember("hero");
        var entry = session.State.BattleSettlementLedger.GetOrCreate(
            request.RunId!,
            request.BattleId,
            BattleResultProjectionOutcomes.Win);
        entry.EnsureSettlementContext(
            [hero.Id],
            [new BattleSettlementLedgerPlayerResource(hero.Id, hero.CurrentHp, hero.CurrentMp)],
            [hero.Id]);
        entry.MarkRewardsFinalized();

        var error = Assert.Throws<InvalidOperationException>(
            () => session.BattleService.ResumeBattle(request));

        Assert.Contains("battle_settlement_rewards_missing", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, hero.Experience);
        Assert.Empty(session.State.BattleHistory.Entries);
        Assert.Empty(session.State.OnlineBattleReports.Entries);
        Assert.Equal(BattleSettlementLedgerStatuses.Pending, entry.Status);
    }

    [Fact]
    public void SaveGameService_LoadSave_ContextMissingPendingLedger_RejectsInsteadOfSilentlyCompleting()
    {
        var (session, _, request) = CreateBattle("battle_run_context_missing_load");
        var entry = session.State.BattleSettlementLedger.GetOrCreate(
            request.RunId!,
            request.BattleId,
            BattleResultProjectionOutcomes.Win);
        entry.SetRewards(new BattleSettlementLedgerRewards(
            ExperiencePerMember: 25,
            Silver: 40,
            Gold: 0,
            Drops: []));
        entry.MarkResourcesSynced();

        var save = JsonRoundTrip(session.SaveGameService.CreateSave());
        var target = NewTargetSession(session);

        var error = Assert.Throws<InvalidOperationException>(
            () => target.SaveGameService.LoadSave(save));

        Assert.Contains("battle_settlement_resume_failed", error.Message, StringComparison.Ordinal);
        Assert.Contains("battle_settlement_context_missing", error.Message, StringComparison.Ordinal);
        var targetEntry = Assert.Single(target.State.BattleSettlementLedger.Entries);
        Assert.False(targetEntry.ExperienceApplied);
        Assert.Equal(BattleSettlementLedgerStatuses.Pending, targetEntry.Status);
        Assert.Equal(0, target.State.Party.GetMember("hero").Experience);
        Assert.Empty(target.State.BattleHistory.Entries);
    }

    [Fact]
    public void SaveGameService_LoadSave_RejectsV45SaveInsteadOfGuessingMissingSettlementContext()
    {
        var (session, _, request) = CreateBattle("battle_run_v45_rejected");
        var entry = session.State.BattleSettlementLedger.GetOrCreate(
            request.RunId!,
            request.BattleId,
            BattleResultProjectionOutcomes.Win);
        entry.SetRewards(new BattleSettlementLedgerRewards(
            ExperiencePerMember: 25,
            Silver: 40,
            Gold: 0,
            Drops: []));
        entry.MarkResourcesSynced();

        var legacySave = session.SaveGameService.CreateSave() with { Version = 45 };
        var target = NewTargetSession(session);

        var error = Assert.Throws<SaveMigrationException>(
            () => target.SaveGameService.LoadSave(legacySave));

        Assert.Equal(SaveDiagnosticCodes.VersionUnsupported, error.Code);
        Assert.Equal(45, error.FromVersion);
        Assert.Equal(SaveGame.CurrentVersion, error.ToVersion);
        Assert.Empty(target.State.BattleSettlementLedger.Entries);
        Assert.Empty(target.State.BattleHistory.Entries);
    }

    [Fact]
    public void GrantTalentAffix_RealJsonRoundTrip_LoadSaveRebindsDefinitionBeforeEquipmentCreation()
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition(
            "hero",
            stats: new Dictionary<StatType, int>
            {
                [StatType.MaxHp] = 300,
                [StatType.MaxMp] = 90,
            });
        var talent = new TalentDefinition
        {
            Id = "talent_json_roundtrip",
            Name = "talent_json_roundtrip",
        };
        var equipment = TestContentFactory.CreateEquipment("equipment_json_roundtrip");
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
            "battle_run_talent_json",
            "battle_talent_json",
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
                            "roll_talent_json",
                            EquipmentRandomAffixKind.Talent,
                            [new GrantTalentAffix(talent.Id)]),
                    ]),
            ]));
        entry.EnsureSettlementContext(
            [hero.Id],
            [new BattleSettlementLedgerPlayerResource(hero.Id, hero.CurrentHp, hero.CurrentMp)],
            [hero.Id]);

        var save = session.SaveGameService.CreateSave();
        var json = JsonSerializer.Serialize(save, GameJson.Default);
        Assert.Contains("\"type\":\"grant_talent\"", json, StringComparison.Ordinal);
        var roundTripped = JsonSerializer.Deserialize<SaveGame>(json, GameJson.Default);
        Assert.NotNull(roundTripped);

        var target = NewTargetSession(session);
        target.SaveGameService.LoadSave(roundTripped!);

        var restoredEntry = Assert.Single(target.State.BattleSettlementLedger.Entries);
        Assert.Equal(BattleSettlementLedgerStatuses.Completed, restoredEntry.Status);
        Assert.True(restoredEntry.RewardsFinalized);
        var restoredDrop = Assert.Single(restoredEntry.Rewards!.Drops);
        var restoredRoll = Assert.Single(restoredDrop.Rolls);
        // 关键点：JSON 反序列化后 Talent 为 null（JsonIgnore），必须在生产恢复流程中重新绑定。
        var restoredAffix = Assert.IsType<GrantTalentAffix>(Assert.Single(restoredRoll.Affixes));
        Assert.Equal(talent.Id, restoredAffix.Talent.Id);
        Assert.Same(talent, restoredAffix.Talent);

        var inventoryEntry = Assert.IsType<EquipmentInstanceInventoryEntry>(
            Assert.Single(target.State.Inventory.Entries));
        var equipmentAffix = Assert.IsType<GrantTalentAffix>(
            Assert.Single(inventoryEntry.Equipment.ExtraAffixes));
        Assert.Equal(talent.Id, equipmentAffix.Talent.Id);
        Assert.Same(talent, equipmentAffix.Talent);
        Assert.Single(target.State.BattleHistory.Entries);
        Assert.Single(target.State.OnlineBattleReports.Entries);
    }

    [Fact]
    public void SaveGameService_LoadSave_ResumeFailureThenRetry_CompletesWithoutDuplicates()
    {
        var (session, battleState, request) = CreateBattle("battle_run_resume_retry");
        var hero = session.State.Party.GetMember("hero");

        using (session.Events.Subscribe<BattleHistoryChangedEvent>(_ =>
                   throw new InvalidOperationException("injected resume history failure")))
        {
            Assert.Throws<InvalidOperationException>(
                () => session.BattleService.CompleteBattle(battleState, request, isWin: true));
        }

        var experience = hero.Experience;
        var save = JsonRoundTrip(session.SaveGameService.CreateSave());
        var target = NewTargetSession(session);

        using (target.Events.Subscribe<OnlineBattleReportQueueChangedEvent>(_ =>
                   throw new InvalidOperationException("injected load-time outbox failure")))
        {
            var error = Assert.Throws<InvalidOperationException>(
                () => target.SaveGameService.LoadSave(save));
            Assert.Contains("battle_settlement_resume_failed", error.Message, StringComparison.Ordinal);
        }

        // 第一次读档在 outbox 事件处失败：历史/奖励事实已存在，但日志仍为 Pending。
        var failedEntry = Assert.Single(target.State.BattleSettlementLedger.Entries);
        Assert.Equal(BattleSettlementLedgerStatuses.Pending, failedEntry.Status);

        // 重试读档：从同一份存档重新恢复，必须只补缺失阶段，不重复经验/历史/outbox。
        target.SaveGameService.LoadSave(save);

        var completed = Assert.Single(target.State.BattleSettlementLedger.Entries);
        Assert.Equal(BattleSettlementLedgerStatuses.Completed, completed.Status);
        Assert.True(completed.HistoryRecorded);
        Assert.True(completed.OutboxEnqueued);
        Assert.Equal(experience, target.State.Party.GetMember("hero").Experience);
        Assert.Single(target.State.BattleHistory.Entries);
        Assert.Single(target.State.OnlineBattleReports.Entries);
    }

    [Fact]
    public void CompleteBattle_CurrencyEventFailure_RetryDoesNotDuplicateCurrency()
    {
        var (session, battleState, request) = CreateBattle("battle_run_currency_failure");

        using (session.Events.Subscribe<CurrencyChangedEvent>(_ =>
                   throw new InvalidOperationException("injected currency failure")))
        {
            var error = Assert.Throws<InvalidOperationException>(
                () => session.BattleService.CompleteBattle(battleState, request, isWin: true));
            Assert.Contains("injected currency failure", error.Message, StringComparison.Ordinal);
        }

        var pending = Assert.Single(session.State.BattleSettlementLedger.Entries);
        Assert.True(pending.CurrencyApplied);
        Assert.NotNull(pending.Rewards);
        var silver = session.State.Currency.Silver;
        var gold = session.State.Currency.Gold;
        Assert.Equal(pending.Rewards!.Silver, silver);
        Assert.Equal(pending.Rewards.Gold, gold);

        var retried = session.BattleService.CompleteBattle(battleState, request, isWin: true);

        Assert.NotNull(retried.HistoryEntry);
        Assert.Equal(silver, session.State.Currency.Silver);
        Assert.Equal(gold, session.State.Currency.Gold);
        Assert.Single(session.State.BattleHistory.Entries);
        Assert.Single(session.State.OnlineBattleReports.Entries);
        Assert.Equal(BattleSettlementLedgerStatuses.Completed, pending.Status);
    }

    [Fact]
    public void CompleteBattle_InventoryEventFailure_RetryDoesNotDuplicateDrops()
    {
        var dropItem = new NormalItemDefinition
        {
            Id = "inventory_failure_drop",
            Name = "Inventory Failure Drop",
            Level = 1,
            CanDrop = true,
        };
        var (session, battleState, request) = CreateBattle(
            "battle_run_inventory_failure",
            items: [dropItem],
            dropChance: 1d);

        using (session.Events.Subscribe<InventoryChangedEvent>(_ =>
                   throw new InvalidOperationException("injected inventory failure")))
        {
            var error = Assert.Throws<InvalidOperationException>(
                () => session.BattleService.CompleteBattle(battleState, request, isWin: true));
            Assert.Contains("injected inventory failure", error.Message, StringComparison.Ordinal);
        }

        var pending = Assert.Single(session.State.BattleSettlementLedger.Entries);
        Assert.Equal(1, pending.AppliedDropCount);
        Assert.Equal(1, session.State.Inventory.GetStack(dropItem).Quantity);

        var retried = session.BattleService.CompleteBattle(battleState, request, isWin: true);

        Assert.NotNull(retried.HistoryEntry);
        Assert.Equal(1, pending.AppliedDropCount);
        Assert.Equal(1, session.State.Inventory.GetStack(dropItem).Quantity);
        Assert.Single(session.State.BattleHistory.Entries);
        Assert.Single(session.State.OnlineBattleReports.Entries);
        Assert.Equal(BattleSettlementLedgerStatuses.Completed, pending.Status);
    }
}
