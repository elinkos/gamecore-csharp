using Game.Core.Storage;

namespace Game.Application;

/// <summary>
/// 仓库/背包系统服务。
/// 对应设计文档 04_装备法宝/背包仓库系统.md。
/// </summary>
public sealed class StorageService
{
    private readonly GameSession _session;
    public StorageService(GameSession session) => _session = session;

    private WarehouseState Warehouse => _session.State.Warehouse;
    private QuickSlotBar QuickSlots => _session.State.QuickSlots;

    /// <summary>存入个人仓库。</summary>
    public bool StoreItem(string itemId, int quantity = 1)
    {
        var stored = Warehouse.Personal.AddItem(itemId, quantity);
        if (stored)
        {
        }
        return stored;
    }

    /// <summary>从个人仓库取出。</summary>
    public bool WithdrawItem(string itemId, int quantity = 1)
    {
        var withdrawn = Warehouse.Personal.RemoveItem(itemId, quantity);
        if (withdrawn)
        {
        }
        return withdrawn;
    }

    /// <summary>获取/创建物品扩展状态。</summary>
    public ItemExtension GetExtension(string itemId) =>
        Warehouse.GetOrCreateExtension(itemId);

    /// <summary>设置快捷栏。</summary>
    public bool SetQuickSlot(int index, string? itemId)
    {
        var set = QuickSlots.SetSlot(index, itemId);
        if (set)
        {
        }
        return set;
    }

    /// <summary>获取快捷栏。</summary>
    public string? GetQuickSlot(int index) =>
        QuickSlots.GetSlot(index);

    /// <summary>修理物品。</summary>
    public bool RepairItem(string itemId, int amount)
    {
        var ext = Warehouse.GetOrCreateExtension(itemId);
        if (ext.DurabilityCurrent >= ext.DurabilityMax) return false;
        ext.Repair(amount);
        return true;
    }

    /// <summary>消耗耐久。</summary>
    public void ConsumeDurability(string itemId, int amount)
    {
        Warehouse.GetOrCreateExtension(itemId).TakeDamage(amount);
    }
}
