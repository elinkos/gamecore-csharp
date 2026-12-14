namespace Game.Core.Skill;

public sealed class SkillMasteryState
{
    private readonly Dictionary<string, int> _maxLevelBonuses = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, int> MaxLevelBonuses => _maxLevelBonuses;

    public int GetMaxLevelBonus(string skillId) =>
        _maxLevelBonuses.TryGetValue(skillId, out var bonus) ? bonus : 0;

    public int AddMaxLevelBonus(string skillId, int levels)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(skillId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(levels);
        var next = checked(GetMaxLevelBonus(skillId) + levels);
        _maxLevelBonuses[skillId] = next;
        return next;
    }

    public void SetMaxLevelBonus(string skillId, int levels)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(skillId);
        ArgumentOutOfRangeException.ThrowIfNegative(levels);
        if (levels == 0)
        {
            _maxLevelBonuses.Remove(skillId);
            return;
        }

        _maxLevelBonuses[skillId] = levels;
    }

    public static SkillMasteryState Restore(IReadOnlyDictionary<string, int>? bonuses)
    {
        var state = new SkillMasteryState();
        if (bonuses is null)
        {
            return state;
        }

        foreach (var pair in bonuses)
        {
            state.SetMaxLevelBonus(pair.Key, pair.Value);
        }
        return state;
    }
}
