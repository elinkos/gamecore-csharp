using Game.Core.Economy;

namespace Game.Application;

/// <summary>
/// 经济系统服务。
/// 对应设计文档 07_经济系统/经济系统详解.md。
/// </summary>
public sealed class EconomyService
{
    private readonly GameSession _session;
    public EconomyService(GameSession session) => _session = session;

    private EconomyState State => _session.State.Economy;
    private CurrencyWallet Wallet => State.Wallet;

    public long GetCurrency(CurrencyType type) => Wallet.GetBalance(type);

    public void AddCurrency(CurrencyType type, long amount)
    {
        Wallet.Add(type, amount);
        _session.Events.Publish(new CurrencyChangedEvent());
    }

    public bool Spend(CurrencyType type, long amount)
    {
        if (!Wallet.Spend(type, amount)) return false;
        _session.Events.Publish(new CurrencyChangedEvent());
        return true;
    }

    public long TotalWealthEstimate()
    {
        return Wallet.Copper / 10000
             + Wallet.Silver
             + Wallet.SpiritStone * 100;
    }

    public bool BuyItem(string itemId, long price, CurrencyType currency)
    {
        if (!Spend(currency, price)) return false;
        _session.InventoryService.AddItem(itemId, 1);
        return true;
    }

    public bool SellItem(string itemId, long price, CurrencyType currency)
    {
        _session.InventoryService.RemoveItem(itemId, 1);
        AddCurrency(currency, price);
        return true;
    }
}
