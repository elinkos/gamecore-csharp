using Game.Foundation.Abstractions;

namespace Game.Application.Composition;

public sealed class GameActionContext
{
    public GameActionContext(
        IWorldContent worldContent,
        IStoryContent storyContent,
        IShopContent shopContent,
        BattleEncounterService battleEncounters,
        MapService maps,
        WorldLocationCatalogService worldLocations,
        Func<MudCommandService> mudCommands,
        EventEngineService events,
        Func<QuestService> quests,
        Func<OnlineQuestService> onlineQuests)
    {
        WorldContent = worldContent ?? throw new ArgumentNullException(nameof(worldContent));
        StoryContent = storyContent ?? throw new ArgumentNullException(nameof(storyContent));
        ShopContent = shopContent ?? throw new ArgumentNullException(nameof(shopContent));
        BattleEncounters = battleEncounters ?? throw new ArgumentNullException(nameof(battleEncounters));
        Maps = maps ?? throw new ArgumentNullException(nameof(maps));
        WorldLocations = worldLocations ?? throw new ArgumentNullException(nameof(worldLocations));
        MudCommands = mudCommands ?? throw new ArgumentNullException(nameof(mudCommands));
        Events = events ?? throw new ArgumentNullException(nameof(events));
        Quests = quests ?? throw new ArgumentNullException(nameof(quests));
        OnlineQuests = onlineQuests ?? throw new ArgumentNullException(nameof(onlineQuests));
    }

    public IWorldContent WorldContent { get; }
    public IStoryContent StoryContent { get; }
    public IShopContent ShopContent { get; }
    public BattleEncounterService BattleEncounters { get; }
    public MapService Maps { get; }
    public WorldLocationCatalogService WorldLocations { get; }
    public Func<MudCommandService> MudCommands { get; }
    public EventEngineService Events { get; }
    public Func<QuestService> Quests { get; }
    public Func<OnlineQuestService> OnlineQuests { get; }
}
