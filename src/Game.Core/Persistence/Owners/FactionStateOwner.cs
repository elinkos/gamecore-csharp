using Game.Core.Faction;

namespace Game.Core.Persistence;

/// <summary>
/// 门派声望与战争的存档 owner：Save/Restore 映射唯一来源（roadmap §8.2）。
/// </summary>
public sealed class FactionStateOwner : IFeatureStateOwner<FactionState, FactionStateRecord>
{
    public const string FeatureIdValue = "factions";

    public string FeatureId => FeatureIdValue;

    public FactionStateRecord Save(FactionState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new FactionStateRecord(
            new Dictionary<string, int>(state.Reputation, StringComparer.Ordinal),
            state.Relations.ToDictionary(
                static pair => pair.Key,
                static pair => (IReadOnlyDictionary<string, FactionRelation>)new Dictionary<string, FactionRelation>(pair.Value, StringComparer.Ordinal),
                StringComparer.Ordinal),
            state.ActiveWars.ToArray(),
            state.CompletedWars.ToArray());
    }

    public FactionState Restore(FactionStateRecord? record)
    {
        var state = new FactionState();
        if (record is null)
        {
            return state;
        }

        foreach (var pair in record.Reputation)
        {
            state.Reputation[pair.Key] = pair.Value;
        }

        foreach (var pair in record.Relations)
        {
            state.Relations[pair.Key] = pair.Value.ToDictionary(
                static relation => relation.Key,
                static relation => relation.Value,
                StringComparer.Ordinal);
        }

        state.ActiveWars.AddRange(record.ActiveWars);
        state.CompletedWars.AddRange(record.CompletedWars);
        return state;
    }
}
