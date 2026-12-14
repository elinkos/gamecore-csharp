using Game.Application;
using Game.Core.Battle;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Persistence;

namespace Game.Tests;

public sealed class BattleReplayPlaybackServiceTests
{
    [Fact]
    public void GetPlayback_ProjectsFramesFromCommandAndEventTrace()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());
        session.State.BattleHistory.Append(
            session.State.Clock,
            "battle_run_00000021",
            BattleHistoryEntryKinds.Completion,
            BattleHistorySources.Ordinary,
            BattleResultProjectionOutcomes.Win,
            "battle_gate",
            ["hero"],
            session: CreateSessionSummary());

        var playback = session.BattleReplayPlaybackService.GetPlayback("battle_run_00000021");

        Assert.True(playback.HasSession);
        Assert.True(playback.IsComplete);
        Assert.Equal("battle_gate", playback.BattleId);
        Assert.Equal(BattleGridTopologyIds.Square4, playback.Board.Topology);
        Assert.Equal(2, playback.Frames.Count);

        var commandFrame = playback.Frames[0];
        Assert.Equal(BattleReplayPlaybackActionKinds.Move, commandFrame.Kind);
        Assert.Equal(1L, commandFrame.CommandIndex);
        Assert.Equal(BattleCommandKinds.Move, commandFrame.CommandKind);
        Assert.Equal("hero", commandFrame.UnitId);
        Assert.Equal("move", commandFrame.Text);

        var eventFrame = playback.Frames[1];
        Assert.Equal(BattleReplayPlaybackActionKinds.Damage, eventFrame.Kind);
        Assert.Equal(1, eventFrame.EventIndex);
        Assert.Equal("enemy", eventFrame.UnitId);
        Assert.Equal("Critical -90", eventFrame.Text);
        Assert.Equal("Strike", eventFrame.SkillName);
        Assert.Equal("critical_damage", eventFrame.TextKind);
        Assert.Equal(90, eventFrame.Amount);
        Assert.True(eventFrame.IsCritical);
    }

    [Fact]
    public void Build_ReportsIncompleteWhenEventTraceIsTruncated()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());
        session.State.BattleHistory.Append(
            session.State.Clock,
            "battle_run_00000022",
            BattleHistoryEntryKinds.Completion,
            BattleHistorySources.Ordinary,
            BattleResultProjectionOutcomes.Win,
            "battle_gate",
            ["hero"],
            session: CreatePartialSessionSummary());

        var playback = session.BattleReplayPlaybackService.GetPlayback("battle_run_00000022");

        Assert.False(playback.IsComplete);
        Assert.Contains(playback.Warnings, warning => warning.Contains("partial", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(2, playback.Frames.Count);
        Assert.Equal(1, playback.Frames[1].EventIndex);
    }

    [Fact]
    public void Build_ReturnsMissingSessionViewWhenNoSessionSummaryExists()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());
        session.State.BattleHistory.Append(
            session.State.Clock,
            "battle_run_00000023",
            BattleHistoryEntryKinds.Completion,
            BattleHistorySources.Ordinary,
            BattleResultProjectionOutcomes.Win,
            "battle_gate",
            ["hero"]);

        var playback = session.BattleReplayPlaybackService.GetPlayback("battle_run_00000023");

        Assert.False(playback.HasSession);
        Assert.False(playback.IsComplete);
        Assert.Empty(playback.Frames);
        Assert.Contains(playback.Warnings, warning => warning.Contains("missing", StringComparison.OrdinalIgnoreCase));
    }

    private static BattleHistorySessionSummary CreateSessionSummary() =>
        new(
            GridWidth: 4,
            GridHeight: 4,
            Topology: BattleGridTopologyIds.Square4,
            Tick: 9,
            ActionCount: 1,
            EventCount: 1,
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
                    MaxMp: 40,
                    Mp: 40,
                    Rage: 0,
                    IsAlive: true,
                    ActionGauge: 100,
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
                    MaxHp: 100,
                    Hp: 100,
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
                    IsCritical: true,
                    RestoredHp: null,
                    RestoredMp: null),
            ],
            CommandTrace:
            [
                new BattleHistoryCommandTrace(
                    Index: 1,
                    Tick: 9,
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

    private static BattleHistorySessionSummary CreatePartialSessionSummary() =>
        new(
            GridWidth: 4,
            GridHeight: 4,
            Topology: BattleGridTopologyIds.Square4,
            Tick: 9,
            ActionCount: 1,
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
                    MaxMp: 40,
                    Mp: 40,
                    Rage: 0,
                    IsAlive: true,
                    ActionGauge: 100,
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
                    Hp: 100,
                    MaxMp: 40,
                    Mp: 40,
                    Rage: 0,
                    IsAlive: true,
                    ActionGauge: 0,
                    BuffIds: []),
            ],
            EventCounts:
            [
                new BattleHistoryEventCount(nameof(BattleEventKind.Damaged), 2),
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
                    Damage: 50,
                    IsCritical: false,
                    RestoredHp: null,
                    RestoredMp: null),
            ],
            CommandTrace:
            [
                new BattleHistoryCommandTrace(
                    Index: 1,
                    Tick: 9,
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
                    EventCount: 2),
            ]);
}
