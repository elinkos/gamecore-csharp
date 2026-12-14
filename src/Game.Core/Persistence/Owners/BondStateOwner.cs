using Game.Core.Bond;

namespace Game.Core.Persistence;

/// <summary>
/// 羁绊关系的存档 owner：Save/Restore 映射唯一来源（roadmap §8.2）。
/// </summary>
public sealed class BondStateOwner : IFeatureStateOwner<BondState, BondStateRecord>
{
    public const string FeatureIdValue = "bonds";

    public string FeatureId => FeatureIdValue;

    public BondStateRecord Save(BondState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new BondStateRecord(
            new Dictionary<string, BondRecord>(state.Bonds, StringComparer.Ordinal));
    }

    public BondState Restore(BondStateRecord? record)
    {
        var state = new BondState();
        if (record is null)
        {
            return state;
        }

        foreach (var pair in record.Bonds)
        {
            state.Bonds[pair.Key] = pair.Value;
        }

        return state;
    }
}
