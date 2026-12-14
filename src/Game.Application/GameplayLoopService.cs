using Game.Core.Definitions;

namespace Game.Application;

public enum GameplayLoopPhase
{
    Preparation,
    LifeOrigin,
    WorldExploration,
    StoryPresentation,
    BattleEncounter,
    Settlement,
    Blocked,
}

public static class GameplayLoopSurfaceIds
{
    public const string LifeOrigin = "life_origin";
    public const string World = "world";
    public const string Story = "story";
    public const string Battle = "battle";
    public const string Settlement = "settlement";
}

public static class GameplayLoopActionKinds
{
    public const string EnterLocation = "enter_location";
    public const string WorldInteraction = "world_interaction";
    public const string MudAction = "mud_action";
    public const string Flow = "flow";
}

public static class GameplayLoopDispatchKinds
{
    public const string EnterWorldLocation = "enter_world_location";
    public const string InteractWorldLocation = "interact_world_location";
    public const string MudAction = "mud_action";
    public const string Flow = "flow";
}

public sealed record GameplayLoopSurfaceStatus(
    string Id,
    string Name,
    bool Enabled,
    int DefinitionCount,
    string Message);

public sealed record GameplayLoopCapabilityReport(
    bool HasLifeOrigin,
    bool HasWorldExploration,
    bool HasStoryPresentation,
    bool HasBattleEncounter,
    bool HasBattleResultWriteback,
    bool HasUnifiedActionDispatch)
{
    public bool IsIntegrated =>
        HasLifeOrigin &&
        HasWorldExploration &&
        HasStoryPresentation &&
        HasBattleEncounter &&
        HasBattleResultWriteback &&
        HasUnifiedActionDispatch;
}

public sealed record GameplayLoopActionView(
    string Id,
    string Surface,
    string Kind,
    string Name,
    string Description,
    string DispatchKind,
    string DispatchTargetId,
    bool IsAvailable,
    string? BlockedReason,
    string? CommandLine,
    GameFlowRequest? FlowRequest,
    int ConsumedTimeSlots);

public sealed record GameplayLoopSnapshot(
    GameplayLoopPhase CurrentPhase,
    string WorldviewId,
    int Round,
    string Difficulty,
    string CurrentMapId,
    string CurrentMudRoomId,
    string? LastStoryId,
    int PendingStoryTimeKeyCount,
    GameplayLoopCapabilityReport Capabilities,
    IReadOnlyList<GameplayLoopSurfaceStatus> Surfaces,
    IReadOnlyList<GameplayLoopActionView> Actions);

public sealed record GameplayLoopStepResult(
    bool Success,
    GameplayLoopPhase NextPhase,
    string Message,
    int ConsumedTimeSlots,
    GameActionOutcome? ActionOutcome,
    MudCommandOutcome? MudOutcome,
    GameFlowRequest? FlowRequest,
    GameActionResult? ActionResult,
    MudCommandResult? MudResult);

public sealed class GameplayLoopService
{
    private readonly GameSession _session;

    public GameplayLoopService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    public GameplayLoopSnapshot GetSnapshot()
    {
        var worldProjection = _session.WorldLocationProjectionService.BuildProjection();
        var currentRoomView = _session.MudCommandService.GetCurrentRoomView();
        var storyEntryPointCount = CountStoryEntryPoints();
        var battleProjectionCoverage = _session.BattleEncounterResultPreviewService.GetCoverage();
        var actionViews = BuildActionViews(worldProjection, currentRoomView);
        var capabilities = new GameplayLoopCapabilityReport(
            HasLifeOrigin: _session.ContentRepository.GetLifeOriginTalents().Count > 0,
            HasWorldExploration: worldProjection.LocationCount > 0 && worldProjection.InteractionCount > 0,
            HasStoryPresentation: storyEntryPointCount > 0,
            HasBattleEncounter: _session.ContentRepository.GetBattleEncounters().Count > 0 &&
                _session.ContentRepository.GetBattles().Count > 0,
            HasBattleResultWriteback: _session.ContentRepository.GetBattleEncounters().Count > 0 &&
                battleProjectionCoverage.ProjectionWithoutWritebackCount == 0 &&
                battleProjectionCoverage.ReferenceIssueCount == 0,
            HasUnifiedActionDispatch: actionViews.Count > 0);

        return new GameplayLoopSnapshot(
            ResolveCurrentPhase(capabilities),
            _session.WorldviewService.ActiveWorldviewId,
            _session.State.Adventure.Round,
            _session.State.Adventure.GetModeId(),
            _session.State.World.Location.CurrentMapId,
            _session.State.World.MudSession.CurrentRoomId,
            _session.State.Story.LastStoryId,
            _session.State.Story.TimeKeys.Count,
            capabilities,
            BuildSurfaceStatuses(worldProjection, storyEntryPointCount, battleProjectionCoverage),
            actionViews);
    }

    public GameplayLoopStepResult ExecuteAction(string actionId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actionId);

        var normalizedActionId = actionId.Trim();
        var action = GetSnapshot().Actions.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, normalizedActionId, StringComparison.Ordinal));
        if (action is null)
        {
            return BuildBlockedResult($"Gameplay action '{normalizedActionId}' is not available.");
        }

        return ExecuteAction(action);
    }

    public GameplayLoopStepResult ExecuteAction(GameplayLoopActionView action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (!action.IsAvailable)
        {
            return BuildBlockedResult(action.BlockedReason ?? $"Gameplay action '{action.Name}' is blocked.");
        }

        return action.DispatchKind switch
        {
            GameplayLoopDispatchKinds.EnterWorldLocation => Dispatch(
                new EnterWorldLocationAction(RequireDispatchTarget(action))),
            GameplayLoopDispatchKinds.InteractWorldLocation => Dispatch(
                new InteractWorldLocationAction(RequireDispatchTarget(action))),
            GameplayLoopDispatchKinds.MudAction => FromMudResult(
                _session.MudCommandService.ExecuteAction(RequireDispatchTarget(action))),
            GameplayLoopDispatchKinds.Flow => Dispatch(
                new RequestFlowAction(ToInteractionFlowDefinition(action.FlowRequest))),
            _ => BuildBlockedResult($"Gameplay action '{action.Id}' has unsupported dispatch kind '{action.DispatchKind}'."),
        };
    }

    public GameplayLoopStepResult ExecuteMudCommand(string commandLine)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(commandLine);
        return FromMudResult(_session.MudCommandService.Execute(commandLine));
    }

    public GameplayLoopStepResult Dispatch(GameAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return FromActionResult(_session.GameActionDispatcher.Dispatch(action));
    }

    private IReadOnlyList<GameplayLoopSurfaceStatus> BuildSurfaceStatuses(
        WorldLocationProjectionReport worldProjection,
        int storyEntryPointCount,
        BattleEncounterResultPreviewCoverage battleProjectionCoverage)
    {
        var lifeTalentCount = _session.ContentRepository.GetLifeOriginTalents().Count;
        var encounterCount = _session.ContentRepository.GetBattleEncounters().Count;
        return
        [
            new GameplayLoopSurfaceStatus(
                GameplayLoopSurfaceIds.LifeOrigin,
                "Life origin",
                lifeTalentCount > 0,
                lifeTalentCount,
                $"Life origin talent definitions: {lifeTalentCount}."),
            new GameplayLoopSurfaceStatus(
                GameplayLoopSurfaceIds.World,
                "World exploration",
                worldProjection.LocationCount > 0 && worldProjection.InteractionCount > 0,
                worldProjection.LocationCount,
                $"World projection: locations={worldProjection.LocationCount}, interactions={worldProjection.InteractionCount}."),
            new GameplayLoopSurfaceStatus(
                GameplayLoopSurfaceIds.Story,
                "Story presentation",
                storyEntryPointCount > 0,
                storyEntryPointCount,
                $"Story entry points reachable from config or interaction flows: {storyEntryPointCount}."),
            new GameplayLoopSurfaceStatus(
                GameplayLoopSurfaceIds.Battle,
                "Battle encounter",
                encounterCount > 0,
                encounterCount,
                $"Battle encounters: {encounterCount}; result projection issues={battleProjectionCoverage.IssueCount}."),
            new GameplayLoopSurfaceStatus(
                GameplayLoopSurfaceIds.Settlement,
                "Settlement and modal flows",
                _session.ContentRepository.GetShops().Count > 0,
                _session.ContentRepository.GetShops().Count,
                $"Shop definitions: {_session.ContentRepository.GetShops().Count}; chest runtime is application-owned."),
        ];
    }

    private IReadOnlyList<GameplayLoopActionView> BuildActionViews(
        WorldLocationProjectionReport worldProjection,
        MudRoomView? currentRoomView)
    {
        var actions = new List<GameplayLoopActionView>();
        var addedIds = new HashSet<string>(StringComparer.Ordinal);

        if (currentRoomView is not null)
        {
            foreach (var action in currentRoomView.Actions)
            {
                AddAction(actions, addedIds, FromMudAction(action));
            }
        }

        AddCurrentMapActions(actions, addedIds, worldProjection);
        if (actions.Count == 0)
        {
            AddRootLocationActions(actions, addedIds, worldProjection);
        }

        return actions
            .OrderBy(static action => action.Surface, StringComparer.Ordinal)
            .ThenBy(static action => action.Kind, StringComparer.Ordinal)
            .ThenBy(static action => action.Id, StringComparer.Ordinal)
            .ToArray();
    }

    private void AddCurrentMapActions(
        List<GameplayLoopActionView> actions,
        HashSet<string> addedIds,
        WorldLocationProjectionReport worldProjection)
    {
        var currentMapId = _session.State.World.Location.CurrentMapId;
        if (string.IsNullOrWhiteSpace(currentMapId))
        {
            return;
        }

        var parentLocationId = WorldLocationCatalogService.GetMapLocationId(currentMapId);
        foreach (var location in worldProjection.Locations.Where(location =>
                     string.Equals(location.ParentLocationId, parentLocationId, StringComparison.Ordinal)))
        {
            if (location.Interactions.Count == 0)
            {
                AddAction(actions, addedIds, FromWorldLocation(location));
                continue;
            }

            foreach (var interaction in location.Interactions)
            {
                AddAction(actions, addedIds, FromWorldInteraction(interaction));
            }
        }
    }

    private static void AddRootLocationActions(
        List<GameplayLoopActionView> actions,
        HashSet<string> addedIds,
        WorldLocationProjectionReport worldProjection)
    {
        foreach (var location in worldProjection.Locations.Where(static location =>
                     string.IsNullOrWhiteSpace(location.ParentLocationId)))
        {
            AddAction(actions, addedIds, FromWorldLocation(location));
        }
    }

    private static void AddAction(
        List<GameplayLoopActionView> actions,
        HashSet<string> addedIds,
        GameplayLoopActionView action)
    {
        if (addedIds.Add(action.Id))
        {
            actions.Add(action);
        }
    }

    private static GameplayLoopActionView FromMudAction(MudActionView action)
    {
        var worldInteractionId = string.IsNullOrWhiteSpace(action.WorldInteractionId)
            ? null
            : action.WorldInteractionId;
        return new GameplayLoopActionView(
            $"mud:{action.Id}",
            GameplayLoopSurfaceIds.World,
            GameplayLoopActionKinds.MudAction,
            action.Name,
            action.Description,
            worldInteractionId is null
                ? GameplayLoopDispatchKinds.MudAction
                : GameplayLoopDispatchKinds.InteractWorldLocation,
            worldInteractionId ?? action.Id,
            action.IsAvailable,
            action.BlockedReason,
            action.CommandLine,
            string.IsNullOrWhiteSpace(action.FlowType)
                ? null
                : GameFlowRequest.FromInteraction(action.FlowType, action.FlowTargetId, action.Description),
            action.ConsumedTimeSlots);
    }

    private static GameplayLoopActionView FromWorldLocation(WorldLocationView location) =>
        new(
            $"world-location:{location.Id}",
            GameplayLoopSurfaceIds.World,
            GameplayLoopActionKinds.EnterLocation,
            location.Name,
            location.Description,
            GameplayLoopDispatchKinds.EnterWorldLocation,
            location.Id,
            IsAvailable: true,
            BlockedReason: null,
            CommandLine: null,
            FlowRequest: null,
            ConsumedTimeSlots: 0);

    private static GameplayLoopActionView FromWorldInteraction(WorldInteractionProjectionView interaction) =>
        new(
            $"world-interaction:{interaction.Id}",
            ResolveSurfaceForInteraction(interaction),
            GameplayLoopActionKinds.WorldInteraction,
            interaction.Name,
            interaction.Description,
            GameplayLoopDispatchKinds.InteractWorldLocation,
            interaction.Id,
            IsAvailable: true,
            BlockedReason: null,
            interaction.Command is null
                ? null
                : string.IsNullOrWhiteSpace(interaction.SourceId)
                    ? interaction.Command
                    : $"{interaction.Command} {interaction.SourceId.Split('/').Last()}",
            string.IsNullOrWhiteSpace(interaction.FlowType)
                ? null
                : GameFlowRequest.FromInteraction(
                    interaction.FlowType,
                    interaction.FlowTargetId,
                    interaction.Description),
            interaction.ConsumedTimeSlots);

    private int CountStoryEntryPoints()
    {
        var storyIds = new HashSet<string>(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(_session.Config.InitialStorySegmentId) &&
            _session.ContentRepository.TryGetStorySegment(_session.Config.InitialStorySegmentId, out _))
        {
            storyIds.Add(_session.Config.InitialStorySegmentId);
        }

        foreach (var map in _session.ContentRepository.GetMaps())
        {
            foreach (var mapEvent in map.Locations.SelectMany(static location => location.Events))
            {
                AddStoryFlowTarget(storyIds, mapEvent.Type, mapEvent.TargetId);
            }
        }

        foreach (var room in _session.ContentRepository.GetMudRooms())
        {
            foreach (var interactable in room.Interactables)
            {
                if (interactable.Flow is not null)
                {
                    AddStoryFlowTarget(storyIds, interactable.Flow.Type, interactable.Flow.TargetId);
                }
            }
        }

        foreach (var encounter in _session.ContentRepository.GetBattleEncounters())
        {
            foreach (var projection in encounter.ResultProjections)
            {
                if (projection.Flow is not null)
                {
                    AddStoryFlowTarget(storyIds, projection.Flow.Type, projection.Flow.TargetId);
                }
            }
        }

        return storyIds.Count;
    }

    private void AddStoryFlowTarget(HashSet<string> storyIds, string flowType, string targetId)
    {
        if (InteractionFlowTypes.ResolveKind(flowType) != InteractionFlowKind.Story ||
            string.IsNullOrWhiteSpace(targetId))
        {
            return;
        }

        var storyId = targetId.Trim();
        if (_session.ContentRepository.TryGetStorySegment(storyId, out _))
        {
            storyIds.Add(storyId);
        }
    }

    private GameplayLoopPhase ResolveCurrentPhase(GameplayLoopCapabilityReport capabilities)
    {
        if (!string.IsNullOrWhiteSpace(_session.State.World.MudSession.CurrentRoomId) ||
            !string.IsNullOrWhiteSpace(_session.State.World.Location.CurrentMapId))
        {
            return GameplayLoopPhase.WorldExploration;
        }

        return capabilities.HasLifeOrigin && _session.State.LifeOrigin.SelectedTalentIdsByCharacter.Count == 0
            ? GameplayLoopPhase.LifeOrigin
            : GameplayLoopPhase.Preparation;
    }

    private static GameplayLoopStepResult FromMudResult(MudCommandResult result)
    {
        if (result.ActionResult is not null)
        {
            return FromActionResult(result.ActionResult) with
            {
                MudOutcome = result.Outcome,
                MudResult = result,
                Message = result.Message,
            };
        }

        return new GameplayLoopStepResult(
            result.Success,
            result.Success ? GameplayLoopPhase.WorldExploration : GameplayLoopPhase.Blocked,
            result.Message,
            ConsumedTimeSlots: 0,
            ActionOutcome: null,
            result.Outcome,
            FlowRequest: null,
            ActionResult: null,
            MudResult: result);
    }

    private static GameplayLoopStepResult FromActionResult(GameActionResult result) =>
        new(
            result.Success,
            ResolveNextPhase(result),
            result.Message ?? result.Outcome.ToString(),
            result.ConsumedTimeSlots,
            result.Outcome,
            MudOutcome: null,
            result.FlowRequest,
            result,
            MudResult: null);

    private static GameplayLoopPhase ResolveNextPhase(GameActionResult result)
    {
        if (!result.Success)
        {
            return GameplayLoopPhase.Blocked;
        }

        return result.FlowRequest?.Kind switch
        {
            InteractionFlowKind.Story => GameplayLoopPhase.StoryPresentation,
            InteractionFlowKind.Battle => GameplayLoopPhase.BattleEncounter,
            InteractionFlowKind.Shop or InteractionFlowKind.Chest => GameplayLoopPhase.Settlement,
            InteractionFlowKind.Map => GameplayLoopPhase.WorldExploration,
            _ => result.Outcome switch
            {
                GameActionOutcome.StoryRequested => GameplayLoopPhase.StoryPresentation,
                GameActionOutcome.BattleRequested => GameplayLoopPhase.BattleEncounter,
                GameActionOutcome.ShopRequested or GameActionOutcome.ChestRequested => GameplayLoopPhase.Settlement,
                GameActionOutcome.MapChanged or GameActionOutcome.Completed => GameplayLoopPhase.WorldExploration,
                _ => GameplayLoopPhase.Preparation,
            },
        };
    }

    private static GameplayLoopStepResult BuildBlockedResult(string message) =>
        new(
            Success: false,
            GameplayLoopPhase.Blocked,
            message,
            ConsumedTimeSlots: 0,
            ActionOutcome: GameActionOutcome.Blocked,
            MudOutcome: null,
            FlowRequest: null,
            ActionResult: new GameActionResult
            {
                Outcome = GameActionOutcome.Blocked,
                Message = message,
            },
            MudResult: null);

    private static string RequireDispatchTarget(GameplayLoopActionView action) =>
        string.IsNullOrWhiteSpace(action.DispatchTargetId)
            ? throw new InvalidOperationException($"Gameplay action '{action.Id}' is missing dispatch target.")
            : action.DispatchTargetId;

    private static InteractionFlowDefinition ToInteractionFlowDefinition(GameFlowRequest? flowRequest)
    {
        if (flowRequest is null)
        {
            throw new InvalidOperationException("Gameplay flow action is missing flow request.");
        }

        return new InteractionFlowDefinition
        {
            Type = flowRequest.Type,
            TargetId = flowRequest.TargetId,
            Message = flowRequest.Message,
        };
    }

    private static string ResolveSurfaceForInteraction(WorldInteractionProjectionView interaction) =>
        string.Equals(interaction.Kind, WorldInteractionProjectionKinds.Battle, StringComparison.Ordinal) ||
        string.Equals(interaction.FlowType, InteractionFlowTypes.Battle, StringComparison.OrdinalIgnoreCase)
            ? GameplayLoopSurfaceIds.Battle
            : string.Equals(interaction.FlowType, InteractionFlowTypes.Story, StringComparison.OrdinalIgnoreCase)
                ? GameplayLoopSurfaceIds.Story
                : string.Equals(interaction.FlowType, InteractionFlowTypes.Shop, StringComparison.OrdinalIgnoreCase) ||
                  string.Equals(interaction.FlowType, InteractionFlowTypes.Chest, StringComparison.OrdinalIgnoreCase)
                    ? GameplayLoopSurfaceIds.Settlement
                    : GameplayLoopSurfaceIds.World;
}
