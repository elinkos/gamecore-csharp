using Game.Foundation.Abstractions;
using Game.Core.WorldBoss;

namespace Game.Core.Persistence;

/// <summary>
/// 世界首领的存档 owner：Save/Restore 映射唯一来源（roadmap §8.2）。
/// 恢复期需要内容仓储把 record 的首领定义 id 还原为实例（IContentFeatureStateOwner）。
/// </summary>
public sealed class WorldBossStateOwner : IContentFeatureStateOwner<WorldBossState, WorldBossStateRecord>
{
    public const string FeatureIdValue = "world_boss";

    public string FeatureId => FeatureIdValue;

    public WorldBossStateRecord Save(WorldBossState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new WorldBossStateRecord(
            state.ActiveBosses
                .Select(static boss => new WorldBossInstanceRecord(
                    boss.Definition.Id,
                    boss.InstanceId,
                    boss.CurrentHp,
                    boss.CurrentPhaseIndex,
                    boss.TotalDamageDealt))
                .ToArray(),
            new Dictionary<string, long>(state.PlayerDamageRankings, StringComparer.Ordinal),
            state.LastDefeatedTime,
            state.DefeatCount);
    }

    public WorldBossState Restore(WorldBossStateRecord? record, IContentRepository contentRepository)
    {
        ArgumentNullException.ThrowIfNull(contentRepository);
        var state = new WorldBossState();
        if (record is null)
        {
            return state;
        }

        state.LastDefeatedTime = record.LastDefeatedTime;
        state.DefeatCount = record.DefeatCount;
        foreach (var boss in record.ActiveBosses)
        {
            var definition = contentRepository.GetWorldBoss(boss.DefinitionId);
            state.ActiveBosses.Add(WorldBossInstance.Restore(
                definition,
                boss.InstanceId,
                boss.CurrentHp,
                boss.CurrentPhaseIndex,
                boss.TotalDamageDealt));
        }

        foreach (var pair in record.PlayerDamageRankings)
        {
            state.PlayerDamageRankings[pair.Key] = pair.Value;
        }

        return state;
    }
}
