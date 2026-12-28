using System.Text.Json;
using Game.Application;
using Game.Core.Duel;
using Game.Core.Home;
using Game.Core.Model;
using Game.Core.Persistence;
using Game.Core.Romance;
using Game.Core.Serialization;
using Game.Infrastructure.Persistence;
using Xunit;

using Game.Foundation.Serialization;
using Game.Foundation.Hosting.Persistence;

namespace Game.Tests.Persistence;

/// <summary>
/// 存档深层字段语义校验：战斗记录、战斗结算账、情缘、宅邸（HomeState）、卡牌对决。
/// 每个非法值都必须满足四件事：<c>TryLoad</c> 返回 false、原因为 <c>InvalidFormat</c>、
/// <c>CanLoad == false</c>、绕过存储层直接 <c>SaveGameService.LoadSave</c> 时只抛带错误列表的
/// <see cref="SaveGameValidationException"/>（而不是 <c>ArgumentOutOfRangeException</c> /
/// <c>NullReferenceException</c> 之类的裸异常）。
/// 每个块同时给出“合法存档仍能加载”的对照，证明没有误伤。
/// </summary>
public sealed class SaveGameDeepValidationTests : IDisposable
{
    private readonly string _root = PersistenceTestSupport.CreateTempRoot();

    private string SlotPath => Path.Combine(_root, "saves", "save-slot-1.json");

    private LocalSaveStore CreateStore() =>
        new(new FileSystemUserDirectory(_root), PersistenceTestSupport.CreateTypicalSave, NullDiagnosticLogger.Instance);

    private void WriteSave(SaveGame save)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SlotPath)!);
        var envelope = new LocalSaveEnvelope(
            LocalSaveEnvelope.CurrentVersion,
            save,
            new DateTimeOffset(2026, 12, 3, 8, 0, 0, TimeSpan.Zero));
        File.WriteAllText(SlotPath, JsonSerializer.Serialize(envelope, GameJson.Default));
    }

    /// <summary>非法存档：存储层判 InvalidFormat、CanLoad=false，恢复层抛结构化异常且错误信息指名字段。</summary>
    private void AssertRejected(SaveGame tampered, string expectedPathFragment)
    {
        Assert.False(SaveGameValidation.TryValidate(tampered, out var validationErrors));
        Assert.Contains(validationErrors, error => error.Contains(expectedPathFragment, StringComparison.Ordinal));

        WriteSave(tampered);
        var store = CreateStore();

        Assert.False(store.TryLoad(1, out var envelope, out var failureReason));
        Assert.Null(envelope);
        Assert.Equal(LocalSaveReadFailureReason.InvalidFormat, failureReason);

        var summary = store.GetSlotSummary(1);
        Assert.False(summary.CanLoad);
        Assert.Equal(LocalSaveReadFailureReason.InvalidFormat, summary.FailureReason);

        var session = PersistenceTestSupport.CreateSession(0, 1);
        var exception = Assert.Throws<SaveGameValidationException>(
            () => session.SaveGameService.LoadSave(tampered));
        Assert.Contains(exception.Errors, error => error.Contains(expectedPathFragment, StringComparison.Ordinal));
    }

    /// <summary>合法存档：校验通过、存储层可加载、恢复层可加载（证明新校验没有误伤）。</summary>
    private void AssertLoads(SaveGame save)
    {
        Assert.True(SaveGameValidation.TryValidate(save, out var errors), string.Join("; ", errors));
        Assert.Empty(errors);

        WriteSave(save);
        var store = CreateStore();
        Assert.True(store.TryLoad(1, out var envelope, out var failureReason), failureReason.ToString());
        Assert.Equal(LocalSaveReadFailureReason.None, failureReason);
        Assert.True(store.GetSlotSummary(1).CanLoad);

        var session = PersistenceTestSupport.CreateSession(0, 1);
        session.SaveGameService.LoadSave(envelope!.SaveGame);
    }

    // ------------------------------------------------------------------
    // 夹具数据：五块各自一份“合法”的深层状态
    // ------------------------------------------------------------------

    private static SaveGame TypedSave => PersistenceTestSupport.CreateTypicalSave();

    private static BattleHistoryUnitSnapshotRecord ValidUnit => new(
        UnitId: "hero",
        CharacterId: "hero",
        Name: "李逍遥",
        Team: 1,
        X: 0,
        Y: 0,
        Facing: "down",
        MaxHp: 300,
        Hp: 230,
        MaxMp: 90,
        Mp: 31,
        Rage: 0,
        IsAlive: true,
        ActionGauge: 100d,
        BuffIds: ["buff_a"]);

    private static BattleHistorySessionSummaryRecord CreateValidSession(int gridWidth = 4) => new(
        GridWidth: gridWidth,
        GridHeight: 4,
        Topology: "square",
        Tick: 12,
        ActionCount: 7,
        EventCount: 1,
        InitialUnits: [ValidUnit],
        FinalUnits: [ValidUnit],
        EventCounts: [new BattleHistoryEventCountRecord("move", 2)],
        EventTrace:
        [
            new BattleHistoryEventTraceRecord(
                Index: 1,
                Kind: "attack",
                UnitId: "hero",
                Detail: "detail",
                Timing: "before",
                SkillId: "skill_a",
                SkillName: "Skill",
                Damage: 10,
                IsCritical: false,
                RestoredHp: 0,
                RestoredMp: 0),
        ],
        CommandTrace:
        [
            new BattleHistoryCommandTraceRecord(
                Index: 1,
                Tick: 0,
                ActionSerial: 1,
                Kind: "attack",
                UnitId: "hero",
                SourceX: 0,
                SourceY: 0,
                TargetX: 3,
                TargetY: 0,
                TargetUnitId: "enemy",
                SkillId: "skill_a",
                ResolvedSkillId: null,
                ItemId: null,
                Path: [new BattleHistoryCommandPathStepRecord(1, 0)],
                EventStartIndex: 0,
                EventCount: 1),
        ],
        RandomSeed: 12345);

    private static BattleHistoryEntryRecord CreateValidHistoryEntry(
        string runId = "battle_run_00000001",
        long entryNumber = 1,
        BattleHistorySettlementRecord? settlement = null,
        BattleHistorySessionSummaryRecord? session = null) => new(
        EntryNumber: entryNumber,
        RunId: runId,
        Timestamp: new ClockRecord(2026, 12, 1, TimeSlot.Chen),
        Kind: BattleHistoryEntryKinds.Completion,
        Source: BattleHistorySources.Ordinary,
        Outcome: "win",
        BattleId: "battle_gate",
        SelectedCharacterIds: ["hero"],
        EncounterId: null,
        Settlement: settlement ?? new BattleHistorySettlementRecord(
            ExperiencePerMember: 12,
            Silver: 30,
            Gold: 0,
            Drops:
            [
                new BattleHistoryRewardDropRecord(
                    Kind: "stack",
                    ContentId: "item_a",
                    Quantity: 2,
                    Rolls: [new BattleHistoryEquipmentAffixRollRecord("affix_a", "attack_combo")]),
            ]),
        Projection: new BattleHistoryProjectionRecord(false, null, null, null, 0),
        Session: session);

    private static BattleHistoryRecord CreateValidHistory() => new(
        Entries: [CreateValidHistoryEntry()],
        NextEntryNumber: 2,
        NextRunNumber: 2);

    private static BattleSettlementLedgerEntryRecord CreateValidLedgerEntry(
        int appliedDropCount = 1,
        string status = BattleSettlementLedgerStatuses.Completed,
        int rewardSilver = 30,
        long? historyEntryNumber = 1) => new(
        RunId: "battle_run_00000001",
        BattleId: "battle_gate",
        Outcome: "win",
        Status: status,
        Rewards: new BattleSettlementLedgerRewardsRecord(
            ExperiencePerMember: 12,
            Silver: rewardSilver,
            Gold: 0,
            Drops:
            [
                new BattleSettlementLedgerRewardDropRecord(
                    Kind: "stack",
                    ContentId: "item_a",
                    Quantity: 2,
                    Rolls: []),
            ]),
        ResourcesSynced: true,
        ExperienceApplied: true,
        AppliedExperienceCharacterIds: ["hero"],
        CurrencyApplied: true,
        AppliedDropCount: appliedDropCount,
        RewardsApplied: true,
        HistoryRecorded: true,
        HistoryEntryNumber: historyEntryNumber,
        OutboxEnqueued: true,
        HasSettlementContext: true,
        RewardCharacterIds: ["hero"],
        PlayerResources: [new BattleSettlementLedgerPlayerResourceRecord("hero", 230, 31)],
        SelectedCharacterIds: ["hero"],
        RewardsFinalized: true,
        Source: "ordinary");

    private static BattleSettlementLedgerRecord CreateValidLedger() =>
        new(Entries: [CreateValidLedgerEntry()]);

    private static RomanceStateRecord CreateValidRomance() => new(
        Targets: new Dictionary<string, RomanceTargetRecord>(StringComparer.Ordinal)
        {
            ["heroine_a"] = new RomanceTargetRecord(120, 80, 0, RomanceStage.Acquainted, ["met"]),
        });

    private static RunFeatureStatesRecord CreateValidFeatures() =>
        TypedSave.RunFeatureStates! with
        {
            Home = TypedSave.RunFeatureStates!.Home with
            {
                Level = 3,
                SpiritEnergy = 40,
                MaxSpiritEnergy = 100,
                BuildingLevels = new Dictionary<BuildingType, int> { [BuildingType.AlchemyRoom] = 2 },
            },
        };

    private static CardDuelStateRecord CreateValidCardDuel() => new(
        Deck: Enumerable.Repeat(3, 16).ToList(),
        PlayerHand: [2, 5],
        DealerHand: [7, 9],
        Phase: CardDuelPhase.PlayerTurn,
        Outcome: null,
        Events:
        [
            new CardDuelEventRecord(1, "player_drawn", "card 2"),
            new CardDuelEventRecord(2, "dealer_drawn", "card 7"),
        ]);

    private static SaveGame WithHistory(BattleHistoryRecord history) => TypedSave with { BattleHistory = history };

    private static SaveGame WithLedger(BattleSettlementLedgerRecord ledger) =>
        TypedSave with { BattleSettlementLedger = ledger };

    private static SaveGame WithRomance(RomanceStateRecord romance) => TypedSave with { RomanceState = romance };

    private static SaveGame WithFeatures(RunFeatureStatesRecord features) =>
        TypedSave with { RunFeatureStates = features };

    private static SaveGame WithCardDuel(CardDuelStateRecord cardDuel) =>
        WithFeatures(CreateValidFeatures() with { CardDuel = cardDuel });

    // ------------------------------------------------------------------
    // 1. 战斗记录 BattleHistory
    // ------------------------------------------------------------------

    [Fact]
    public void BattleHistory_ValidRecord_StillLoads()
    {
        var save = WithHistory(CreateValidHistory() with
        {
            Entries = [CreateValidHistoryEntry(session: CreateValidSession())],
        });

        AssertLoads(save);
    }

    [Fact]
    public void BattleHistory_NegativeTraceDamage_IsRejectedAsInvalidFormat()
    {
        var session = CreateValidSession() with
        {
            EventTrace =
            [
                new BattleHistoryEventTraceRecord(1, "attack", "hero", null, null, null, null, -1, false, null, null),
            ],
        };
        var history = CreateValidHistory() with
        {
            Entries = [CreateValidHistoryEntry(session: session)],
        };

        AssertRejected(WithHistory(history), "BattleHistory.Entries[0].Session.EventTrace[0].Damage");
    }

    [Fact]
    public void BattleHistory_ZeroGridWidth_IsRejectedAsInvalidFormat()
    {
        var history = CreateValidHistory() with
        {
            Entries = [CreateValidHistoryEntry(session: CreateValidSession(gridWidth: 0))],
        };

        AssertRejected(WithHistory(history), "BattleHistory.Entries[0].Session.GridWidth");
    }

    [Fact]
    public void BattleHistory_BlankRunId_IsRejectedAsInvalidFormat()
    {
        var history = CreateValidHistory() with
        {
            Entries = [CreateValidHistoryEntry(runId: "   ")],
        };

        AssertRejected(WithHistory(history), "BattleHistory.Entries[0].RunId");
    }

    [Fact]
    public void BattleHistory_UnpairedCommandPosition_IsRejectedAsInvalidFormat()
    {
        var session = CreateValidSession() with
        {
            CommandTrace =
            [
                new BattleHistoryCommandTraceRecord(
                    1, 0, 1, "attack", "hero",
                    SourceX: 0, SourceY: null,
                    TargetX: null, TargetY: null,
                    TargetUnitId: null, SkillId: null, ResolvedSkillId: null, ItemId: null,
                    Path: [], EventStartIndex: 0, EventCount: 0),
            ],
        };
        var history = CreateValidHistory() with
        {
            Entries = [CreateValidHistoryEntry(session: session)],
        };

        AssertRejected(WithHistory(history), "BattleHistory.Entries[0].Session.CommandTrace[0].SourceX");
    }

    [Fact]
    public void BattleHistory_NegativeSettlementSilver_IsRejectedAsInvalidFormat()
    {
        var settlement = new BattleHistorySettlementRecord(12, -30, 0, []);
        var history = CreateValidHistory() with
        {
            Entries = [CreateValidHistoryEntry(settlement: settlement)],
        };

        AssertRejected(WithHistory(history), "BattleHistory.Entries[0].Settlement.Silver");
    }

    // ------------------------------------------------------------------
    // 2. 战斗结算账 BattleSettlementLedger
    // ------------------------------------------------------------------

    [Fact]
    public void BattleSettlementLedger_ValidRecord_StillLoads() => AssertLoads(WithLedger(CreateValidLedger()));

    [Fact]
    public void BattleSettlementLedger_NegativeAppliedDropCount_IsRejectedAsInvalidFormat()
    {
        var ledger = new BattleSettlementLedgerRecord([CreateValidLedgerEntry(appliedDropCount: -1)]);

        AssertRejected(WithLedger(ledger), "BattleSettlementLedger.Entries[0].AppliedDropCount");
    }

    [Fact]
    public void BattleSettlementLedger_BlankBattleId_IsRejectedAsInvalidFormat()
    {
        var entry = CreateValidLedgerEntry() with { BattleId = " " };
        var ledger = new BattleSettlementLedgerRecord([entry]);

        AssertRejected(WithLedger(ledger), "BattleSettlementLedger.Entries[0].BattleId");
    }

    [Fact]
    public void BattleSettlementLedger_UnknownStatus_IsRejectedAsInvalidFormat()
    {
        var ledger = new BattleSettlementLedgerRecord([CreateValidLedgerEntry(status: "archived")]);

        AssertRejected(WithLedger(ledger), "BattleSettlementLedger.Entries[0].Status");
    }

    [Fact]
    public void BattleSettlementLedger_NegativeRewardSilver_IsRejectedAsInvalidFormat()
    {
        var ledger = new BattleSettlementLedgerRecord([CreateValidLedgerEntry(rewardSilver: -5)]);

        AssertRejected(WithLedger(ledger), "BattleSettlementLedger.Entries[0].Rewards.Silver");
    }

    [Fact]
    public void BattleSettlementLedger_ZeroHistoryEntryNumber_IsRejectedAsInvalidFormat()
    {
        var ledger = new BattleSettlementLedgerRecord([CreateValidLedgerEntry(historyEntryNumber: 0)]);

        AssertRejected(WithLedger(ledger), "BattleSettlementLedger.Entries[0].HistoryEntryNumber");
    }

    // ------------------------------------------------------------------
    // 3. 情缘 Romance
    // ------------------------------------------------------------------

    [Fact]
    public void Romance_ValidRecord_StillLoads() => AssertLoads(WithRomance(CreateValidRomance()));

    [Fact]
    public void Romance_UndefinedStage_IsRejectedAsInvalidFormat()
    {
        var romance = new RomanceStateRecord(new Dictionary<string, RomanceTargetRecord>
        {
            ["heroine_a"] = new RomanceTargetRecord(120, 80, 0, (RomanceStage)99),
        });

        AssertRejected(WithRomance(romance), "Romance.Targets['heroine_a'].Stage");
    }

    [Fact]
    public void Romance_NegativeAffection_IsRejectedAsInvalidFormat()
    {
        var romance = new RomanceStateRecord(new Dictionary<string, RomanceTargetRecord>
        {
            ["heroine_a"] = new RomanceTargetRecord(-1, 80, 0, RomanceStage.Acquainted),
        });

        AssertRejected(WithRomance(romance), "Romance.Targets['heroine_a'].Affection");
    }

    [Fact]
    public void Romance_BlankFlag_IsRejectedAsInvalidFormat()
    {
        var romance = new RomanceStateRecord(new Dictionary<string, RomanceTargetRecord>
        {
            ["heroine_a"] = new RomanceTargetRecord(120, 80, 0, RomanceStage.Acquainted, [" "]),
        });

        AssertRejected(WithRomance(romance), "Romance.Targets['heroine_a'].Flags");
    }

    [Fact]
    public void Romance_BlankTargetId_IsRejectedAsInvalidFormat()
    {
        var romance = new RomanceStateRecord(new Dictionary<string, RomanceTargetRecord>
        {
            [" "] = new RomanceTargetRecord(120, 80, 0, RomanceStage.Acquainted),
        });

        AssertRejected(WithRomance(romance), "Romance.Targets.Key");
    }

    // ------------------------------------------------------------------
    // 4. 宅邸 Home
    // ------------------------------------------------------------------

    [Fact]
    public void Home_ValidRecord_StillLoads() => AssertLoads(WithFeatures(CreateValidFeatures()));

    [Fact]
    public void Home_LevelAboveRuleMaximum_IsRejectedAsInvalidFormat()
    {
        var features = CreateValidFeatures() with
        {
            Home = CreateValidFeatures().Home with { Level = 6 },
        };

        AssertRejected(WithFeatures(features), "Home.Level");
    }

    [Fact]
    public void Home_BuildingLevelAboveRuleMaximum_IsRejectedAsInvalidFormat()
    {
        var features = CreateValidFeatures() with
        {
            Home = CreateValidFeatures().Home with
            {
                BuildingLevels = new Dictionary<BuildingType, int> { [BuildingType.AlchemyRoom] = 6 },
            },
        };

        AssertRejected(WithFeatures(features), "Home.BuildingLevels['AlchemyRoom']");
    }

    [Fact]
    public void Home_NegativeSpiritEnergy_IsRejectedAsInvalidFormat()
    {
        var features = CreateValidFeatures() with
        {
            Home = CreateValidFeatures().Home with { SpiritEnergy = -1 },
        };

        AssertRejected(WithFeatures(features), "Home.SpiritEnergy");
    }

    [Fact]
    public void Home_NullBuildingLevels_IsRejectedAsInvalidFormat()
    {
        var features = CreateValidFeatures() with
        {
            Home = CreateValidFeatures().Home with { BuildingLevels = null! },
        };

        AssertRejected(WithFeatures(features), "Home.BuildingLevels");
    }

    // ------------------------------------------------------------------
    // 5. 卡牌对决 CardDuel
    // ------------------------------------------------------------------

    [Fact]
    public void CardDuel_ValidRecord_StillLoads() => AssertLoads(WithCardDuel(CreateValidCardDuel()));

    [Fact]
    public void CardDuel_NullDeck_IsRejectedAsInvalidFormat()
    {
        var cardDuel = CreateValidCardDuel() with { Deck = null! };

        AssertRejected(WithCardDuel(cardDuel), "CardDuel.Deck");
    }

    [Fact]
    public void CardDuel_CardValueAboveMaximum_IsRejectedAsInvalidFormat()
    {
        var cardDuel = CreateValidCardDuel() with { PlayerHand = [2, 14] };

        AssertRejected(WithCardDuel(cardDuel), "CardDuel.PlayerHand[1]");
    }

    [Fact]
    public void CardDuel_NegativeCardValue_IsRejectedAsInvalidFormat()
    {
        var cardDuel = CreateValidCardDuel() with { DealerHand = [0, 7] };

        AssertRejected(WithCardDuel(cardDuel), "CardDuel.DealerHand[0]");
    }

    [Fact]
    public void CardDuel_UndefinedPhase_IsRejectedAsInvalidFormat()
    {
        var cardDuel = CreateValidCardDuel() with { Phase = (CardDuelPhase)99 };

        AssertRejected(WithCardDuel(cardDuel), "CardDuel.Phase");
    }

    [Fact]
    public void CardDuel_ZeroEventSequence_IsRejectedAsInvalidFormat()
    {
        var cardDuel = CreateValidCardDuel() with
        {
            Events = [new CardDuelEventRecord(0, "player_drawn", "card 2")],
        };

        AssertRejected(WithCardDuel(cardDuel), "CardDuel.Events[0].Sequence");
    }

    public void Dispose() => PersistenceTestSupport.DeleteTempRoot(_root);
}
