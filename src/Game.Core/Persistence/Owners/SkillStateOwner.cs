using Game.Core.Skill;

namespace Game.Core.Persistence;

/// <summary>
/// 技能习得与熟练度的存档 owner：Save/Restore 映射唯一来源（roadmap §8.2）。
/// </summary>
public sealed class SkillStateOwner : IFeatureStateOwner<SkillState, SkillStateRecord>
{
    public const string FeatureIdValue = "skills";

    public string FeatureId => FeatureIdValue;

    public SkillStateRecord Save(SkillState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new SkillStateRecord(
            OwnerRecordHelper.SortOrdinal(state.LearnedSkillIds),
            new Dictionary<string, int>(state.SkillProficiency, StringComparer.Ordinal),
            OwnerRecordHelper.SortOrdinal(state.UnlockedNodeIds),
            state.SkillTreeLevel,
            state.MaxEnergy);
    }

    public SkillState Restore(SkillStateRecord? record)
    {
        var state = new SkillState();
        if (record is null)
        {
            return state;
        }

        state.SkillTreeLevel = record.SkillTreeLevel;
        state.MaxEnergy = record.MaxEnergy;
        state.LearnedSkillIds.UnionWith(record.LearnedSkillIds);
        foreach (var pair in record.SkillProficiency)
        {
            state.SkillProficiency[pair.Key] = pair.Value;
        }

        state.UnlockedNodeIds.UnionWith(record.UnlockedNodeIds);
        return state;
    }
}
