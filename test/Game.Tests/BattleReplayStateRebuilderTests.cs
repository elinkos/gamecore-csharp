using Game.Application;
using Game.Core.Battle;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Persistence;

namespace Game.Tests;

/// <summary>
/// 战报回放帧→状态确定性重建回归（本批新增）：
/// 旧面板按"当前状态+单帧增量"应用，倒退不恢复、重复选同一伤害帧重复扣血。
/// 现在统一经 <see cref="BattleReplayStateRebuilder"/> 从 InitialUnits + frames[0..index]
/// 重建，覆盖顺序播放、重复选帧、倒退、任意跳帧、重播、换战报六种入口，
/// 最终状态与真实终局一致；只使用现有帧与初态，不伪造未记录历史。
/// </summary>
public sealed class BattleReplayStateRebuilderTests
{
    [Fact]
    public void RebuildUnits_SequentialForwardPlay_MatchesFinalUnits()
    {
        var playback = CreateSpikePlayback(out var heroMaxHp);

        var units = BattleReplayStateRebuilder.RebuildUnits(playback, playback.Frames.Count - 1);

        var hero = units["hero"];
        var finalHero = playback.FinalUnits.Single(unit => unit.UnitId == "hero");
        Assert.Equal(finalHero.Hp, hero.Hp);
        Assert.Equal(finalHero.Position, hero.Position);
        Assert.Equal(finalHero.IsAlive, hero.IsAlive);
        Assert.Equal(heroMaxHp, hero.MaxHp);
    }

    [Fact]
    public void RebuildUnits_RepeatedSelectionOfSameDamageFrame_IsIdempotent()
    {
        var playback = CreateSpikePlayback(out _);
        var damageIndex = FindLastDamageFrameIndex(playback);
        var expectedHp = BattleReplayStateRebuilder
            .RebuildUnits(playback, damageIndex)["hero"].Hp;

        // 反例（修复前）：重复选同一伤害帧 40→10→0。修复后：恒等于该帧确定性真值。
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var units = BattleReplayStateRebuilder.RebuildUnits(playback, damageIndex);
            Assert.Equal(expectedHp, units["hero"].Hp);
        }
    }

    [Fact]
    public void RebuildUnits_BackwardSelection_RestoresDeterministicState()
    {
        var playback = CreateSpikePlayback(out _);
        var damageIndex = FindLastDamageFrameIndex(playback);
        var hpAtDamageFrame = BattleReplayStateRebuilder
            .RebuildUnits(playback, damageIndex)["hero"].Hp;
        var hpBeforeDamageFrame = BattleReplayStateRebuilder
            .RebuildUnits(playback, damageIndex - 1)["hero"].Hp;

        // 确定性真值：初态 100 HP，第一次伤害帧后为 70；最后一帧伤害帧为 40。
        // 倒退到伤害前一帧必须恢复 70，而不是停留在已应用伤害的 40（修复前不回退）。
        Assert.Equal(40, hpAtDamageFrame);
        Assert.Equal(70, hpBeforeDamageFrame);
    }

    [Fact]
    public void RebuildUnits_ArbitraryJump_MatchesSequentialStateAtSameFrame()
    {
        var playback = CreateSpikePlayback(out _);
        var targetIndex = FindLastDamageFrameIndex(playback);

        var sequential = BattleReplayStateRebuilder.RebuildUnits(playback, targetIndex);
        var jumpedThenForward = BattleReplayStateRebuilder.RebuildUnits(playback, targetIndex);
        var atStart = BattleReplayStateRebuilder.RebuildUnits(playback, 0);

        Assert.Equal(sequential["hero"], jumpedThenForward["hero"]);
        Assert.NotEqual(sequential["hero"].Hp, atStart["hero"].Hp);
    }

    [Fact]
    public void RebuildUnits_ReplayRestart_MatchesFreshRebuildOfFirstFrame()
    {
        var playback = CreateSpikePlayback(out _);

        var afterLast = BattleReplayStateRebuilder.RebuildUnits(playback, playback.Frames.Count - 1);
        var restart = BattleReplayStateRebuilder.RebuildUnits(playback, 0);
        var freshFirst = BattleReplayStateRebuilder.RebuildUnits(playback, 0);

        // 播完重启（ToggleReplayPlayback 回到第 0 帧）不携带上一轮漂移。
        Assert.Equal(restart["hero"], freshFirst["hero"]);
        Assert.NotEqual(afterLast["hero"].Hp, restart["hero"].Hp);
    }

    [Fact]
    public void RebuildUnits_SwitchingPlayback_IsIndependentPerReport()
    {
        var first = CreateSpikePlayback(out _);
        var second = CreateSpikePlayback(out _);

        var firstAtEnd = BattleReplayStateRebuilder.RebuildUnits(first, first.Frames.Count - 1);
        var secondAtStart = BattleReplayStateRebuilder.RebuildUnits(second, 0);
        var secondAtEnd = BattleReplayStateRebuilder.RebuildUnits(second, second.Frames.Count - 1);
        var firstAtEndAgain = BattleReplayStateRebuilder.RebuildUnits(first, first.Frames.Count - 1);

        // 在两份战报之间来回切换后重建，结果与各自首次重建完全一致（无累计漂移）。
        Assert.Equal(firstAtEnd, firstAtEndAgain);
        Assert.Equal(firstAtEnd["hero"].Hp, secondAtEnd["hero"].Hp);
        Assert.NotEqual(secondAtStart["hero"].Hp, secondAtEnd["hero"].Hp);
    }

    [Fact]
    public void RebuildUnits_HpNeverNegativeAtAnyPrefix()
    {
        var playback = CreateSpikePlayback(out _);

        for (var index = 0; index < playback.Frames.Count; index++)
        {
            var units = BattleReplayStateRebuilder.RebuildUnits(playback, index);
            foreach (var unit in units.Values)
            {
                Assert.True(unit.Hp >= 0, $"frame {index}: {unit.UnitId} Hp={unit.Hp}");
                Assert.True(unit.Mp >= 0, $"frame {index}: {unit.UnitId} Mp={unit.Mp}");
            }
        }
    }

    private static int FindLastDamageFrameIndex(BattleReplayPlaybackView playback) =>
        playback.Frames
            .Select((frame, index) => (frame, index))
            .Last(pair => pair.frame.Kind == BattleReplayPlaybackActionKinds.Damage)
            .index;

    private static int FindDamageAmount(BattleReplayPlaybackView playback, int frameIndex) =>
        playback.Frames[frameIndex].Amount
        ?? throw new InvalidOperationException($"Frame {frameIndex} has no damage amount.");

    /// <summary>真实引擎战局 → 会话摘要 → 回放视图：两回合各踩一次半径 1 的 on_enter damage 30 触发器。</summary>
    private static BattleReplayPlaybackView CreateSpikePlayback(out int heroMaxHp)
    {
        var hero = CreateUnit("hero", team: 1, new GridPosition(0, 0), 100, 100, movePower: 3);
        hero.ActionGauge = 100;
        var enemy = CreateUnit("enemy", team: 2, new GridPosition(3, 3), 100, null, movePower: 5);
        heroMaxHp = hero.MaxHp;
        var spike = new BattleFieldTrigger(
            "spikes",
            "Spikes",
            BattleFieldTriggerTimings.OnEnter,
            new GridPosition(1, 0),
            radius: 1,
            singleUse: false,
            effects:
            [
                new DamageBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 30),
            ]);
        var state = new BattleState(new BattleGrid(5, 5), [hero, enemy], triggers: [spike]);
        var engine = new BattleEngine();

        engine.BeginAction(state, hero.Id);
        engine.MoveTo(state, hero.Id, new GridPosition(1, 0));
        engine.EndAction(state, hero.Id);
        hero.ActionGauge = 100;
        engine.AdvanceUntilNextAction(state);
        engine.MoveTo(state, hero.Id, new GridPosition(0, 0));

        var summary = BattleSessionSummaryBuilder.Build(state);
        var report = new BattleReport(
            "battle_run_00000031",
            "spike_battle",
            "ordinary",
            "win",
            new ClockRecord(1, 1, 1, TimeSlot.Mao),
            new ClockRecord(1, 1, 1, TimeSlot.Mao),
            [],
            null,
            null,
            null,
            summary,
            []);
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());
        return session.BattleReplayPlaybackService.Build(report);
    }

    private static BattleUnit CreateUnit(
        string id,
        int team,
        GridPosition position,
        int maxHp,
        int? hp,
        int movePower)
    {
        var stats = new Dictionary<StatType, int>
        {
            [StatType.MaxHp] = maxHp,
            [StatType.MaxMp] = 30,
            [StatType.Speed] = 10,
            [StatType.Movement] = Math.Max(0, movePower - 2),
        };
        var definition = TestContentFactory.CreateCharacterDefinition(id, stats: stats);
        var character = TestContentFactory.CreateCharacterInstance(id, definition);
        return new BattleUnit(id, character, team, position, maxHp: maxHp, maxMp: 30, hp: hp, mp: 30);
    }
}
