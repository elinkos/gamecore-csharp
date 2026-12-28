using Game.Foundation.Abstractions;
using Game.Core.Roster;

namespace Game.Core.Persistence;

/// <summary>
/// 同伴名册的存档 owner：Save/Restore 映射唯一来源（roadmap §8.2）。
/// 恢复期需要内容仓储把 record 的同伴模板 id 还原为实例（IContentFeatureStateOwner）。
/// </summary>
public sealed class RosterStateOwner : IContentFeatureStateOwner<RosterState, RosterStateRecord>
{
    public const string FeatureIdValue = "roster";

    public string FeatureId => FeatureIdValue;

    public RosterStateRecord Save(RosterState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new RosterStateRecord(
            state.Companions.Values
                .OrderBy(static companion => companion.InstanceId, StringComparer.Ordinal)
                .Select(static companion => new CompanionInstanceRecord(
                    companion.InstanceId,
                    companion.Template.Id,
                    companion.Quality,
                    companion.Level,
                    companion.Experience,
                    OwnerRecordHelper.SortOrdinal(companion.LearnedSkillIds)))
                .ToArray(),
            state.FormationPresets
                .Select(static preset => (IReadOnlyList<string>)preset.ToArray())
                .ToArray(),
            state.ActivePresetIndex,
            OwnerRecordHelper.SortOrdinal(state.BestiaryUnlockedIds));
    }

    public RosterState Restore(RosterStateRecord? record, IContentRepository contentRepository)
    {
        ArgumentNullException.ThrowIfNull(contentRepository);
        var state = new RosterState();
        if (record is null)
        {
            return state;
        }

        state.ActivePresetIndex = record.ActivePresetIndex;
        state.FormationPresets.Clear();
        state.FormationPresets.AddRange(record.FormationPresets.Select(static preset => preset.ToList()));
        foreach (var companion in record.Companions)
        {
            var template = contentRepository.GetCompanion(companion.TemplateId);
            state.AddCompanion(CompanionInstance.Restore(
                companion.InstanceId,
                template,
                companion.Quality,
                companion.Level,
                companion.Experience,
                companion.LearnedSkillIds));
        }

        state.BestiaryUnlockedIds.UnionWith(record.BestiaryUnlockedIds);
        return state;
    }
}
