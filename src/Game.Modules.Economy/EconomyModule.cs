using System.Text.Json;
using System.Text.Json.Serialization;
using Game.Foundation.Abstractions;
using Game.Foundation.Runtime;
using Game.Foundation.Serialization;

namespace Game.Modules.Economy;

public sealed record ItemSpec(string ItemId, int MaxStack = 999);

public sealed record CurrencyDelta(string CurrencyId, long Amount);

public sealed record ItemDelta(string ItemId, int Amount);

public sealed record AtomicTransactionPlan(
    IReadOnlyList<CurrencyDelta>? Currencies = null,
    IReadOnlyList<ItemDelta>? Items = null);

public readonly record struct TransactionResult(
    bool Success,
    string? ErrorCode = null,
    string? Detail = null);

public sealed record LootEntry(
    string ItemId,
    int Weight,
    int MinQuantity = 1,
    int MaxQuantity = 1);

public sealed record LootTableDefinition(
    string TableId,
    IReadOnlyList<LootEntry> Entries,
    int RollCount = 1,
    IReadOnlyList<ItemDelta>? Guaranteed = null);

public sealed record WalletChangedEvent(string CurrencyId, long Before, long After, long Delta);
public sealed record InventoryChangedEvent(string ItemId, int Before, int After, int Delta);

public sealed record EconomySnapshot(
    IReadOnlyDictionary<string, long> Currencies,
    IReadOnlyDictionary<string, int> Items);

[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(EconomySnapshot))]
public partial class EconomyJsonContext : JsonSerializerContext
{
    public static EconomyJsonContext PortableDefault { get; } = new(GameJson.CreateOptionsWithoutResolver());
}

/// <summary>
/// 跨品类通用经济系统：多币种钱包、堆叠背包、预检原子交易与确定性权重掉落表（零题材字段）。
/// </summary>
public sealed class EconomySystem
{
    public const string DefaultCapabilityId = "module.economy";
    public const string WalletChangedTopic = "economy.wallet.changed";
    public const string InventoryChangedTopic = "economy.inventory.changed";

    private readonly Dictionary<string, long> _currencies = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _items = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ItemSpec> _itemSpecs = new(StringComparer.Ordinal);
    private readonly int? _maxDistinctItems;
    private ModularRuntimeContext? _context;

    public EconomySystem(
        IEnumerable<ItemSpec>? itemSpecs = null,
        IReadOnlyDictionary<string, long>? initialCurrencies = null,
        IReadOnlyDictionary<string, int>? initialItems = null,
        int? maxDistinctItems = null)
    {
        if (maxDistinctItems is < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxDistinctItems), "MaxDistinctItems must be >= 1 when specified.");
        }

        _maxDistinctItems = maxDistinctItems;
        if (itemSpecs is not null)
        {
            foreach (var spec in itemSpecs)
            {
                ArgumentNullException.ThrowIfNull(spec);
                ArgumentException.ThrowIfNullOrWhiteSpace(spec.ItemId);
                if (spec.MaxStack < 1)
                {
                    throw new ArgumentOutOfRangeException(nameof(itemSpecs), $"Item '{spec.ItemId}' MaxStack must be >= 1.");
                }

                var key = spec.ItemId.Trim();
                if (!_itemSpecs.TryAdd(key, spec with { ItemId = key }))
                {
                    throw new ArgumentException($"Duplicate item spec '{key}'.", nameof(itemSpecs));
                }
            }
        }

        if (initialCurrencies is not null)
        {
            foreach (var (k, v) in initialCurrencies)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(k);
                if (v < 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(initialCurrencies), $"Initial balance for '{k}' cannot be negative.");
                }

                _currencies[k.Trim()] = v;
            }
        }

        if (initialItems is not null)
        {
            foreach (var (k, v) in initialItems)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(k);
                if (v < 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(initialItems), $"Initial count for '{k}' cannot be negative.");
                }

                var key = k.Trim();
                if (v > 0)
                {
                    EnsureWithinItemLimits(key, v);
                    _items[key] = v;
                }
            }
        }
    }

    internal void BindContext(ModularRuntimeContext? context) => _context = context;

    public long GetBalance(string currencyId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(currencyId);
        return _currencies.GetValueOrDefault(currencyId.Trim());
    }

    public int GetItemCount(string itemId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(itemId);
        return _items.GetValueOrDefault(itemId.Trim());
    }

    public bool HasCurrency(string currencyId, long amount)
    {
        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Amount cannot be negative.");
        }

        return GetBalance(currencyId) >= amount;
    }

    public bool HasItem(string itemId, int amount = 1)
    {
        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Amount cannot be negative.");
        }

        return GetItemCount(itemId) >= amount;
    }

    public TransactionResult GrantCurrency(string currencyId, long amount)
    {
        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Grant amount cannot be negative.");
        }

        return ExecuteTransaction(new AtomicTransactionPlan(Currencies: [new CurrencyDelta(currencyId, amount)]));
    }

    public TransactionResult SpendCurrency(string currencyId, long amount)
    {
        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Spend amount cannot be negative.");
        }

        return ExecuteTransaction(new AtomicTransactionPlan(Currencies: [new CurrencyDelta(currencyId, -amount)]));
    }

    public TransactionResult AddItem(string itemId, int amount = 1)
    {
        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Add amount cannot be negative.");
        }

        return ExecuteTransaction(new AtomicTransactionPlan(Items: [new ItemDelta(itemId, amount)]));
    }

    public TransactionResult RemoveItem(string itemId, int amount = 1)
    {
        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Remove amount cannot be negative.");
        }

        return ExecuteTransaction(new AtomicTransactionPlan(Items: [new ItemDelta(itemId, -amount)]));
    }

    /// <summary>
    /// 全部预检通过后一次性提交所有币种与物品变更；任一步不足、越界或溢出则零副作用返回失败。
    /// </summary>
    public TransactionResult ExecuteTransaction(AtomicTransactionPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var nextCurrencies = new Dictionary<string, long>(StringComparer.Ordinal);
        var currencyEvents = new List<WalletChangedEvent>();
        if (plan.Currencies is not null)
        {
            foreach (var delta in plan.Currencies)
            {
                ArgumentNullException.ThrowIfNull(delta);
                if (string.IsNullOrWhiteSpace(delta.CurrencyId))
                {
                    return new TransactionResult(false, "invalid_currency_id");
                }

                var key = delta.CurrencyId.Trim();
                var cur = nextCurrencies.TryGetValue(key, out var staged) ? staged : _currencies.GetValueOrDefault(key);
                long next;
                try
                {
                    next = checked(cur + delta.Amount);
                }
                catch (OverflowException)
                {
                    return new TransactionResult(false, "currency_overflow", key);
                }

                if (next < 0)
                {
                    return new TransactionResult(false, "insufficient_currency", key);
                }

                nextCurrencies[key] = next;
                if (delta.Amount != 0)
                {
                    currencyEvents.Add(new WalletChangedEvent(key, cur, next, delta.Amount));
                }
            }
        }

        var nextItems = new Dictionary<string, int>(StringComparer.Ordinal);
        var itemEvents = new List<InventoryChangedEvent>();
        var distinctCount = _items.Count;
        if (plan.Items is not null)
        {
            foreach (var delta in plan.Items)
            {
                ArgumentNullException.ThrowIfNull(delta);
                if (string.IsNullOrWhiteSpace(delta.ItemId))
                {
                    return new TransactionResult(false, "invalid_item_id");
                }

                var key = delta.ItemId.Trim();
                var cur = nextItems.TryGetValue(key, out var staged) ? staged : _items.GetValueOrDefault(key);
                long nextLong = (long)cur + delta.Amount;
                if (nextLong < 0)
                {
                    return new TransactionResult(false, "insufficient_item", key);
                }

                if (nextLong > int.MaxValue)
                {
                    return new TransactionResult(false, "item_overflow", key);
                }

                var next = (int)nextLong;
                if (_itemSpecs.TryGetValue(key, out var spec) && next > spec.MaxStack)
                {
                    return new TransactionResult(false, "stack_limit_exceeded", key);
                }

                if (cur == 0 && next > 0)
                {
                    distinctCount++;
                    if (_maxDistinctItems.HasValue && distinctCount > _maxDistinctItems.Value)
                    {
                        return new TransactionResult(false, "inventory_full", key);
                    }
                }
                else if (cur > 0 && next == 0)
                {
                    distinctCount--;
                }

                nextItems[key] = next;
                if (delta.Amount != 0)
                {
                    itemEvents.Add(new InventoryChangedEvent(key, cur, next, delta.Amount));
                }
            }
        }

        foreach (var (key, val) in nextCurrencies)
        {
            if (val == 0)
            {
                _currencies.Remove(key);
            }
            else
            {
                _currencies[key] = val;
            }
        }

        foreach (var (key, val) in nextItems)
        {
            if (val == 0)
            {
                _items.Remove(key);
            }
            else
            {
                _items[key] = val;
            }
        }

        if (_context is not null)
        {
            for (var i = 0; i < currencyEvents.Count; i++)
            {
                _context.Events.Publish(WalletChangedTopic, currencyEvents[i]);
            }

            for (var i = 0; i < itemEvents.Count; i++)
            {
                _context.Events.Publish(InventoryChangedTopic, itemEvents[i]);
            }
        }

        return new TransactionResult(true);
    }

    /// <summary>按确定性随机源抽取权重掉落表（零全局 Random）。</summary>
    public static IReadOnlyList<ItemDelta> RollLoot(LootTableDefinition table, IRandomService random)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(random);
        if (table.RollCount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(table), "LootTable RollCount cannot be negative.");
        }

        var totals = new Dictionary<string, int>(StringComparer.Ordinal);
        if (table.Guaranteed is not null)
        {
            foreach (var g in table.Guaranteed)
            {
                ArgumentNullException.ThrowIfNull(g);
                ArgumentException.ThrowIfNullOrWhiteSpace(g.ItemId);
                if (g.Amount < 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(table), $"Guaranteed loot '{g.ItemId}' amount cannot be negative.");
                }

                if (g.Amount > 0)
                {
                    var key = g.ItemId.Trim();
                    totals[key] = checked(totals.GetValueOrDefault(key) + g.Amount);
                }
            }
        }

        long totalWeight = 0;
        var entries = table.Entries ?? [];
        foreach (var entry in entries)
        {
            ArgumentNullException.ThrowIfNull(entry);
            ArgumentException.ThrowIfNullOrWhiteSpace(entry.ItemId);
            if (entry.Weight < 0 || entry.MinQuantity < 0 || entry.MaxQuantity < entry.MinQuantity)
            {
                throw new ArgumentException($"Invalid loot entry '{entry.ItemId}' in table '{table.TableId}'.", nameof(table));
            }

            totalWeight = checked(totalWeight + entry.Weight);
        }

        if (totalWeight > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(table), "Total loot table weight exceeds int.MaxValue.");
        }

        if (table.RollCount > 0 && totalWeight > 0)
        {
            var weightSum = (int)totalWeight;
            for (var r = 0; r < table.RollCount; r++)
            {
                var roll = random.Next(0, weightSum);
                var acc = 0;
                foreach (var entry in entries)
                {
                    if (entry.Weight == 0)
                    {
                        continue;
                    }

                    acc += entry.Weight;
                    if (roll < acc)
                    {
                        var qty = entry.MinQuantity == entry.MaxQuantity
                            ? entry.MinQuantity
                            : random.Next(entry.MinQuantity, entry.MaxQuantity + 1);
                        if (qty > 0)
                        {
                            var key = entry.ItemId.Trim();
                            totals[key] = checked(totals.GetValueOrDefault(key) + qty);
                        }
                        break;
                    }
                }
            }
        }

        return totals
            .OrderBy(static p => p.Key, StringComparer.Ordinal)
            .Select(static p => new ItemDelta(p.Key, p.Value))
            .ToArray();
    }

    public EconomySnapshot ToSnapshot() =>
        new(
            new SortedDictionary<string, long>(_currencies, StringComparer.Ordinal),
            new SortedDictionary<string, int>(_items, StringComparer.Ordinal));

    public void Restore(EconomySnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var stagedCurrencies = new Dictionary<string, long>(StringComparer.Ordinal);
        if (snapshot.Currencies is not null)
        {
            foreach (var (k, v) in snapshot.Currencies)
            {
                if (string.IsNullOrWhiteSpace(k) || v < 0)
                {
                    throw new InvalidDataException($"EconomySnapshot contains invalid currency entry '{k}': {v}.");
                }

                if (v > 0)
                {
                    stagedCurrencies[k.Trim()] = v;
                }
            }
        }

        var stagedItems = new Dictionary<string, int>(StringComparer.Ordinal);
        if (snapshot.Items is not null)
        {
            foreach (var (k, v) in snapshot.Items)
            {
                if (string.IsNullOrWhiteSpace(k) || v < 0)
                {
                    throw new InvalidDataException($"EconomySnapshot contains invalid item entry '{k}': {v}.");
                }

                if (v > 0)
                {
                    var key = k.Trim();
                    if (_itemSpecs.TryGetValue(key, out var spec) && v > spec.MaxStack)
                    {
                        throw new InvalidDataException($"EconomySnapshot item '{key}' count {v} exceeds MaxStack {spec.MaxStack}.");
                    }

                    stagedItems[key] = v;
                }
            }
        }

        if (_maxDistinctItems.HasValue && stagedItems.Count > _maxDistinctItems.Value)
        {
            throw new InvalidDataException($"EconomySnapshot item slot count {stagedItems.Count} exceeds capacity {_maxDistinctItems.Value}.");
        }

        _currencies.Clear();
        foreach (var (k, v) in stagedCurrencies) _currencies[k] = v;
        _items.Clear();
        foreach (var (k, v) in stagedItems) _items[k] = v;
    }

    private void EnsureWithinItemLimits(string key, int amount)
    {
        if (_itemSpecs.TryGetValue(key, out var spec) && amount > spec.MaxStack)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), $"Item '{key}' count {amount} exceeds MaxStack {spec.MaxStack}.");
        }

        if (_maxDistinctItems.HasValue && !_items.ContainsKey(key) && _items.Count >= _maxDistinctItems.Value)
        {
            throw new InvalidOperationException($"Inventory capacity {_maxDistinctItems.Value} exceeded.");
        }
    }
}

public sealed class EconomyCapability : IGameCapability
{
    public EconomyCapability(
        IEnumerable<ItemSpec>? itemSpecs = null,
        IReadOnlyDictionary<string, long>? initialCurrencies = null,
        IReadOnlyDictionary<string, int>? initialItems = null,
        int? maxDistinctItems = null)
    {
        System = new EconomySystem(itemSpecs, initialCurrencies, initialItems, maxDistinctItems);
    }

    public string Id => EconomySystem.DefaultCapabilityId;
    public int SchemaVersion => 1;
    public EconomySystem System { get; }

    public void Setup(ModularRuntimeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        System.BindContext(context);
        context.RegisterService(System);
        context.RegisterService(this);
    }

    public void Teardown(ModularRuntimeContext context)
    {
        System.BindContext(null);
    }

    public bool TrySave(out ModularSectionPayload? payload)
    {
        payload = ModularSectionPayload.FromValue(
            SchemaVersion,
            System.ToSnapshot(),
            EconomyJsonContext.PortableDefault.EconomySnapshot);
        return true;
    }

    public void Restore(ModularSectionPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var snapshot = payload.Deserialize(EconomyJsonContext.PortableDefault.EconomySnapshot);
        System.Restore(snapshot);
    }
}
