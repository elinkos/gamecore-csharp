using Game.Core.Storage;

namespace Game.Application;

/// <summary>
/// 仓库/库存扩展服务。
/// 对应设计文档 04_装备法宝/背包仓库系统.md。
/// </summary>
public sealed class WarehouseService
{
    private readonly GameSession _session;
    public WarehouseService(GameSession session) => _session = session;

    private WarehouseState State => _session.State.Warehouse;
    private QuickSlotBar QuickSlots => _session.State.QuickSlots;

    /// <summary>存入个人仓库。</summary>
    public bool Deposit(string sectionLabel, string itemId, int quantity)
    {
        var section = GetSection(sectionLabel);
        return section is not null && section.AddItem(itemId, quantity);
    }

    /// <summary>取出到背包。</summary>
    public bool Withdraw(string sectionLabel, string itemId, int quantity)
    {
        var section = GetSection(sectionLabel);
        if (section is null) return false;
        return section.RemoveItem(itemId, quantity);
    }

    /// <summary>设置快捷栏。</summary>
    public bool SetQuickSlot(int index, string? itemId) =>
        QuickSlots.SetSlot(index, itemId);

    /// <summary>消耗耐久度。</summary>
    public void DamageItem(string instanceId, int amount)
    {
        var ext = State.GetOrCreateExtension(instanceId);
        ext.TakeDamage(amount);
    }

    /// <summary>修理物品。</summary>
    public void RepairItem(string instanceId, int amount)
    {
        var ext = State.GetOrCreateExtension(instanceId);
        ext.Repair(amount);
    }

    /// <summary>锁定/解锁物品。</summary>
    public void SetLocked(string instanceId, bool locked)
    {
        State.GetOrCreateExtension(instanceId).IsLocked = locked;
    }

    private StorageSection? GetSection(string label) => label switch
    {
        "personal" => State.Personal,
        "guild" => State.Guild,
        "materials" => State.MaterialBag,
        _ => null,
    };
}
