using Game.Core.Storage;

namespace Game.Core.Persistence;

/// <summary>
/// 快捷栏的存档 owner：Save/Restore 映射唯一来源（roadmap §8.2）。
/// </summary>
public sealed class QuickSlotStateOwner : IFeatureStateOwner<QuickSlotBar, QuickSlotBarRecord>
{
    public const string FeatureIdValue = "quick_slots";

    public string FeatureId => FeatureIdValue;

    public QuickSlotBarRecord Save(QuickSlotBar state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new QuickSlotBarRecord(state.SlotItems.ToArray());
    }

    public QuickSlotBar Restore(QuickSlotBarRecord? record)
    {
        if (record is null)
        {
            return new QuickSlotBar();
        }

        return new QuickSlotBar { SlotItems = record.SlotItems.ToList() };
    }
}
