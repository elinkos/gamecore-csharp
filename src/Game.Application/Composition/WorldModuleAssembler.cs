using Game.Foundation.Abstractions;

namespace Game.Application.Composition;

public sealed record WorldModule(
    WorldTriggerService Triggers,
    MapService Maps,
    MudCommandService Mud,
    WorldLocationCatalogService Locations,
    EventEngineService Events,
    GameActionContext ActionContext,
    GameActionDispatcher Actions,
    WorldLocationProjectionService Projection,
    WorldInteractionContentDiagnosticService Diagnostics,
    GameplayLoopService GameplayLoop);

public static class WorldModuleAssembler
{
    public static WorldModule Create(
        GameSession session,
        WorldModuleContext worldContext,
        IContentRepository content,
        BattleEncounterService battleEncounters,
        Func<QuestService> quests,
        Func<OnlineQuestService> onlineQuests)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(worldContext);
        ArgumentNullException.ThrowIfNull(content);

        var triggers = new WorldTriggerService(worldContext, new MapConditionEvaluator(session), session.RandomService);
        var maps = new MapService(session, session.RandomService);
        var mud = new MudCommandService(session);
        var locations = new WorldLocationCatalogService(worldContext);
        var events = new EventEngineService(session);
        var actionContext = new GameActionContext(
            content,
            content,
            content,
            battleEncounters,
            maps,
            locations,
            () => mud,
            events,
            quests,
            onlineQuests);
        var actions = new GameActionDispatcher(actionContext);

        return new WorldModule(
            triggers,
            maps,
            mud,
            locations,
            events,
            actionContext,
            actions,
            new WorldLocationProjectionService(locations),
            new WorldInteractionContentDiagnosticService(session),
            new GameplayLoopService(session));
    }
}
