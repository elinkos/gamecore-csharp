using Game.Foundation.Abstractions;
using Game.Core.WorldBoss;

namespace Game.Application;

/// <summary>
/// 世界Boss系统服务。
/// 对应设计文档 05_任务副本/世界Boss系统详解.md。
/// </summary>
public sealed class WorldBossService
{
    private readonly GameSession _session;
    private readonly IClock _clock;

    public WorldBossService(GameSession session, IClock? clock = null)
    {
        _session = session;
        _clock = clock ?? SystemClock.Instance;
    }

    private WorldBossState State => _session.State.WorldBoss;

    /// <summary>生成世界Boss（系统事件/剧情调用）。</summary>
    public WorldBossInstance SpawnBoss(WorldBossDefinition def)
    {
        var id = $"wb_{Guid.NewGuid():N}";
        State.SpawnBoss(def, id);
        _session.Events.Publish(new ToastRequestedEvent(
            $"🌍 世界 Boss 【{def.Name}】 出现了！"));
        return State.ActiveBosses[^1];
    }

    /// <summary>玩家攻击Boss。</summary>
    public BossPhaseEffect? AttackBoss(WorldBossInstance boss, long damage, string playerId)
    {
        var phaseEffect = boss.TakeDamage(damage);
        State.RecordDamage(playerId, damage);

        if (boss.IsDefeated)
        {
            State.LastDefeatedTime = _clock.UtcNow.DateTime;
            State.DefeatCount++;
            _session.Events.Publish(new ToastRequestedEvent(
                $"💀 Boss 【{boss.Definition.Name}】 已被击败！"));
        }
        else if (phaseEffect is not null)
        {
            _session.Events.Publish(new ToastRequestedEvent(
                $"🔥 {boss.Definition.Name}: {phaseEffect.Description}"));
        }

        return phaseEffect;
    }

    /// <summary>获取玩家伤害排名。</summary>
    public IOrderedEnumerable<KeyValuePair<string, long>> GetRankings() =>
        State.PlayerDamageRankings.OrderByDescending(kv => kv.Value);
}
