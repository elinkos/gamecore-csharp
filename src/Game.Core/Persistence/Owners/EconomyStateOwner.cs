using Game.Core.Economy;

namespace Game.Core.Persistence;

/// <summary>
/// 钱庄/市场经济的存档 owner：Save/Restore 映射唯一来源（roadmap §8.2）。
/// </summary>
public sealed class EconomyStateOwner : IFeatureStateOwner<EconomyState, EconomyStateRecord>
{
    public const string FeatureIdValue = "economy";

    public string FeatureId => FeatureIdValue;

    public EconomyStateRecord Save(EconomyState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new EconomyStateRecord(
            state.Wallet.Copper,
            state.Wallet.Silver,
            state.Wallet.Gold,
            state.Wallet.SpiritStone,
            new Dictionary<string, int>(state.MarketStock, StringComparer.Ordinal),
            state.LastRestockDate,
            state.PriceMultiplier);
    }

    public EconomyState Restore(EconomyStateRecord? record)
    {
        var state = new EconomyState();
        if (record is null)
        {
            return state;
        }

        state.LastRestockDate = record.LastRestockDate;
        state.PriceMultiplier = record.PriceMultiplier;
        state.Wallet.Copper = record.Copper;
        state.Wallet.Silver = record.Silver;
        state.Wallet.Gold = record.Gold;
        state.Wallet.SpiritStone = record.SpiritStone;
        foreach (var pair in record.MarketStock)
        {
            state.MarketStock[pair.Key] = pair.Value;
        }

        return state;
    }
}
