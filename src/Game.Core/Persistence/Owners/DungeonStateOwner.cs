using Game.Core.Dungeon;

namespace Game.Core.Persistence;

/// <summary>
/// 秘境进度的存档 owner：Save/Restore 映射唯一来源（roadmap §8.2）。
/// </summary>
public sealed class DungeonStateOwner : IFeatureStateOwner<DungeonState, DungeonStateRecord>
{
    public const string FeatureIdValue = "dungeons";

    public string FeatureId => FeatureIdValue;

    public DungeonStateRecord Save(DungeonState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new DungeonStateRecord(
            new Dictionary<string, int>(state.DailyCompletions, StringComparer.Ordinal),
            new Dictionary<string, int>(state.DailyClaims, StringComparer.Ordinal),
            state.LastDailyReset);
    }

    public DungeonState Restore(DungeonStateRecord? record)
    {
        var state = new DungeonState();
        if (record is null)
        {
            return state;
        }

        state.LastDailyReset = record.LastDailyReset;
        foreach (var pair in record.DailyCompletions)
        {
            state.DailyCompletions[pair.Key] = pair.Value;
        }

        foreach (var pair in record.DailyClaims)
        {
            state.DailyClaims[pair.Key] = pair.Value;
        }

        return state;
    }
}
