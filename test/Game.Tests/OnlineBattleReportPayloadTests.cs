using System.Text.Json;
using Game.Application;
using Game.Core.Battle;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Persistence;
using Game.Core.Serialization;

using Game.Foundation.Serialization;

namespace Game.Tests;

public sealed class OnlineBattleReportPayloadTests
{
    [Fact]
    public void Build_CreatesStableActivityBattleReportPayload()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());
        session.State.Adventure.SetWorldviewId("xianwu");
        session.State.BattleHistory.Append(
            session.State.Clock,
            "battle_run_00000011",
            BattleHistoryEntryKinds.Completion,
            BattleHistorySources.Ordinary,
            BattleResultProjectionOutcomes.Win,
            "battle_gate",
            ["hero"],
            settlement: new BattleHistorySettlement(
                ExperiencePerMember: 12,
                Silver: 34,
                Gold: 1,
                Drops:
                [
                    new BattleHistoryRewardDrop(
                        BattleHistoryRewardDropKinds.Stack,
                        "small_pill",
                        2,
                        Rolls: []),
                    new BattleHistoryRewardDrop(
                        BattleHistoryRewardDropKinds.Equipment,
                        "iron_sword",
                        1,
                        Rolls:
                        [
                            new BattleHistoryEquipmentAffixRoll("attack_combo", "attack_combo"),
                        ]),
                ]));
        session.State.BattleHistory.Append(
            session.State.Clock,
            "battle_run_00000011",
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
                EffectCount: 2));

        var payload = session.OnlineBattleReportPayloadBuilder.Build(
            "battle_run_00000011",
            activityId: "seasonal_gate");

        Assert.Equal(OnlineBattleReportPayload.CurrentSchemaVersion, payload.SchemaVersion);
        Assert.Equal("xianwu:activity:seasonal_gate:battle:battle_run_00000011", payload.IdempotencyKey);
        Assert.Equal("battle_run_00000011", payload.RunId);
        Assert.Equal("battle_gate", payload.BattleId);
        Assert.Equal("encounter_gate", payload.EncounterId);
        Assert.Equal("seasonal_gate", payload.ActivityId);
        Assert.Equal(OnlineBattleReportPayloadSources.Activity, payload.PayloadSource);
        Assert.Equal("xianwu", payload.WorldviewId);
        Assert.Equal(BattleResultProjectionOutcomes.Win, payload.Outcome);
        Assert.Equal(BattleHistorySources.Ordinary, payload.BattleSource);
        Assert.Equal(["hero", "ally"], payload.SelectedCharacterIds);
        Assert.Equal([1L, 2L], payload.EntryNumbers);
        Assert.NotNull(payload.Settlement);
        Assert.Equal(12, payload.Settlement!.ExperiencePerMember);
        Assert.Equal(34, payload.Settlement.Silver);
        Assert.Equal(1, payload.Settlement.Gold);
        Assert.Equal(2, payload.Settlement.Drops.Count);
        Assert.Equal("iron_sword", payload.Settlement.Drops[1].ContentId);
        Assert.Single(payload.Settlement.Drops[1].Rolls);
        Assert.NotNull(payload.Projection);
        Assert.True(payload.Projection!.HasProjection);
        Assert.Equal("after_gate", payload.Projection.FlowTargetId);
        Assert.Equal("Gate cleared.", payload.Projection.JournalLog);
        Assert.Null(payload.Session);
        Assert.Equal("Chen", payload.StartedAt.TimeSlot);

        var json = JsonSerializer.Serialize(payload, GameJson.Default);
        var roundTripped = JsonSerializer.Deserialize<OnlineBattleReportPayload>(json, GameJson.Default);
        Assert.NotNull(roundTripped);
        Assert.Equal("xianwu:activity:seasonal_gate:battle:battle_run_00000011", roundTripped!.IdempotencyKey);
        Assert.Equal([1L, 2L], roundTripped.EntryNumbers);
    }

    [Fact]
    public void Build_IncludesReplayableBattleSessionPayload()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());
        session.State.Adventure.SetWorldviewId("xianwu");
        session.State.BattleHistory.Append(
            session.State.Clock,
            "battle_run_00000013",
            BattleHistoryEntryKinds.Completion,
            BattleHistorySources.Ordinary,
            BattleResultProjectionOutcomes.Win,
            "battle_gate",
            ["hero"],
            settlement: new BattleHistorySettlement(
                ExperiencePerMember: 1,
                Silver: 2,
                Gold: 0,
                Drops: []),
            session: CreateSessionSummary());

        var payload = session.OnlineBattleReportPayloadBuilder.Build("battle_run_00000013");

        Assert.Equal(OnlineBattleReportPayload.CurrentSchemaVersion, payload.SchemaVersion);
        Assert.NotNull(payload.Session);
        Assert.Equal(6, payload.Session!.GridWidth);
        Assert.Equal(5, payload.Session.GridHeight);
        Assert.Equal(BattleGridTopologyIds.HexPointy, payload.Session.Topology);
        Assert.Equal(42, payload.Session.Tick);
        Assert.Equal(3, payload.Session.ActionCount);
        Assert.Equal(2, payload.Session.EventCount);
        Assert.Equal(1, payload.Session.CommandCount);
        Assert.Equal(2, payload.Session.InitialUnits.Count);
        Assert.Equal(2, payload.Session.FinalUnits.Count);
        var finalHero = Assert.Single(payload.Session.FinalUnits, static unit => unit.UnitId == "hero");
        Assert.Equal(new OnlineBattleGridPositionPayload(1, 0), finalHero.Position);
        Assert.Equal(72, finalHero.Hp);
        var eventTrace = Assert.Single(payload.Session.EventTrace);
        Assert.Equal(nameof(BattleEventKind.Damaged), eventTrace.Kind);
        Assert.Equal("strike", eventTrace.SkillId);
        var command = Assert.Single(payload.Session.CommandTrace);
        Assert.Equal(BattleCommandKinds.Move, command.Kind);
        Assert.Equal("hero", command.UnitId);
        Assert.Equal(new OnlineBattleGridPositionPayload(0, 0), command.SourcePosition);
        Assert.Equal(new OnlineBattleGridPositionPayload(1, 0), command.TargetPosition);
        Assert.Equal([new OnlineBattleGridPositionPayload(1, 0)], command.Path);
        Assert.Equal(1, command.EventStartIndex);
        Assert.Equal(1, command.EventCount);

        var json = JsonSerializer.Serialize(payload, GameJson.Default);
        Assert.Contains("\"Session\"", json, StringComparison.Ordinal);
        Assert.Contains("\"CommandTrace\"", json, StringComparison.Ordinal);
        var roundTripped = JsonSerializer.Deserialize<OnlineBattleReportPayload>(json, GameJson.Default);
        Assert.NotNull(roundTripped);
        Assert.Equal(1, roundTripped!.Session!.CommandCount);
        Assert.Equal(BattleCommandKinds.Move, Assert.Single(roundTripped.Session.CommandTrace).Kind);
    }

    [Fact]
    public void Build_CreatesLocalProjectionOnlyPayload()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());
        session.State.Adventure.SetWorldviewId("xianwu");
        session.State.BattleHistory.Append(
            session.State.Clock,
            "battle_run_00000012",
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

        var payload = session.OnlineBattleReportPayloadBuilder.Build("battle_run_00000012");

        Assert.Equal("xianwu:battle:battle_run_00000012", payload.IdempotencyKey);
        Assert.Equal(OnlineBattleReportPayloadSources.Local, payload.PayloadSource);
        Assert.Null(payload.ActivityId);
        Assert.Equal(BattleResultProjectionOutcomes.Timeout, payload.Outcome);
        Assert.Empty(payload.SelectedCharacterIds);
        Assert.Null(payload.Settlement);
        Assert.NotNull(payload.Projection);
        Assert.False(payload.Projection!.HasProjection);
        Assert.Null(payload.Session);
    }

    [Fact]
    public void CreateIdempotencyKey_TrimsInputs()
    {
        Assert.Equal(
            "xianwu:activity:trial:battle:battle_run_00000001",
            OnlineBattleReportPayloadBuilder.CreateIdempotencyKey(
                " xianwu ",
                " battle_run_00000001 ",
                " trial "));
    }

    private static BattleHistorySessionSummary CreateSessionSummary() =>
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
}
