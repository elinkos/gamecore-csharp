using Game.Core.Definitions;
using Game.Foundation.Abstractions;
using Game.Core.Event;
using Game.Core.Quest;
using Game.Application.Composition;

namespace Game.Application;

public abstract record GameAction;

public sealed record EnterMapAction(string MapId) : GameAction;

public sealed record InteractMapLocationAction(string MapId, string LocationId, int? EventIndex = null) : GameAction;

public sealed record EnterWorldLocationAction(string LocationId) : GameAction;

public sealed record InteractWorldLocationAction(string InteractionId) : GameAction;

public sealed record InspectWorldAction(string Target = "") : GameAction;

public sealed record TravelWorldAction(string Direction) : GameAction;

public sealed record ExploreWorldAction : GameAction;

public sealed record InteractWorldAction(string Command, string Target) : GameAction;

public sealed record RequestBattleAction(string EncounterOrBattleId, string? Message = null) : GameAction;

public sealed record RequestFlowAction(InteractionFlowDefinition Flow) : GameAction;

public sealed record GameFlowRequest
{
    public required InteractionFlowKind Kind { get; init; }

    public required string Type { get; init; }

    public string TargetId { get; init; } = "";

    public string? Message { get; init; }

    public static GameFlowRequest FromDefinition(InteractionFlowDefinition flow)
    {
        ArgumentNullException.ThrowIfNull(flow);
        return FromInteraction(flow.Type, flow.TargetId, flow.Message);
    }

    public static GameFlowRequest FromInteraction(string? type, string? targetId, string? message = null)
    {
        var normalizedType = InteractionFlowTypes.Normalize(type);
        return new GameFlowRequest
        {
            Kind = InteractionFlowTypes.ResolveKind(normalizedType),
            Type = normalizedType,
            TargetId = string.IsNullOrWhiteSpace(targetId) ? "" : targetId.Trim(),
            Message = message,
        };
    }
}

public enum GameActionOutcome
{
    Completed,
    MapChanged,
    StoryRequested,
    ShopRequested,
    ChestRequested,
    BattleRequested,
    PlaceholderInteraction,
    Blocked,
    Failed,
}

public sealed record GameActionResult
{
    public required GameActionOutcome Outcome { get; init; }

    public bool Success => Outcome is not GameActionOutcome.Blocked and not GameActionOutcome.Failed;

    public int ConsumedTimeSlots { get; init; }

    public string? TargetId { get; init; }

    public string? Message { get; init; }

    public MapEnterResult? MapEnterResult { get; init; }

    public MapInteractionResult? MapInteractionResult { get; init; }

    public Game.Core.Definitions.BattleDefinition? GeneratedBattle { get; init; }

    public string? BattleId { get; init; }

    public string? BattleEncounterId { get; init; }

    public BattleEncounterRequest? BattleEncounterRequest { get; init; }

    public GameFlowRequest? FlowRequest { get; init; }

    public MudCommandResult? MudResult { get; init; }
}

public interface IGameActionDispatcher
{
    GameActionResult Dispatch(GameAction action);
}

public sealed class GameActionDispatcher : IGameActionDispatcher
{
    private readonly GameActionContext _context;

    public GameActionDispatcher(GameActionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
    }

    public GameActionResult Dispatch(GameAction action)
    {
        ArgumentNullException.ThrowIfNull(action);

        return action switch
        {
            EnterMapAction enterMap => EnterMap(enterMap),
            InteractMapLocationAction interact => InteractWithMapLocation(interact),
            EnterWorldLocationAction enterLocation => EnterWorldLocation(enterLocation),
            InteractWorldLocationAction interactLocation => InteractWithWorldLocation(interactLocation),
            InspectWorldAction inspect => ExecuteMudSemanticAction(inspect),
            TravelWorldAction travel => ExecuteMudSemanticAction(travel),
            ExploreWorldAction explore => ExecuteMudSemanticAction(explore),
            InteractWorldAction interact => ExecuteMudSemanticAction(interact),
            RequestBattleAction battle => RequestBattle(battle),
            RequestFlowAction flow => RequestFlow(flow),
            _ => throw new NotSupportedException($"Unsupported game action '{action.GetType().Name}'."),
        };
    }

    private GameActionResult ExecuteMudSemanticAction(GameAction action)
    {
        var command = action switch
        {
            InspectWorldAction inspect => new MudCommand
            {
                Name = "look",
                Argument = inspect.Target,
                Tokens = string.IsNullOrWhiteSpace(inspect.Target)
                    ? ["look"]
                    : ["look", inspect.Target],
            },
            TravelWorldAction travel => new MudCommand
            {
                Name = "go",
                Argument = travel.Direction,
                Tokens = ["go", travel.Direction],
            },
            ExploreWorldAction => new MudCommand
            {
                Name = "explore",
                Tokens = ["explore"],
            },
            InteractWorldAction interact => new MudCommand
            {
                Name = interact.Command,
                Argument = interact.Target,
                Tokens = [interact.Command, interact.Target],
            },
            _ => throw new NotSupportedException($"Unsupported MUD action '{action.GetType().Name}'."),
        };

        var mudResult = _context.MudCommands().ExecuteSemantic(command);
        var randomEvent = action is TravelWorldAction or ExploreWorldAction && mudResult.Success
            ? _context.Events.TryTriggerResult(EventTrigger.OnTravel)
            : null;
        if (mudResult.Success)
        {
            if (!string.IsNullOrWhiteSpace(mudResult.Room?.Id))
            {
                _context.Quests().AdvanceObjective(nameof(ObjectiveType.Explore), mudResult.Room!.Id);
                _context.OnlineQuests().RecordFact(nameof(ObjectiveType.Explore), mudResult.Room.Id);
            }
        }
        if (randomEvent is not null)
        {
            _context.Quests().AdvanceObjective(nameof(ObjectiveType.TriggerEvent), randomEvent.Definition.Id);
        }
        var flowRequest = randomEvent?.FlowRequest ?? mudResult.ActionResult?.FlowRequest;
        var message = randomEvent is null
            ? mudResult.Message
            : $"{mudResult.Message}\n{randomEvent.Definition.Name}: {randomEvent.Definition.Description}";
        return new GameActionResult
        {
            Outcome = mudResult.ActionResult?.Outcome ?? (mudResult.Success
                ? GameActionOutcome.Completed
                : GameActionOutcome.Blocked),
            TargetId = mudResult.Room?.Id,
            Message = message,
            ConsumedTimeSlots = mudResult.ActionResult?.ConsumedTimeSlots ?? 0,
            MudResult = mudResult,
            FlowRequest = flowRequest,
        };
    }

    private GameActionResult EnterMap(EnterMapAction action)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action.MapId);

        var result = _context.Maps.EnterMap(action.MapId);
        return new GameActionResult
        {
            Outcome = GameActionOutcome.MapChanged,
            TargetId = result.Map.Id,
            ConsumedTimeSlots = result.ConsumedTimeSlots,
            MapEnterResult = result,
            FlowRequest = GameFlowRequest.FromInteraction(InteractionFlowTypes.Map, result.Map.Id),
        };
    }

    private GameActionResult InteractWithMapLocation(InteractMapLocationAction action)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action.MapId);
        ArgumentException.ThrowIfNullOrWhiteSpace(action.LocationId);

        var result = _context.Maps.InteractWithLocation(action.MapId, action.LocationId, action.EventIndex);
        return FromMapInteractionResult(result);
    }

    private GameActionResult EnterWorldLocation(EnterWorldLocationAction action)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action.LocationId);
        if (!_context.WorldLocations.TryGetLocation(action.LocationId, out var location))
        {
            return BuildBlockedLocationResult(action.LocationId, $"World location '{action.LocationId}' does not exist.");
        }

        return location!.EnterAction is null
            ? BuildBlockedLocationResult(location.Id, $"World location '{location.Id}' has no enter action.")
            : ExecuteWorldAction(location.EnterAction, location.Id);
    }

    private GameActionResult InteractWithWorldLocation(InteractWorldLocationAction action)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action.InteractionId);
        if (!_context.WorldLocations.TryGetInteractionLocation(
                action.InteractionId,
                out var location,
                out var interaction))
        {
            return BuildBlockedLocationResult(
                action.InteractionId,
                $"World interaction '{action.InteractionId}' does not exist.");
        }

        return interaction!.Action is null
            ? BuildBlockedLocationResult(action.InteractionId, $"World interaction '{action.InteractionId}' has no action.")
            : ExecuteWorldAction(interaction.Action, interaction.Id, location);
    }

    private GameActionResult ExecuteWorldAction(
        WorldActionDefinition action,
        string resultTargetId,
        WorldLocationDefinition? location = null)
    {
        return action.Kind switch
        {
            WorldActionKinds.EnterMap => EnterMap(new EnterMapAction(action.TargetId)),
            WorldActionKinds.EnterMapLocation => EnterMapLocation(action),
            WorldActionKinds.EnterMudRoom => EnterMudRoom(action),
            WorldActionKinds.EnterWorldZone => EnterWorldZone(action),
            WorldActionKinds.InteractMapLocation => InteractWithMapLocation(action),
            WorldActionKinds.InteractMud => InteractWithMudAction(action),
            WorldActionKinds.RequestFlow => RequestFlow(new RequestFlowAction(new InteractionFlowDefinition
            {
                Type = action.Command ?? "placeholder",
                TargetId = action.TargetId,
                Message = action.Message,
            })),
            WorldActionKinds.RequestBattle => RequestBattle(new RequestBattleAction(action.TargetId, action.Message)),
            _ => BuildBlockedLocationResult(resultTargetId, $"World action '{action.Kind}' is not supported."),
        };
    }

    private GameActionResult RequestBattle(RequestBattleAction action)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action.EncounterOrBattleId);
        if (!_context.BattleEncounters.TryResolve(
                action.EncounterOrBattleId,
                out var request,
                out var failureReason))
        {
            return new GameActionResult
            {
                Outcome = GameActionOutcome.Blocked,
                TargetId = action.EncounterOrBattleId,
                Message = failureReason,
                FlowRequest = GameFlowRequest.FromInteraction(
                    InteractionFlowTypes.Battle,
                    action.EncounterOrBattleId),
            };
        }

        return new GameActionResult
        {
            Outcome = GameActionOutcome.BattleRequested,
            TargetId = request!.BattleId,
            BattleId = request.BattleId,
            BattleEncounterId = request.EncounterId,
            BattleEncounterRequest = request,
            Message = action.Message,
            FlowRequest = GameFlowRequest.FromInteraction(
                InteractionFlowTypes.Battle,
                request.EncounterId,
                action.Message),
            };
    }

    private GameActionResult EnterMapLocation(WorldActionDefinition action)
    {
        return EnterMap(new EnterMapAction(action.TargetId));
    }

    private GameActionResult EnterMudRoom(WorldActionDefinition action)
    {
        var result = _context.MudCommands().EnterRoom(action.TargetId);
        return new GameActionResult
        {
            Outcome = result.Success
                ? GameActionOutcome.Completed
                : result.Outcome == MudCommandOutcome.Failed
                    ? GameActionOutcome.Failed
                    : GameActionOutcome.Blocked,
            TargetId = result.Room?.Id ?? action.TargetId,
            Message = result.Message,
        };
    }

    private GameActionResult EnterWorldZone(WorldActionDefinition action)
    {
        var result = _context.MudCommands().EnterRoom(action.TargetId);
        return new GameActionResult
        {
            Outcome = result.Success
                ? GameActionOutcome.Completed
                : result.Outcome == MudCommandOutcome.Failed
                    ? GameActionOutcome.Failed
                    : GameActionOutcome.Blocked,
            TargetId = result.Room?.Id ?? action.TargetId,
            Message = result.Message,
        };
    }

    private GameActionResult InteractWithMapLocation(WorldActionDefinition action)
    {
        return InteractWithMapLocation(new InteractMapLocationAction(
            action.TargetId,
            action.SecondaryId ?? "",
            action.Index));
    }

    private GameActionResult InteractWithMudAction(WorldActionDefinition action)
    {
        var command = string.IsNullOrWhiteSpace(action.Command) ? "interact" : action.Command;
        var enterResult = _context.MudCommands().EnterRoom(action.TargetId);
        if (!enterResult.Success)
        {
            return new GameActionResult
            {
                Outcome = enterResult.Outcome == MudCommandOutcome.Failed
                    ? GameActionOutcome.Failed
                    : GameActionOutcome.Blocked,
                TargetId = action.TargetId,
                Message = enterResult.Message,
            };
        }

        var result = _context.MudCommands().Execute($"{command} {action.SecondaryId}");
        return result.ActionResult ?? new GameActionResult
        {
            Outcome = result.Success
                ? GameActionOutcome.Completed
                : result.Outcome == MudCommandOutcome.Failed
                    ? GameActionOutcome.Failed
                    : GameActionOutcome.Blocked,
            TargetId = action.SecondaryId,
            Message = result.Message,
        };
    }

    private GameActionResult RequestFlow(RequestFlowAction action)
    {
        ArgumentNullException.ThrowIfNull(action.Flow);

        var flowRequest = GameFlowRequest.FromDefinition(action.Flow);
        if (InteractionFlowTypes.RequiresTarget(flowRequest.Kind) &&
            string.IsNullOrWhiteSpace(flowRequest.TargetId))
        {
            return BuildBlockedFlowResult(flowRequest, $"Flow '{flowRequest.Type}' requires targetId.");
        }

        return flowRequest.Kind switch
        {
            InteractionFlowKind.Map => RequestMapFlow(flowRequest),
            InteractionFlowKind.Story => RequestStoryFlow(flowRequest),
            InteractionFlowKind.Shop => RequestShopFlow(flowRequest),
            InteractionFlowKind.Chest => BuildFlowResult(GameActionOutcome.ChestRequested, flowRequest),
            InteractionFlowKind.Battle => RequestBattleFlow(flowRequest),
            _ => BuildFlowResult(GameActionOutcome.PlaceholderInteraction, flowRequest),
        };
    }

    private GameActionResult RequestMapFlow(GameFlowRequest flowRequest)
    {
        if (!_context.WorldContent.TryGetMap(flowRequest.TargetId, out _))
        {
            return BuildBlockedFlowResult(flowRequest, $"Map '{flowRequest.TargetId}' does not exist.");
        }

        var result = EnterMap(new EnterMapAction(flowRequest.TargetId));
        return result with
        {
            Message = flowRequest.Message,
            FlowRequest = flowRequest,
        };
    }

    private GameActionResult RequestStoryFlow(GameFlowRequest flowRequest)
    {
        if (!_context.StoryContent.TryGetStorySegment(flowRequest.TargetId, out _))
        {
            return BuildBlockedFlowResult(flowRequest, $"Story segment '{flowRequest.TargetId}' does not exist.");
        }

        return BuildFlowResult(GameActionOutcome.StoryRequested, flowRequest);
    }

    private GameActionResult RequestShopFlow(GameFlowRequest flowRequest)
    {
        if (!_context.ShopContent.TryGetShop(flowRequest.TargetId, out _))
        {
            return BuildBlockedFlowResult(flowRequest, $"Shop '{flowRequest.TargetId}' does not exist.");
        }

        return BuildFlowResult(GameActionOutcome.ShopRequested, flowRequest);
    }

    private GameActionResult RequestBattleFlow(GameFlowRequest flowRequest)
    {
        return RequestBattle(new RequestBattleAction(flowRequest.TargetId, flowRequest.Message));
    }

    private static GameActionResult BuildFlowResult(GameActionOutcome outcome, GameFlowRequest flowRequest) =>
        new()
        {
            Outcome = outcome,
            TargetId = flowRequest.TargetId,
            Message = flowRequest.Message,
            FlowRequest = flowRequest,
        };

    private static GameActionResult BuildBlockedFlowResult(GameFlowRequest flowRequest, string message) =>
        new()
        {
            Outcome = GameActionOutcome.Blocked,
            TargetId = flowRequest.TargetId,
            Message = message,
            FlowRequest = flowRequest,
        };

    private static GameActionResult BuildBlockedLocationResult(string targetId, string message) =>
        new()
        {
            Outcome = GameActionOutcome.Blocked,
            TargetId = targetId,
            Message = message,
        };

    private GameActionResult FromMapInteractionResult(MapInteractionResult result)
    {
        if (result.FlowRequest?.Kind == InteractionFlowKind.Battle)
        {
            var battleResult = RequestBattleFlow(result.FlowRequest);
            return battleResult with
            {
                ConsumedTimeSlots = result.ConsumedTimeSlots,
                MapEnterResult = result.EnterResult,
                MapInteractionResult = result,
            };
        }

        return new GameActionResult
        {
            Outcome = MapOutcomeToGameActionOutcome(result.Outcome),
            TargetId = result.TargetId,
            Message = result.Message,
            ConsumedTimeSlots = result.ConsumedTimeSlots,
            MapEnterResult = result.EnterResult,
            MapInteractionResult = result,
            FlowRequest = result.FlowRequest,
        };
    }

    private static GameActionOutcome MapOutcomeToGameActionOutcome(MapService.MapInteractionOutcome outcome) =>
        outcome switch
        {
            MapService.MapInteractionOutcome.MapChanged => GameActionOutcome.MapChanged,
            MapService.MapInteractionOutcome.StoryRequested => GameActionOutcome.StoryRequested,
            MapService.MapInteractionOutcome.ShopRequested => GameActionOutcome.ShopRequested,
            MapService.MapInteractionOutcome.ChestRequested => GameActionOutcome.ChestRequested,
            MapService.MapInteractionOutcome.BattleRequested => GameActionOutcome.BattleRequested,
            MapService.MapInteractionOutcome.PlaceholderInteraction => GameActionOutcome.PlaceholderInteraction,
            MapService.MapInteractionOutcome.Blocked => GameActionOutcome.Blocked,
            _ => GameActionOutcome.Failed,
        };

}
