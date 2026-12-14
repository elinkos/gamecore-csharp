using Game.Core.Story;

namespace Game.Application;

internal static class ApplicationPredicateLibrary
{
    public static GamePredicateBinder CreateBinder(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        var binder = new GamePredicateBinder();
        new StoryStatePredicates(session).RegisterPredicates(binder);
        new InventoryCurrencyPredicates(session).RegisterPredicates(binder);
        new WorldTimePredicates(session.WorldContext).RegisterPredicates(binder);
        new PartyCharacterPredicates(session).RegisterPredicates(binder);
        new AdventurePredicates(session).RegisterPredicates(binder);
        new RomancePredicates(session).RegisterPredicates(binder);
        return binder;
    }

    public static IEnumerable<object> Create(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        yield return new StoryStatePredicates(session);
        yield return new InventoryCurrencyPredicates(session);
        yield return new WorldTimePredicates(session.WorldContext);
        yield return new PartyCharacterPredicates(session);
        yield return new AdventurePredicates(session);
        yield return new RomancePredicates(session);
    }
}
