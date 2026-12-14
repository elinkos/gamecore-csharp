using System.Text.Json.Serialization;

namespace Game.Core.Storage;

/// <summary>
/// 物品品质。
/// 对应设计文档 04_装备法宝/背包仓库系统.md 三。
/// </summary>
public enum ItemQuality
{
    Common,      // 普通 - 灰色
    Uncommon,    // 优秀 - 绿色
    Rare,        // 稀有 - 蓝色
    Epic,        // 史诗 - 紫色
    Legendary,   // 传说 - 橙色
    Mythic,      // 神话 - 红色
    Divine,      // 仙器 - 金色
}

/// <summary>
/// 绑定类型。
/// </summary>
public enum BindType
{
    None,        // 不绑定 - 可交易
    EquipBind,   // 装备绑定 - 穿上即绑
    AcquireBind, // 获得绑定 - 获取即绑
    AccountBind, // 账号绑定
}

/// <summary>
/// 物品实例扩展（品质/耐久/绑定）。
/// 每个 ItemInstance 可以挂载这个状态。
/// </summary>
public sealed class ItemExtension
{
    public string InstanceId { get; }
    public ItemQuality Quality { get; set; } = ItemQuality.Common;
    public BindType BindType { get; set; } = BindType.None;
    public int DurabilityCurrent { get; set; } = 100;
    public int DurabilityMax { get; set; } = 100;
    public bool IsLocked { get; set; }

    [JsonConstructor]
    public ItemExtension(string instanceId) => InstanceId = instanceId;

    public bool IsBound => BindType != BindType.None;
    public double DurabilityPercent => (double)DurabilityCurrent / DurabilityMax;

    /// <summary>消耗耐久。</summary>
    public void TakeDamage(int amount) =>
        DurabilityCurrent = Math.Max(0, DurabilityCurrent - amount);

    /// <summary>修理。</summary>
    public void Repair(int amount) =>
        DurabilityCurrent = Math.Min(DurabilityMax, DurabilityCurrent + amount);
}

/// <summary>
/// 仓库格子。
/// </summary>
public sealed class StorageSlot
{
    public string? ItemId { get; set; }
    public int Quantity { get; set; }
    public string? ExtensionId { get; set; } // ItemExtension 关联
}

/// <summary>
/// 仓库定义（个人/宗门/家族）。
/// </summary>
public sealed class StorageSection
{
    public string Label { get; }

    public List<StorageSlot> Slots { get; set; } = new();

    public int MaxSlots { get; set; }

    [JsonConstructor]
    public StorageSection(string label, int maxSlots)
    {
        Label = label;
        MaxSlots = maxSlots;
        Slots.Capacity = maxSlots;
    }

    public int UsedSlots => Slots.Count(s => s.ItemId is not null);
    public bool IsFull => UsedSlots >= MaxSlots;

    public bool AddItem(string itemId, int quantity, string? extId = null)
    {
        if (IsFull) return false;

        // 合并已有
        var existing = Slots.FirstOrDefault(s => s.ItemId == itemId && s.ExtensionId == extId);
        if (existing is not null)
        {
            existing.Quantity += quantity;
            return true;
        }

        Slots.Add(new StorageSlot { ItemId = itemId, Quantity = quantity, ExtensionId = extId });
        return true;
    }

    public bool RemoveItem(string itemId, int quantity)
    {
        var slot = Slots.FirstOrDefault(s => s.ItemId == itemId);
        if (slot is null) return false;

        if (slot.Quantity > quantity)
        {
            slot.Quantity -= quantity;
            return true;
        }

        Slots.Remove(slot);
        return true;
    }
}

/// <summary>
/// 仓库状态（持久化）。
/// </summary>
public sealed class WarehouseState
{
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public StorageSection Personal { get; } = new("个人仓库", 50);

    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public StorageSection Guild { get; } = new("宗门仓库", 100);

    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public StorageSection MaterialBag { get; } = new("材料袋", 200);

    /// <summary>物品扩展查找表。</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public Dictionary<string, ItemExtension> Extensions { get; } = new();

    public ItemExtension GetOrCreateExtension(string instanceId)
    {
        if (!Extensions.TryGetValue(instanceId, out var ext))
        {
            ext = new ItemExtension(instanceId);
            Extensions[instanceId] = ext;
        }
        return ext;
    }
}

/// <summary>
/// 快速栏配置。
/// </summary>
public sealed class QuickSlotBar
{
    public List<string?> SlotItems { get; set; } = new(new string?[8]);

    public bool SetSlot(int index, string? itemId)
    {
        if (index < 0 || index >= SlotItems.Count) return false;
        SlotItems[index] = itemId;
        return true;
    }

    public string? GetSlot(int index) =>
        index >= 0 && index < SlotItems.Count ? SlotItems[index] : null;
}
