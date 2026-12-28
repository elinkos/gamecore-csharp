using Game.Foundation.Abstractions;
using Game.Core.Model;
using Game.Core.Story;

namespace Game.Application;

internal sealed class InventoryCurrencyPredicates
{
    private readonly GameSession _session;

    public InventoryCurrencyPredicates(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    private GameState State => _session.State;
    private IContentRepository ContentRepository => _session.ContentRepository;

    [GamePredicate("have_item")]
    private bool HaveItem(string itemId, int quantity = 1)
    {
        if (quantity <= 0)
        {
            return false;
        }

        return ContentRepository.TryGetItem(itemId, out var item) &&
            State.Inventory.ContainsStack(item, quantity);
    }

    [GamePredicate("not_have_item")]
    private bool NotHaveItem(string itemId, int quantity = 1) => !HaveItem(itemId, quantity);

    [GamePredicate("have_money", "silver_at_least")]
    private bool HaveSilverAtLeast(int amount) => State.Currency.Silver >= amount;

    [GamePredicate("gold_at_least")]
    private bool HaveGoldAtLeast(int amount) => State.Currency.Gold >= amount;

    [GamePredicate("have_yuanbao")]
    private bool HaveYuanbao(int amount) => State.Currency.Gold >= amount;

    internal void RegisterPredicates(GamePredicateBinder binder)
    {
        var owner = typeof(InventoryCurrencyPredicates).FullName!;
        binder
            .RegisterStringOptionalInt32Predicate(["have_item"], owner, nameof(HaveItem), "itemId", "quantity", 1, HaveItem)
            .RegisterStringOptionalInt32Predicate(["not_have_item"], owner, nameof(NotHaveItem), "itemId", "quantity", 1, NotHaveItem)
            .RegisterInt32Predicate(["have_money", "silver_at_least"], owner, nameof(HaveSilverAtLeast), "amount", HaveSilverAtLeast)
            .RegisterInt32Predicate(["gold_at_least"], owner, nameof(HaveGoldAtLeast), "amount", HaveGoldAtLeast)
            .RegisterInt32Predicate(["have_yuanbao"], owner, nameof(HaveYuanbao), "amount", HaveYuanbao);
    }
}
