using Game.Foundation.Abstractions;
using Game.Core.Artifact;

namespace Game.Core.Persistence;

/// <summary>
/// 神器背包的存档 owner：Save/Restore 映射唯一来源（roadmap §8.2）。
/// 恢复期需要内容仓储把 record 的神器定义 id 还原为实例（IContentFeatureStateOwner）。
/// </summary>
public sealed class ArtifactStateOwner : IContentFeatureStateOwner<ArtifactInventory, ArtifactInventoryRecord>
{
    public const string FeatureIdValue = "artifacts";

    public string FeatureId => FeatureIdValue;

    public ArtifactInventoryRecord Save(ArtifactInventory state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new ArtifactInventoryRecord(
            state.Artifacts.Values
                .OrderBy(static artifact => artifact.Id, StringComparer.Ordinal)
                .Select(static artifact => new ArtifactInstanceRecord(
                    artifact.Id,
                    artifact.Definition.Id,
                    artifact.Level,
                    artifact.Experience,
                    artifact.Synergy,
                    OwnerRecordHelper.SortOrdinal(artifact.UnlockedSkillIds),
                    artifact.OwnerId))
                .ToArray(),
            new Dictionary<string, string>(state.EquippedArtifactIds, StringComparer.Ordinal));
    }

    public ArtifactInventory Restore(ArtifactInventoryRecord? record, IContentRepository contentRepository)
    {
        ArgumentNullException.ThrowIfNull(contentRepository);
        var state = new ArtifactInventory();
        if (record is null)
        {
            return state;
        }

        foreach (var artifact in record.Artifacts)
        {
            var definition = contentRepository.GetArtifact(artifact.DefinitionId);
            state.AddArtifact(ArtifactInstance.Restore(
                artifact.Id,
                definition,
                artifact.Level,
                artifact.Experience,
                artifact.Synergy,
                artifact.UnlockedSkillIds,
                artifact.OwnerId));
        }

        foreach (var pair in record.EquippedArtifactIds)
        {
            state.EquippedArtifactIds[pair.Key] = pair.Value;
        }

        return state;
    }
}
