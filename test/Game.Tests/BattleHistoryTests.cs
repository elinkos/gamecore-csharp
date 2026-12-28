using System.Text.Json;
using Game.Application;
using Game.Core.Affix;
using Game.Core.Battle;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Persistence;
using Game.Core.Serialization;

using Game.Foundation.Serialization;

namespace Game.Tests;

public sealed class BattleHistoryTests
{
    [Fact]
    public void CompleteBattle_WritesDurableCompletionHistory()
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition(
            "hero",
            stats: new Dictionary<StatType, int>
            {
                [StatType.MaxHp] = 300,
                [StatType.MaxMp] = 90,
            });
        var enemyDefinition = TestContentFactory.CreateCharacterDefinition("enemy", level: 3);
        var battle = new BattleDefinition
        {
            Id = "battle_gate",
            Name = "Gate Battle",
            MapId = "map_gate",
            Participants = [],
        };
        var repository = TestContentFactory.CreateRepository(
            characters: [heroDefinition, enemyDefinition],
            battles: [battle]);
        var state = new GameState();
        var hero = TestContentFactory.CreateCharacterInstance(
            "hero",
            heroDefinition,
            state.EquipmentInstanceFactory);
        state.Party.AddMember(hero);
        var enemy = TestContentFactory.CreateCharacterInstance("enemy", enemyDefinition);
        var session = new GameSession(
            state,
            repository,
            config: new GameConfig
            {
                BattleGoldDropChance = 0d,
                OrdinaryBattleDropChance = 0d,
            });
        var battleState = new BattleState(
            new BattleGrid(4, 4),
            [
                new BattleUnit("hero", hero, 1, new GridPosition(0, 0), hp: 230, mp: 31),
                new BattleUnit("enemy", enemy, 2, new GridPosition(3, 0), hp: 0),
            ]);
        battleState.GetUnit("hero").ActionGauge = 100;
        new BattleEngine().BeginAction(battleState, "hero");
        var request = new OrdinaryBattleRequest(battle.Id, [hero.Id]);

        var result = session.BattleService.CompleteBattle(battleState, request, isWin: true);

        var entry = Assert.Single(state.BattleHistory.Entries);
        Assert.Same(entry, result.HistoryEntry);
        Assert.Equal(1, entry.EntryNumber);
        Assert.Equal("battle_run_00000001", entry.RunId);
        Assert.Equal(BattleHistoryEntryKinds.Completion, entry.Kind);
        Assert.Equal(BattleHistorySources.Ordinary, entry.Source);
        Assert.Equal(BattleResultProjectionOutcomes.Win, entry.Outcome);
        Assert.Equal(battle.Id, entry.BattleId);
        Assert.Null(entry.EncounterId);
        Assert.Equal([hero.Id], entry.SelectedCharacterIds);
        Assert.NotNull(entry.Settlement);
        Assert.Equal(result.Settlement!.ExperiencePerMember, entry.Settlement!.ExperiencePerMember);
        Assert.Equal(result.Settlement.Silver, entry.Settlement.Silver);
        Assert.Equal(result.Settlement.Gold, entry.Settlement.Gold);
        Assert.Empty(entry.Settlement.Drops);
        Assert.Null(entry.Projection);
        Assert.NotNull(entry.Session);
        Assert.Equal(4, entry.Session!.GridWidth);
        Assert.Equal(4, entry.Session.GridHeight);
        Assert.Equal(BattleGridTopologyIds.HexPointy, entry.Session.Topology);
        Assert.Equal(1, entry.Session.ActionCount);
        Assert.Equal(1, entry.Session.EventCount);
        Assert.Equal(2, entry.Session.InitialUnits.Count);
        Assert.Equal(2, entry.Session.FinalUnits.Count);
        Assert.Contains(entry.Session.FinalUnits, unit =>
            unit.UnitId == "enemy" &&
            unit.CharacterId == "enemy" &&
            !unit.IsAlive &&
            unit.Position == new GridPosition(3, 0));
        var eventCount = Assert.Single(entry.Session.EventCounts);
        Assert.Equal(nameof(BattleEventKind.ActionStarted), eventCount.Kind);
        Assert.Equal(1, eventCount.Count);
        var trace = Assert.Single(entry.Session.EventTrace);
        Assert.Equal(1, trace.Index);
        Assert.Equal(nameof(BattleEventKind.ActionStarted), trace.Kind);
        Assert.Equal("hero", trace.UnitId);
        Assert.Empty(entry.Session.CommandTrace);
        Assert.Equal(0, entry.Session.RandomSeed);

        var queued = Assert.Single(state.OnlineBattleReports.Entries);
        Assert.Equal(entry.RunId, queued.RunId);
        Assert.Null(queued.ActivityId);
        Assert.Equal("xianwu:battle:battle_run_00000001", queued.IdempotencyKey);
        Assert.Equal(OnlineBattleReportQueueStatuses.Pending, queued.Status);
    }

    [Fact]
    public async Task BattleEncounterProjection_WritesDurableProjectionHistory()
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero");
        var allyDefinition = TestContentFactory.CreateCharacterDefinition("ally");
        var battle = CreateBattle("battle_gate", deploySlots: 2);
        var encounter = new BattleEncounterDefinition
        {
            Id = "encounter_gate",
            Name = "Gate Encounter",
            BattleId = battle.Id,
            Deployment = new BattleEncounterDeploymentDefinition
            {
                RequiredCharacterIds = ["hero"],
            },
            ResultProjections =
            [
                new BattleResultProjectionDefinition
                {
                    Outcome = BattleResultProjectionOutcomes.Win,
                    JournalLog = "Gate cleared.",
                    Effects =
                    [
                        new BattleResultCurrencyEffectDefinition
                        {
                            Currency = BattleResultProjectionCurrencies.Silver,
                            Amount = 25,
                        },
                    ],
                    Flow = new InteractionFlowDefinition
                    {
                        Type = InteractionFlowTypes.Story,
                        TargetId = "after_gate",
                    },
                },
            ],
        };
        var repository = TestContentFactory.CreateRepository(
            characters: [heroDefinition, allyDefinition],
            battles: [battle],
            battleEncounters: [encounter],
            storyScripts:
            [
                new Game.Core.Story.StoryScript(
                    1,
                    [new Game.Core.Story.Segment("after_gate", [])]),
            ]);
        var state = new GameState();
        AddPartyMember(state, "hero", heroDefinition);
        AddPartyMember(state, "ally", allyDefinition);
        var session = new GameSession(state, repository);
        var host = new RecordingBattleHost(
            selectedCharacterIds: [["hero", "ally"]],
            battleResults: [true]);

        var result = await session.BattleEncounterFlowService.RunProjectedBattleAsync(
            host,
            encounter.Id);

        Assert.True(result.IsWin);
        var entry = Assert.Single(state.BattleHistory.Entries);
        Assert.Equal(result.BattleResult.RunId, entry.RunId);
        Assert.Equal("battle_run_00000001", entry.RunId);
        Assert.Equal(BattleHistoryEntryKinds.EncounterProjection, entry.Kind);
        Assert.Equal(BattleHistorySources.Encounter, entry.Source);
        Assert.Equal(BattleResultProjectionOutcomes.Win, entry.Outcome);
        Assert.Equal(encounter.Id, entry.EncounterId);
        Assert.Equal(battle.Id, entry.BattleId);
        Assert.Equal(["hero", "ally"], entry.SelectedCharacterIds);
        Assert.Null(entry.Settlement);
        Assert.NotNull(entry.Projection);
        Assert.True(entry.Projection!.HasProjection);
        Assert.Equal(InteractionFlowTypes.Story, entry.Projection.FlowType);
        Assert.Equal("after_gate", entry.Projection.FlowTargetId);
        Assert.Equal("Gate cleared.", entry.Projection.JournalLog);
        Assert.Equal(1, entry.Projection.EffectCount);
        Assert.Equal(25, state.Currency.Silver);
    }

    [Fact]
    public async Task BattleEncounterFlow_CorrelatesCompletionAndProjectionHistoryWithRunId()
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition(
            "hero",
            stats: new Dictionary<StatType, int>
            {
                [StatType.MaxHp] = 300,
                [StatType.MaxMp] = 90,
            });
        var allyDefinition = TestContentFactory.CreateCharacterDefinition("ally");
        var enemyDefinition = TestContentFactory.CreateCharacterDefinition("enemy", level: 3);
        var battle = CreateBattle("battle_gate", deploySlots: 2);
        var encounter = new BattleEncounterDefinition
        {
            Id = "encounter_gate",
            Name = "Gate Encounter",
            BattleId = battle.Id,
            Deployment = new BattleEncounterDeploymentDefinition
            {
                RequiredCharacterIds = ["hero"],
            },
            ResultProjections =
            [
                new BattleResultProjectionDefinition
                {
                    Outcome = BattleResultProjectionOutcomes.Win,
                    JournalLog = "Gate cleared.",
                },
            ],
        };
        var repository = TestContentFactory.CreateRepository(
            characters: [heroDefinition, allyDefinition, enemyDefinition],
            battles: [battle],
            battleEncounters: [encounter]);
        var state = new GameState();
        AddPartyMember(state, "hero", heroDefinition);
        AddPartyMember(state, "ally", allyDefinition);
        var session = new GameSession(
            state,
            repository,
            config: new GameConfig
            {
                BattleGoldDropChance = 0d,
                OrdinaryBattleDropChance = 0d,
            });
        var host = new CompletingBattleHost(
            session,
            selectedCharacterIds: [["hero", "ally"]],
            battleResults: [true]);

        var result = await session.BattleEncounterFlowService.RunProjectedBattleAsync(
            host,
            encounter.Id);

        Assert.True(result.IsWin);
        Assert.Equal("battle_run_00000001", result.BattleResult.RunId);
        var request = Assert.IsType<OrdinaryBattleRequest>(Assert.Single(host.BattleRequests));
        Assert.Equal(result.BattleResult.RunId, request.RunId);

        Assert.Collection(
            state.BattleHistory.Entries,
            completion =>
            {
                Assert.Equal(1, completion.EntryNumber);
                Assert.Equal(result.BattleResult.RunId, completion.RunId);
                Assert.Equal(BattleHistoryEntryKinds.Completion, completion.Kind);
                Assert.Equal(BattleHistorySources.Ordinary, completion.Source);
                Assert.Equal(BattleResultProjectionOutcomes.Win, completion.Outcome);
                Assert.Equal(battle.Id, completion.BattleId);
                Assert.Null(completion.EncounterId);
                Assert.NotNull(completion.Settlement);
                Assert.Null(completion.Projection);
            },
            projection =>
            {
                Assert.Equal(2, projection.EntryNumber);
                Assert.Equal(result.BattleResult.RunId, projection.RunId);
                Assert.Equal(BattleHistoryEntryKinds.EncounterProjection, projection.Kind);
                Assert.Equal(BattleHistorySources.Encounter, projection.Source);
                Assert.Equal(BattleResultProjectionOutcomes.Win, projection.Outcome);
                Assert.Equal(battle.Id, projection.BattleId);
                Assert.Equal(encounter.Id, projection.EncounterId);
                Assert.Null(projection.Settlement);
                Assert.NotNull(projection.Projection);
                Assert.Equal("Gate cleared.", projection.Projection!.JournalLog);
            });

        var report = session.BattleReportService.GetReport(result.BattleResult.RunId);
        Assert.Equal(result.BattleResult.RunId, report.RunId);
        Assert.Equal(battle.Id, report.BattleId);
        Assert.Equal(BattleHistorySources.Ordinary, report.Source);
        Assert.True(report.IsWin);
        Assert.True(report.HasProjection);
        Assert.Equal(encounter.Id, report.EncounterId);
        Assert.Equal(["hero", "ally"], report.SelectedCharacterIds);
        Assert.NotNull(report.Settlement);
        Assert.NotNull(report.Projection);
        Assert.Equal("Gate cleared.", report.Projection!.JournalLog);
        Assert.Equal([1L, 2L], report.Entries.Select(static entry => entry.EntryNumber).ToArray());
    }

    [Fact]
    public void SaveGame_RoundTripsBattleHistory()
    {
        var battleHistory = new BattleHistoryState();
        var clock = ClockState.Restore(new ClockRecord(2, 3, 4, TimeSlot.You));
        battleHistory.Append(
            clock,
            "battle_run_00000007",
            BattleHistoryEntryKinds.Completion,
            BattleHistorySources.Ordinary,
            BattleResultProjectionOutcomes.Win,
            "battle_gate",
            ["hero"],
            settlement: new BattleHistorySettlement(
                ExperiencePerMember: 7,
                Silver: 23,
                Gold: 1,
                Drops:
                [
                    new BattleHistoryRewardDrop(
                        BattleHistoryRewardDropKinds.Stack,
                        "healing_potion",
                        2,
                        Rolls: []),
                    new BattleHistoryRewardDrop(
                        BattleHistoryRewardDropKinds.Equipment,
                        "iron_blade",
                        1,
                        Rolls:
                        [
                            new BattleHistoryEquipmentAffixRoll(
                                "attack_combo",
                                "attack_combo"),
                        ]),
                ]),
            session: CreateHistorySessionSummary());
        battleHistory.Append(
            clock,
            "battle_run_00000007",
            BattleHistoryEntryKinds.EncounterProjection,
            BattleHistorySources.Encounter,
            BattleResultProjectionOutcomes.Lose,
            "battle_gate",
            ["hero"],
            encounterId: "encounter_gate",
            projection: new BattleHistoryProjection(
                HasProjection: false,
                FlowType: null,
                FlowTargetId: null,
                JournalLog: null,
                EffectCount: 0));

        var saveGame = SaveGame.Create(
            new AdventureState(),
            new Party(),
            new Inventory(),
            new ChestState(),
            new EquipmentInstanceFactory(),
            new CurrencyState(),
            clock,
            new LocationState(),
            new MapEventProgressState(),
            new WorldTriggerState(),
            battleHistory: battleHistory);
        var json = JsonSerializer.Serialize(saveGame, GameJson.Default);
        var roundTripped = JsonSerializer.Deserialize<SaveGame>(json, GameJson.Default);

        Assert.NotNull(roundTripped);
        Assert.Equal(SaveGame.CurrentVersion, roundTripped!.Version);
        Assert.Contains("\"BattleHistory\"", json, StringComparison.Ordinal);
        Assert.Contains("\"battle_gate\"", json, StringComparison.Ordinal);
        var restored = roundTripped.RestoreBattleHistory();
        Assert.Equal(2, restored.Entries.Count);
        Assert.Equal(BattleHistoryEntryKinds.Completion, restored.Entries[0].Kind);
        Assert.Equal("battle_run_00000007", restored.Entries[0].RunId);
        Assert.Equal(7, restored.Entries[0].Settlement!.ExperiencePerMember);
        Assert.Equal(2, restored.Entries[0].Settlement!.Drops.Count);
        Assert.Equal("iron_blade", restored.Entries[0].Settlement!.Drops[1].ContentId);
        Assert.Single(restored.Entries[0].Settlement!.Drops[1].Rolls);
        var restoredSession = Assert.IsType<BattleHistorySessionSummary>(restored.Entries[0].Session);
        Assert.Equal(BattleGridTopologyIds.HexPointy, restoredSession.Topology);
        Assert.Equal(2, restoredSession.FinalUnits.Count);
        Assert.Contains(restoredSession.FinalUnits, unit =>
            unit.UnitId == "enemy" &&
            !unit.IsAlive &&
            unit.Hp == 0);
        Assert.Single(restoredSession.EventTrace);
        var commandTrace = Assert.Single(restoredSession.CommandTrace);
        Assert.Equal(BattleCommandKinds.Move, commandTrace.Kind);
        Assert.Equal("hero", commandTrace.UnitId);
        Assert.Equal(new GridPosition(0, 0), commandTrace.SourcePosition);
        Assert.Equal(new GridPosition(1, 0), commandTrace.TargetPosition);
        Assert.Equal([new GridPosition(1, 0)], commandTrace.Path);
        Assert.Equal(BattleHistoryEntryKinds.EncounterProjection, restored.Entries[1].Kind);
        Assert.Equal("battle_run_00000007", restored.Entries[1].RunId);
        Assert.False(restored.Entries[1].Projection!.HasProjection);

        var newRunId = restored.CreateRunId();
        var nextEntry = restored.Append(
            clock,
            newRunId,
            BattleHistoryEntryKinds.Completion,
            BattleHistorySources.Ordinary,
            BattleResultProjectionOutcomes.Win,
            "battle_next",
            ["hero"]);
        Assert.Equal(3, nextEntry.EntryNumber);
        Assert.Equal("battle_run_00000008", nextEntry.RunId);
    }

    [Fact]
    public void ReplaceEntry_OverwritesMatchingEntryNumberAndPublishesEvent()
    {
        var state = new GameState();
        var session = new GameSession(state, TestContentFactory.CreateRepository());
        var clock = ClockState.Restore(new ClockRecord(2, 3, 4, TimeSlot.You));
        var original = state.BattleHistory.Append(
            clock,
            "battle_run_00000001",
            BattleHistoryEntryKinds.Completion,
            BattleHistorySources.Ordinary,
            BattleResultProjectionOutcomes.Win,
            "battle_gate",
            ["hero"]);
        var published = new List<ISessionEvent>();
        session.Events.SubscribeAll(published.Add);

        session.BattleHistoryService.ReplaceEntry(original with
        {
            Outcome = BattleResultProjectionOutcomes.Lose,
        });

        var entry = Assert.Single(state.BattleHistory.Entries);
        Assert.Equal(original.EntryNumber, entry.EntryNumber);
        Assert.Equal(BattleResultProjectionOutcomes.Lose, entry.Outcome);
        var changeEvent = Assert.Single(published);
        Assert.IsType<BattleHistoryChangedEvent>(changeEvent);
    }

    [Fact]
    public void ReplaceEntry_UnknownEntryNumber_Throws()
    {
        var state = new GameState();
        var session = new GameSession(state, TestContentFactory.CreateRepository());
        var clock = ClockState.Restore(new ClockRecord(2, 3, 4, TimeSlot.You));
        var original = state.BattleHistory.Append(
            clock,
            "battle_run_00000001",
            BattleHistoryEntryKinds.Completion,
            BattleHistorySources.Ordinary,
            BattleResultProjectionOutcomes.Win,
            "battle_gate",
            ["hero"]);

        var error = Assert.Throws<InvalidOperationException>(() =>
            session.BattleHistoryService.ReplaceEntry(original with { EntryNumber = 99 }));

        Assert.Contains("'99'", error.Message, StringComparison.Ordinal);
        Assert.Equal(
            BattleResultProjectionOutcomes.Win,
            Assert.Single(state.BattleHistory.Entries).Outcome);
    }

    private static BattleDefinition CreateBattle(string id, int deploySlots)
    {
        var participants = Enumerable
            .Range(0, deploySlots)
            .Select(static index => new BattleParticipantDefinition
            {
                Team = 1,
                PartyIndex = index,
                Position = new GridPosition(index, 0),
            })
            .Concat(
            [
                new BattleParticipantDefinition
                {
                    Team = 2,
                    CharacterId = "enemy",
                    Position = new GridPosition(3, 0),
                },
            ])
            .ToArray();

        return new BattleDefinition
        {
            Id = id,
            Name = id,
            MapId = "test_map",
            Participants = participants,
        };
    }

    private static void AddPartyMember(
        GameState state,
        string id,
        CharacterDefinition definition)
    {
        var character = TestContentFactory.CreateCharacterInstance(
            id,
            definition,
            state.EquipmentInstanceFactory);
        state.Party.AddMember(character);
    }

    private static BattleHistorySessionSummary CreateHistorySessionSummary() =>
        new(
            GridWidth: 6,
            GridHeight: 5,
            Topology: BattleGridTopologyIds.HexPointy,
            Tick: 42,
            ActionCount: 3,
            EventCount: 2,
            InitialUnits:
            [
                new BattleHistoryUnitSnapshot(
                    "hero",
                    "hero",
                    "Hero",
                    Team: 1,
                    new GridPosition(0, 0),
                    Facing: "right",
                    MaxHp: 100,
                    Hp: 100,
                    MaxMp: 30,
                    Mp: 30,
                    Rage: 0,
                    IsAlive: true,
                    ActionGauge: 0,
                    BuffIds: []),
                new BattleHistoryUnitSnapshot(
                    "enemy",
                    "enemy",
                    "Enemy",
                    Team: 2,
                    new GridPosition(3, 0),
                    Facing: "left",
                    MaxHp: 80,
                    Hp: 80,
                    MaxMp: 20,
                    Mp: 20,
                    Rage: 0,
                    IsAlive: true,
                    ActionGauge: 0,
                    BuffIds: []),
            ],
            FinalUnits:
            [
                new BattleHistoryUnitSnapshot(
                    "hero",
                    "hero",
                    "Hero",
                    Team: 1,
                    new GridPosition(1, 0),
                    Facing: "right",
                    MaxHp: 100,
                    Hp: 72,
                    MaxMp: 30,
                    Mp: 12,
                    Rage: 1,
                    IsAlive: true,
                    ActionGauge: 20,
                    BuffIds: []),
                new BattleHistoryUnitSnapshot(
                    "enemy",
                    "enemy",
                    "Enemy",
                    Team: 2,
                    new GridPosition(3, 0),
                    Facing: "left",
                    MaxHp: 80,
                    Hp: 0,
                    MaxMp: 20,
                    Mp: 20,
                    Rage: 0,
                    IsAlive: false,
                    ActionGauge: 10,
                    BuffIds: []),
            ],
            EventCounts:
            [
                new BattleHistoryEventCount(nameof(BattleEventKind.ActionStarted), 1),
                new BattleHistoryEventCount(nameof(BattleEventKind.Damaged), 1),
            ],
            EventTrace:
            [
                new BattleHistoryEventTrace(
                    Index: 1,
                    Kind: nameof(BattleEventKind.Damaged),
                    UnitId: "enemy",
                    Detail: "hero",
                    Timing: null,
                    SkillId: "strike",
                    SkillName: "Strike",
                    Damage: 80,
                    IsCritical: true,
                    RestoredHp: null,
                    RestoredMp: null),
            ],
            CommandTrace:
            [
                new BattleHistoryCommandTrace(
                    Index: 1,
                    Tick: 42,
                    ActionSerial: 3,
                    Kind: BattleCommandKinds.Move,
                    UnitId: "hero",
                    SourcePosition: new GridPosition(0, 0),
                    TargetPosition: new GridPosition(1, 0),
                    TargetUnitId: null,
                    SkillId: null,
                    ResolvedSkillId: null,
                    ItemId: null,
                    Path: [new GridPosition(1, 0)],
                    EventStartIndex: 1,
                    EventCount: 1),
            ]);

    private sealed class RecordingBattleHost : ISpecialBattleRuntimeHost
    {
        private readonly Queue<IReadOnlyList<string>> _selectedCharacterIds;
        private readonly Queue<bool> _battleResults;

        public RecordingBattleHost(
            IEnumerable<IReadOnlyList<string>> selectedCharacterIds,
            IEnumerable<bool> battleResults)
        {
            _selectedCharacterIds = new Queue<IReadOnlyList<string>>(selectedCharacterIds);
            _battleResults = new Queue<bool>(battleResults);
        }

        public ValueTask<IReadOnlyList<string>> SelectCombatantsAsync(
            CombatantSelectionRequest request,
            CancellationToken cancellationToken) =>
            ValueTask.FromResult(_selectedCharacterIds.Dequeue());

        public ValueTask<bool> RunBattleAsync(
            SpecialBattleRequest request,
            CancellationToken cancellationToken) =>
            ValueTask.FromResult(_battleResults.Dequeue());
    }

    private sealed class CompletingBattleHost : ISpecialBattleRuntimeHost
    {
        private readonly GameSession _session;
        private readonly Queue<IReadOnlyList<string>> _selectedCharacterIds;
        private readonly Queue<bool> _battleResults;

        public CompletingBattleHost(
            GameSession session,
            IEnumerable<IReadOnlyList<string>> selectedCharacterIds,
            IEnumerable<bool> battleResults)
        {
            _session = session;
            _selectedCharacterIds = new Queue<IReadOnlyList<string>>(selectedCharacterIds);
            _battleResults = new Queue<bool>(battleResults);
        }

        public List<SpecialBattleRequest> BattleRequests { get; } = [];

        public ValueTask<IReadOnlyList<string>> SelectCombatantsAsync(
            CombatantSelectionRequest request,
            CancellationToken cancellationToken) =>
            ValueTask.FromResult(_selectedCharacterIds.Dequeue());

        public ValueTask<bool> RunBattleAsync(
            SpecialBattleRequest request,
            CancellationToken cancellationToken)
        {
            BattleRequests.Add(request);
            var isWin = _battleResults.Dequeue();
            var battleState = _session.BattleService.BuildBattleState(request);
            _session.BattleService.CompleteBattle(battleState, request, isWin);
            return ValueTask.FromResult(isWin);
        }
    }
}
