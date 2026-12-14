using Game.Core.Formation;

namespace Game.Core.Persistence;

/// <summary>
/// 阵法习得的存档 owner：Save/Restore 映射唯一来源（roadmap §8.2）。
/// </summary>
public sealed class FormationStateOwner : IFeatureStateOwner<FormationState, FormationStateRecord>
{
    public const string FeatureIdValue = "formations";

    public string FeatureId => FeatureIdValue;

    public FormationStateRecord Save(FormationState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new FormationStateRecord(
            OwnerRecordHelper.SortOrdinal(state.KnownFormations),
            state.SkillLevel,
            state.SkillExp);
    }

    public FormationState Restore(FormationStateRecord? record)
    {
        var state = new FormationState();
        if (record is null)
        {
            return state;
        }

        state.SkillLevel = record.SkillLevel;
        state.SkillExp = record.SkillExp;
        state.KnownFormations.UnionWith(record.KnownFormations);
        return state;
    }
}
