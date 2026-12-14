using Game.Core.Skill;

namespace Game.Core.Persistence;

/// <summary>
/// 技能精通加成的存档 owner：Save/Restore 映射唯一来源（roadmap §8.2）。
/// </summary>
public sealed class SkillMasteryStateOwner : IFeatureStateOwner<SkillMasteryState, SkillMasteryStateRecord>
{
    public const string FeatureIdValue = "skill_mastery";

    public string FeatureId => FeatureIdValue;

    public SkillMasteryStateRecord Save(SkillMasteryState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new SkillMasteryStateRecord(
            new Dictionary<string, int>(state.MaxLevelBonuses, StringComparer.Ordinal));
    }

    public SkillMasteryState Restore(SkillMasteryStateRecord? record) =>
        SkillMasteryState.Restore(record?.MaxLevelBonuses);
}
