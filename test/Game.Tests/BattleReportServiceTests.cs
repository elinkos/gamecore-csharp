using Game.Application;
using Game.Core.Battle;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Persistence;

namespace Game.Tests;

public sealed class BattleReportServiceTests
{
    [Fact]
    public void GetReports_GroupsHistoryEntriesByRunIdAndOrdersNewestFirst()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());
        var clock = ClockState.Restore(new ClockRecord(1, 1, 1, TimeSlot.Chen));
        session.State.BattleHistory.Append(
            clock,
            "battle_run_00000001",
            BattleHistoryEntryKinds.Completion,
            BattleHistorySources.Ordinary,
            BattleResultProjectionOutcomes.Win,
            "battle_gate",
            ["hero"],
            settlement: new BattleHistorySettlement(
                ExperiencePerMember: 3,
                Silver: 7,
                Gold: 0,
                Drops: []));
        session.State.BattleHistory.Append(
            clock,
            "battle_run_00000001",
            BattleHistoryEntryKinds.EncounterProjection,
            BattleHistorySources.Encounter,
            BattleResultProjectionOutcomes.Win,
            "battle_gate",
            ["hero", "ally"],
            encounterId: "encounter_gate",
            projection: new BattleHistoryProjection(
                HasProjection: true,
                FlowType: InteractionFlowTypes.Story,
                FlowTargetId: "after_gate",
                JournalLog: "Gate cleared.",
                EffectCount: 1));
        session.State.Clock.AdvanceTimeSlots(1);
        session.State.BattleHistory.Append(
            session.State.Clock,
            "battle_run_00000002",
            BattleHistoryEntryKinds.Completion,
            BattleHistorySources.Generated,
            BattleResultProjectionOutcomes.Lose,
            "battle_road",
            ["hero"]);

        var reports = session.BattleReportService.GetReports();

        Assert.Equal(["battle_run_00000002", "battle_run_00000001"], reports.Select(static report => report.RunId).ToArray());
        Assert.False(reports[0].IsWin);
        var report = reports[1];
        Assert.True(report.IsWin);
        Assert.True(report.HasProjection);
        Assert.Equal("battle_gate", report.BattleId);
        Assert.Equal(BattleHistorySources.Ordinary, report.Source);
        Assert.Equal("encounter_gate", report.EncounterId);
        Assert.Equal(["hero", "ally"], report.SelectedCharacterIds);
        Assert.NotNull(report.Settlement);
        Assert.Equal(7, report.Settlement!.Silver);
        Assert.NotNull(report.Projection);
        Assert.Equal("after_gate", report.Projection!.FlowTargetId);
        Assert.Equal([1L, 2L], report.Entries.Select(static entry => entry.EntryNumber).ToArray());
    }

    [Fact]
    public void TryGetReport_ReturnsProjectionOnlyReport()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());
        session.State.BattleHistory.Append(
            session.State.Clock,
            "battle_run_00000003",
            BattleHistoryEntryKinds.EncounterProjection,
            BattleHistorySources.Story,
            BattleResultProjectionOutcomes.Timeout,
            "battle_trial",
            [],
            encounterId: "encounter_trial",
            projection: new BattleHistoryProjection(
                HasProjection: false,
                FlowType: null,
                FlowTargetId: null,
                JournalLog: null,
                EffectCount: 0));

        var report = session.BattleReportService.TryGetReport("battle_run_00000003");

        Assert.NotNull(report);
        Assert.Equal("battle_run_00000003", report!.RunId);
        Assert.Equal("battle_trial", report.BattleId);
        Assert.Equal(BattleHistorySources.Story, report.Source);
        Assert.Equal(BattleResultProjectionOutcomes.Timeout, report.Outcome);
        Assert.False(report.IsWin);
        Assert.False(report.HasProjection);
        Assert.Equal("encounter_trial", report.EncounterId);
        Assert.Null(report.Settlement);
        Assert.NotNull(report.Projection);
    }

    [Fact]
    public void GetReportViews_ResolveNamesAndFormatSettlementAndProjection()
    {
        var battle = new BattleDefinition
        {
            Id = "battle_gate",
            Name = "Gate Battle",
            MapId = "map_gate",
            Participants = [],
        };
        var encounter = new BattleEncounterDefinition
        {
            Id = "encounter_gate",
            Name = "Gate Encounter",
            BattleId = battle.Id,
        };
        var healingPill = new NormalItemDefinition
        {
            Id = "healing_pill",
            Name = "Healing Pill",
            Type = ItemType.Consumable,
            Level = 1,
            CanDrop = true,
        };
        var session = new GameSession(
            new GameState(),
            TestContentFactory.CreateRepository(
                battles: [battle],
                battleEncounters: [encounter],
                items: [healingPill]));
        session.State.BattleHistory.Append(
            session.State.Clock,
            "battle_run_00000007",
            BattleHistoryEntryKinds.Completion,
            BattleHistorySources.Ordinary,
            BattleResultProjectionOutcomes.Win,
            battle.Id,
            ["hero", "ally"],
            settlement: new BattleHistorySettlement(
                ExperiencePerMember: 12,
                Silver: 30,
                Gold: 1,
                Drops:
                [
                    new BattleHistoryRewardDrop(
                        BattleHistoryRewardDropKinds.Stack,
                        healingPill.Id,
                        Quantity: 2,
                        Rolls: []),
                ]),
            session: CreateSessionSummary());
        session.State.BattleHistory.Append(
            session.State.Clock,
            "battle_run_00000007",
            BattleHistoryEntryKinds.EncounterProjection,
            BattleHistorySources.Encounter,
            BattleResultProjectionOutcomes.Win,
            battle.Id,
            ["hero", "ally"],
            encounterId: encounter.Id,
            projection: new BattleHistoryProjection(
                HasProjection: true,
                FlowType: InteractionFlowTypes.Story,
                FlowTargetId: "after_gate",
                JournalLog: "Gate cleared.",
                EffectCount: 1));

        var collection = session.BattleReportService.GetReportCollectionView();
        var detail = session.BattleReportService.GetReportDetailView("battle_run_00000007");

        var item = Assert.Single(collection.Items);
        Assert.Equal("battle_run_00000007", item.RunId);
        Assert.Equal("Gate Encounter / Gate Battle", item.Title);
        Assert.Equal(BattleResultProjectionOutcomes.Win, item.OutcomeKind);
        Assert.Single(collection.Items);
        Assert.Equal("Gate Encounter / Gate Battle", detail.Title);
        Assert.Equal("Gate Battle (battle_gate)", detail.BattleText);
        Assert.Equal("Gate Encounter (encounter_gate)", detail.EncounterText);
        Assert.Contains(detail.SettlementLines, line => line.Contains("Healing Pill x2", StringComparison.Ordinal));
        Assert.Contains(detail.ProjectionLines, line => line.Contains("Gate cleared.", StringComparison.Ordinal));
        Assert.Contains(detail.ProjectionLines, line => line.Contains("after_gate", StringComparison.Ordinal));
        Assert.Contains(detail.ReplayDiagnosticLines, line => line.Contains("status=replayable", StringComparison.Ordinal));
        Assert.Contains(detail.ReplayDiagnosticLines, line => line.Contains("Commands: move x1", StringComparison.Ordinal));
        Assert.Contains(detail.SessionLines, line => line.Contains(BattleGridTopologyIds.HexFlat, StringComparison.Ordinal));
        Assert.Contains(detail.SessionLines, line => line.Contains("Damaged", StringComparison.Ordinal));
        Assert.Contains(detail.SessionLines, line => line.Contains("Strike", StringComparison.Ordinal));
        Assert.Equal([1L, 2L], detail.EntryLines.Select(line => long.Parse(line.Split(' ')[0][1..])).ToArray());
    }

    [Fact]
    public void BattleReplayDiagnostics_ReportsReplayableCommandTrace()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());
        session.State.BattleHistory.Append(
            session.State.Clock,
            "battle_run_00000011",
            BattleHistoryEntryKinds.Completion,
            BattleHistorySources.Ordinary,
            BattleResultProjectionOutcomes.Win,
            "battle_gate",
            ["hero"],
            session: CreateSessionSummary());

        var report = session.BattleReplayDiagnosticService.InspectReport("battle_run_00000011");

        Assert.True(report.HasSession);
        Assert.True(report.HasCommandTrace);
        Assert.True(report.IsReplayable);
        Assert.Equal(1, report.CommandCount);
        Assert.Equal(0, report.IssueCount);
        Assert.Contains(report.SummaryLines, line => line.Contains("status=replayable", StringComparison.Ordinal));
    }

    [Fact]
    public void BattleReplayDiagnostics_ReportsInvalidCommandTrace()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());
        session.State.BattleHistory.Append(
            session.State.Clock,
            "battle_run_00000012",
            BattleHistoryEntryKinds.Completion,
            BattleHistorySources.Ordinary,
            BattleResultProjectionOutcomes.Win,
            "battle_gate",
            ["hero"],
            session: CreateInvalidSessionSummary());

        var report = session.BattleReplayDiagnosticService.InspectReport("battle_run_00000012");

        Assert.False(report.IsReplayable);
        Assert.True(report.IssueCount > 0);
        Assert.Contains(report.Issues, issue => issue.Code == "command_index_not_increasing");
        Assert.Contains(report.Issues, issue => issue.Code == "target_position_out_of_bounds");
        Assert.Contains(report.Issues, issue => issue.Code == "surrender_not_final");
        Assert.Contains(report.SummaryLines, line => line.Contains("errors=", StringComparison.Ordinal));
    }

    [Fact]
    public void GetReport_ThrowsWhenRunIdDoesNotExist()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());

        Assert.Null(session.BattleReportService.TryGetReport("battle_run_missing"));
        var exception = Assert.Throws<InvalidOperationException>(() =>
            session.BattleReportService.GetReport("battle_run_missing"));
        Assert.Contains("battle_run_missing", exception.Message, StringComparison.Ordinal);
    }

    private static BattleHistorySessionSummary CreateSessionSummary() =>
        new(
            GridWidth: 5,
            GridHeight: 4,
            Topology: BattleGridTopologyIds.HexFlat,
            Tick: 12,
            ActionCount: 2,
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
                    MaxHp: 120,
                    Hp: 120,
                    MaxMp: 40,
                    Mp: 40,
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
                    MaxHp: 90,
                    Hp: 90,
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
                    MaxHp: 120,
                    Hp: 101,
                    MaxMp: 40,
                    Mp: 25,
                    Rage: 1,
                    IsAlive: true,
                    ActionGauge: 10,
                    BuffIds: []),
                new BattleHistoryUnitSnapshot(
                    "enemy",
                    "enemy",
                    "Enemy",
                    Team: 2,
                    new GridPosition(3, 0),
                    Facing: "left",
                    MaxHp: 90,
                    Hp: 0,
                    MaxMp: 20,
                    Mp: 20,
                    Rage: 0,
                    IsAlive: false,
                    ActionGauge: 0,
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
                    Damage: 90,
                    IsCritical: false,
                    RestoredHp: null,
                    RestoredMp: null),
            ],
            CommandTrace:
            [
                new BattleHistoryCommandTrace(
                    Index: 1,
                    Tick: 12,
                    ActionSerial: 1,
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

    private static BattleHistorySessionSummary CreateInvalidSessionSummary() =>
        CreateSessionSummary() with
        {
            CommandTrace =
            [
                new BattleHistoryCommandTrace(
                    Index: 1,
                    Tick: 12,
                    ActionSerial: 1,
                    Kind: BattleCommandKinds.Surrender,
                    UnitId: "hero",
                    SourcePosition: null,
                    TargetPosition: null,
                    TargetUnitId: null,
                    SkillId: null,
                    ResolvedSkillId: null,
                    ItemId: null,
                    Path: [],
                    EventStartIndex: 1,
                    EventCount: 0),
                new BattleHistoryCommandTrace(
                    Index: 1,
                    Tick: 12,
                    ActionSerial: 1,
                    Kind: BattleCommandKinds.Move,
                    UnitId: "hero",
                    SourcePosition: new GridPosition(0, 0),
                    TargetPosition: new GridPosition(99, 0),
                    TargetUnitId: null,
                    SkillId: null,
                    ResolvedSkillId: null,
                    ItemId: null,
                    Path: [new GridPosition(99, 0)],
                    EventStartIndex: 1,
                    EventCount: 0),
            ],
        };
}
