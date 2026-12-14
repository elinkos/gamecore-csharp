using Game.Core.Storage;

namespace Game.Core.Persistence;

/// <summary>
/// 仓库分节与物品扩展的存档 owner：Save/Restore 映射唯一来源（roadmap §8.2）。
/// </summary>
public sealed class WarehouseStateOwner : IFeatureStateOwner<WarehouseState, WarehouseStateRecord>
{
    public const string FeatureIdValue = "warehouse";

    public string FeatureId => FeatureIdValue;

    public WarehouseStateRecord Save(WarehouseState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new WarehouseStateRecord(
            CreateSection(state.Personal),
            CreateSection(state.Guild),
            CreateSection(state.MaterialBag),
            state.Extensions.ToDictionary(
                static pair => pair.Key,
                static pair => new ItemExtensionRecord(
                    pair.Value.InstanceId,
                    pair.Value.Quality,
                    pair.Value.BindType,
                    pair.Value.DurabilityCurrent,
                    pair.Value.DurabilityMax,
                    pair.Value.IsLocked),
                StringComparer.Ordinal));
    }

    public WarehouseState Restore(WarehouseStateRecord? record)
    {
        var state = new WarehouseState();
        if (record is null)
        {
            return state;
        }

        RestoreSection(state.Personal, record.Personal);
        RestoreSection(state.Guild, record.Guild);
        RestoreSection(state.MaterialBag, record.MaterialBag);
        foreach (var pair in record.Extensions)
        {
            state.Extensions[pair.Key] = new ItemExtension(pair.Value.InstanceId)
            {
                Quality = pair.Value.Quality,
                BindType = pair.Value.BindType,
                DurabilityCurrent = pair.Value.DurabilityCurrent,
                DurabilityMax = pair.Value.DurabilityMax,
                IsLocked = pair.Value.IsLocked,
            };
        }

        return state;
    }

    private static StorageSectionRecord CreateSection(StorageSection section) => new(
        section.Label,
        section.MaxSlots,
        section.Slots.Select(static slot => new StorageSlotRecord(slot.ItemId, slot.Quantity, slot.ExtensionId)).ToArray());

    private static void RestoreSection(StorageSection target, StorageSectionRecord record)
    {
        target.MaxSlots = record.MaxSlots;
        target.Slots.Clear();
        target.Slots.AddRange(record.Slots.Select(static slot => new StorageSlot
        {
            ItemId = slot.ItemId,
            Quantity = slot.Quantity,
            ExtensionId = slot.ExtensionId,
        }));
    }
}
