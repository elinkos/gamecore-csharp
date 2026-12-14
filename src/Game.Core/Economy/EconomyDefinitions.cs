using System.Text.Json.Serialization;

namespace Game.Core.Economy;

/// <summary>
/// 货币类型。
/// 对应设计文档 07_经济系统/经济系统详解.md。
/// </summary>
public enum CurrencyType { Copper, Silver, Gold, SpiritStone }

/// <summary>
/// 交易场所等级。
/// </summary>
public enum MarketTier { Village, Town, City, Capital, BlackMarket }

/// <summary>
/// 钱包（多货币）。
/// </summary>
public sealed class CurrencyWallet
{
    public long Copper { get; set; }        // 铜钱
    public long Silver { get; set; }        // 银两
    public long Gold { get; set; }          // 金元宝
    public long SpiritStone { get; set; }   // 灵石

    public long GetBalance(CurrencyType type) => type switch
    {
        CurrencyType.Copper => Copper,
        CurrencyType.Silver => Silver,
        CurrencyType.Gold => Gold,
        CurrencyType.SpiritStone => SpiritStone,
        _ => 0,
    };

    public void Add(CurrencyType type, long amount)
    {
        switch (type)
        {
            case CurrencyType.Copper: Copper += amount; break;
            case CurrencyType.Silver: Silver += amount; break;
            case CurrencyType.Gold: Gold += amount; break;
            case CurrencyType.SpiritStone: SpiritStone += amount; break;
        }
    }

    public bool Spend(CurrencyType type, long amount)
    {
        if (GetBalance(type) < amount) return false;
        Add(type, -amount);
        return true;
    }
}

/// <summary>
/// 商品模板。
/// </summary>
public sealed record GoodTemplate(
    string ItemId,
    long BasePriceCopper,
    CurrencyType PriceCurrency,
    MarketTier AvailableTier,
    int StockPerDay = 10);

/// <summary>
/// 经济活动状态（持久化）。
/// </summary>
public sealed class EconomyState
{
    /// <summary>钱包。</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public CurrencyWallet Wallet { get; } = new();

    /// <summary>当前市场库存 (itemId → 剩余数量)。</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public Dictionary<string, int> MarketStock { get; } = new();

    /// <summary>当日已刷新。</summary>
    public DateTime LastRestockDate { get; set; } = DateTime.MinValue;

    /// <summary>价格偏移系数（动态物价，0.5-2.0）。</summary>
    public double PriceMultiplier { get; set; } = 1.0;

    /// <summary>日常刷新市场。时间由调用方注入，本方法保持纯函数。</summary>
    public bool TryRestock(DateTime todayUtc)
    {
        if (LastRestockDate >= todayUtc) return false;
        LastRestockDate = todayUtc;
        return true;
    }

    /// <summary>尝试购买。</summary>
    public bool CanBuy(string itemId, int quantity) =>
        MarketStock.GetValueOrDefault(itemId) >= quantity;

    /// <summary>购买扣减库存。</summary>
    public void DeductStock(string itemId, int quantity)
    {
        if (MarketStock.TryGetValue(itemId, out var stock))
            MarketStock[itemId] = Math.Max(0, stock - quantity);
    }
}
