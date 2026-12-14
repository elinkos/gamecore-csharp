using Game.Core.Battle;
using Game.Core.Model;

namespace Game.Application;

/// <summary>
/// 战报回放的帧→状态确定性重建（从 Godot <c>BattleReportPanel</c> 抽出的纯函数，
/// 可无头测试）：<see cref="RebuildUnits"/> 只使用回放视图现有的 InitialUnits 与已存储
/// 帧 frames[0..lastFrameIndex]，从初态顺序重放得到该帧的确定性单位状态——天然幂等，
/// 支持任意跳转、倒退、重复选中同一帧与播完重启；不伪造未记录历史，不扩展 64 事件
/// 存储上限。状态维度如实限定为帧数据可表达的位置/朝向/HP/MP/存活
/// （Move/RollbackMove/Damage/Heal/Rest/MpDamage）；RageChanged/BuffApplied/BuffRemoved
/// 帧当前没有对应的状态分支，不参与重建（与既有展示口径一致）。
/// </summary>
public static class BattleReplayStateRebuilder
{
    public static IReadOnlyDictionary<string, BattleReplayPlaybackUnitView> RebuildUnits(
        BattleReplayPlaybackView playback,
        int lastFrameIndex)
    {
        ArgumentNullException.ThrowIfNull(playback);

        var units = new Dictionary<string, BattleReplayPlaybackUnitView>(StringComparer.Ordinal);
        foreach (var unit in playback.InitialUnits)
        {
            units[unit.UnitId] = unit;
        }

        var last = Math.Clamp(lastFrameIndex, -1, playback.Frames.Count - 1);
        for (var index = 0; index <= last; index++)
        {
            ApplyFrame(playback, units, playback.Frames[index]);
        }

        return units;
    }

    public static void ApplyFrame(
        BattleReplayPlaybackView playback,
        IDictionary<string, BattleReplayPlaybackUnitView> units,
        BattleReplayPlaybackFrame frame)
    {
        ArgumentNullException.ThrowIfNull(playback);
        ArgumentNullException.ThrowIfNull(units);
        ArgumentNullException.ThrowIfNull(frame);

        if (!units.TryGetValue(frame.UnitId, out var unit))
        {
            // 初态缺失的单位（异常数据）沿用既有面板兜底：从终态取一次，再应用本帧。
            unit = playback.FinalUnits.FirstOrDefault(candidate =>
                string.Equals(candidate.UnitId, frame.UnitId, StringComparison.Ordinal));
            if (unit is null)
            {
                return;
            }

            units[frame.UnitId] = unit;
        }

        var updated = unit;
        if (frame.TargetPosition is { } target &&
            frame.Kind is BattleReplayPlaybackActionKinds.Move or BattleReplayPlaybackActionKinds.RollbackMove)
        {
            updated = updated with
            {
                Position = target,
                Facing = ResolveFacing(updated.Position, target, updated.Facing),
            };
        }

        if (frame.Kind == BattleReplayPlaybackActionKinds.Damage && frame.Amount is { } damage)
        {
            updated = updated with
            {
                Hp = Math.Max(0, updated.Hp - damage),
                IsAlive = updated.Hp - damage > 0,
            };
        }
        else if (frame.Kind is BattleReplayPlaybackActionKinds.Heal or BattleReplayPlaybackActionKinds.Rest &&
                 frame.Amount is { } recovery)
        {
            updated = updated with
            {
                Hp = Math.Min(updated.MaxHp, updated.Hp + recovery),
                IsAlive = true,
            };
        }
        else if (frame.Kind == BattleReplayPlaybackActionKinds.MpDamage && frame.Amount is { } mpDamage)
        {
            updated = updated with
            {
                Mp = Math.Max(0, updated.Mp - mpDamage),
            };
        }

        units[frame.UnitId] = updated;
    }

    private static string ResolveFacing(GridPosition source, GridPosition target, string fallback)
    {
        if (target.X < source.X)
        {
            return "left";
        }

        if (target.X > source.X)
        {
            return "right";
        }

        return fallback;
    }
}
