using Game.Core.Venue;

namespace Game.Core.Persistence;

/// <summary>
/// 场景造访的存档 owner：Save/Restore 映射唯一来源（roadmap §8.2）。
/// </summary>
public sealed class VenueStateOwner : IFeatureStateOwner<VenueServiceState, VenueServiceStateRecord>
{
    public const string FeatureIdValue = "venues";

    public string FeatureId => FeatureIdValue;

    public VenueServiceStateRecord Save(VenueServiceState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new VenueServiceStateRecord(
            new Dictionary<string, int>(state.VisitCounts, StringComparer.Ordinal),
            OwnerRecordHelper.SortOrdinal(state.UnlockedVenues));
    }

    public VenueServiceState Restore(VenueServiceStateRecord? record)
    {
        var state = new VenueServiceState();
        if (record is null)
        {
            return state;
        }

        foreach (var pair in record.VisitCounts)
        {
            state.VisitCounts[pair.Key] = pair.Value;
        }

        state.UnlockedVenues.UnionWith(record.UnlockedVenues);
        return state;
    }
}
