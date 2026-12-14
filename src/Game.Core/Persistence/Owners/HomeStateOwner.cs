using Game.Core.Home;

namespace Game.Core.Persistence;

/// <summary>
/// 家园建设的存档 owner：Save/Restore 映射唯一来源（roadmap §8.2）。
/// </summary>
public sealed class HomeStateOwner : IFeatureStateOwner<HomeState, HomeStateRecord>
{
    public const string FeatureIdValue = "home";

    public string FeatureId => FeatureIdValue;

    public HomeStateRecord Save(HomeState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new HomeStateRecord(
            state.Level,
            new Dictionary<BuildingType, int>(state.BuildingLevels),
            state.SpiritEnergy,
            state.MaxSpiritEnergy);
    }

    public HomeState Restore(HomeStateRecord? record)
    {
        if (record is null)
        {
            return new HomeState();
        }

        var state = new HomeState
        {
            Level = record.Level,
            SpiritEnergy = record.SpiritEnergy,
            MaxSpiritEnergy = record.MaxSpiritEnergy,
        };
        foreach (var pair in record.BuildingLevels)
        {
            state.BuildingLevels[pair.Key] = pair.Value;
        }

        return state;
    }
}
