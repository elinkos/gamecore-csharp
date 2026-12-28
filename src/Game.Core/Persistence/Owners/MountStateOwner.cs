using Game.Foundation.Abstractions;
using Game.Core.Mount;

namespace Game.Core.Persistence;

/// <summary>
/// 坐骑马厩的存档 owner：Save/Restore 映射唯一来源（roadmap §8.2）。
/// 恢复期需要内容仓储把 record 的坐骑定义 id 还原为实例（IContentFeatureStateOwner）。
/// </summary>
public sealed class MountStateOwner : IContentFeatureStateOwner<MountStable, MountStableRecord>
{
    public const string FeatureIdValue = "mounts";

    public string FeatureId => FeatureIdValue;

    public MountStableRecord Save(MountStable state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new MountStableRecord(
            state.Mounts.Values
                .OrderBy(static mount => mount.InstanceId, StringComparer.Ordinal)
                .Select(static mount => new MountInstanceRecord(
                    mount.InstanceId,
                    mount.Definition.Id,
                    mount.Level,
                    mount.Experience,
                    mount.Loyalty,
                    mount.StaminaCurrent,
                    mount.OwnerId,
                    mount.IsActive))
                .ToArray(),
            new Dictionary<string, string>(state.ActiveMountIds, StringComparer.Ordinal),
            state.StableLevel);
    }

    public MountStable Restore(MountStableRecord? record, IContentRepository contentRepository)
    {
        ArgumentNullException.ThrowIfNull(contentRepository);
        var state = new MountStable();
        if (record is null)
        {
            return state;
        }

        state.StableLevel = record.StableLevel;
        foreach (var mount in record.Mounts)
        {
            var definition = contentRepository.GetMount(mount.DefinitionId);
            state.AddMount(MountInstance.Restore(
                mount.InstanceId,
                definition,
                mount.Level,
                mount.Experience,
                mount.Loyalty,
                mount.StaminaCurrent,
                mount.OwnerId,
                mount.IsActive));
        }

        foreach (var pair in record.ActiveMountIds)
        {
            state.ActiveMountIds[pair.Key] = pair.Value;
        }

        return state;
    }
}
