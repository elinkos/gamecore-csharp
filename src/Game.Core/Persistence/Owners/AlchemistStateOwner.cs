using Game.Core.Crafting;

namespace Game.Core.Persistence;

/// <summary>
/// 炼金/锻造进度的存档 owner：Save/Restore 映射唯一来源（roadmap §8.2）。
/// </summary>
public sealed class AlchemistStateOwner : IFeatureStateOwner<AlchemistState, AlchemistStateRecord>
{
    public const string FeatureIdValue = "alchemist";

    public string FeatureId => FeatureIdValue;

    public AlchemistStateRecord Save(AlchemistState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new AlchemistStateRecord(
            state.AlchemyLevel,
            state.AlchemyExp,
            OwnerRecordHelper.SortOrdinal(state.UnlockedAlchemyRecipes),
            state.SmithingLevel,
            state.SmithingExp,
            OwnerRecordHelper.SortOrdinal(state.UnlockedSmithingRecipes),
            state.EquippedFurnaceId,
            state.EquippedSmithingAnvilId);
    }

    public AlchemistState Restore(AlchemistStateRecord? record)
    {
        if (record is null)
        {
            return new AlchemistState();
        }

        var state = new AlchemistState
        {
            AlchemyLevel = record.AlchemyLevel,
            AlchemyExp = record.AlchemyExp,
            SmithingLevel = record.SmithingLevel,
            SmithingExp = record.SmithingExp,
            EquippedFurnaceId = record.EquippedFurnaceId,
            EquippedSmithingAnvilId = record.EquippedSmithingAnvilId,
        };
        state.UnlockedAlchemyRecipes.UnionWith(record.UnlockedAlchemyRecipes);
        state.UnlockedSmithingRecipes.UnionWith(record.UnlockedSmithingRecipes);
        return state;
    }
}
