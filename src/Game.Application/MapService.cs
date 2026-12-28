	using Game.Foundation.Abstractions;
	using Game.Core;
	using Game.Core.Definitions;
	using Game.Foundation.Engine;
	using Game.Core.Model;

namespace Game.Application;

public sealed class MapService
{
    private readonly GameSession _session;
    private readonly IRandomService _random;
    private readonly MapConditionEvaluator _conditionEvaluator;
    private readonly InteractionLifecycleService _interactionLifecycle;

    public MapService(GameSession session, IRandomService? random = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
        _random = random ?? SystemRandomService.Instance;
        _conditionEvaluator = new MapConditionEvaluator(session);
        _interactionLifecycle = new InteractionLifecycleService(session);
    }

    private GameState State => _session.State;
    private IContentRepository ContentRepository => _session.ContentRepository;

    public enum MapInteractionOutcome
    {
        MapChanged,
        StoryRequested,
        ShopRequested,
        ChestRequested,
        BattleRequested,
        PlaceholderInteraction,
        Blocked,
    }

    public MapEnterResult EnterMap(string mapId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mapId);

        var map = ContentRepository.GetMap(mapId);
        State.World.Location.ChangeMap(map.Id);
        _session.Events.Publish(new MapChangedEvent(map.Id));

        MapPosition? currentPosition = null;
        if (map.Kind == MapKind.Large)
        {
            currentPosition = State.World.Location.TryGetLargeMapPosition(map.Id, out var rememberedPosition)
                ? rememberedPosition
                : MapPosition.Zero;
            State.World.Location.SetLargeMapPosition(map.Id, currentPosition.Value);
        }

        return new MapEnterResult
        {
            Map = map,
            HeroPosition = currentPosition,
            ConsumedTimeSlots = 0,
            PendingInteraction = _session.WorldTriggerService.ResolvePendingTrigger(),
            Locations = BuildLocations(map),
        };
    }

    public MapInteractionResult InteractWithLocation(string mapId, string locationId, int? eventIndex = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mapId);
        ArgumentException.ThrowIfNullOrWhiteSpace(locationId);

        if (!ContentRepository.TryGetMap(mapId, out var map))
        {
            return BuildBlockedResult($"Map '{mapId}' does not exist.");
        }

        if (eventIndex is not null)
        {
            var location = BuildLocation(map, locationId, eventIndex.Value);
            return location is null
                ? BuildBlockedResult($"Map location '{locationId}' is not available.")
                : InteractWithLocation(location.Value);
        }

        foreach (var location in BuildLocations(map))
        {
            if (string.Equals(location.Location.Id, locationId, StringComparison.Ordinal))
            {
                return InteractWithLocation(location);
            }
        }

        return BuildBlockedResult($"Map location '{locationId}' is not available.");
    }

    public MapInteractionResult InteractWithLocation((string MapId, MapLocationDefinition Location, MapEventDefinition? Event, int EventIndex) location)
    {
        if (location.Event is null)
        {
            return BuildBlockedResult();
        }

        var availability = EvaluateMapEventAvailability(
            location.MapId,
            location.Location,
            location.Event,
            location.EventIndex);
        if (!availability.IsVisible || !availability.IsAvailable)
        {
            return BuildBlockedResult(availability.BlockedReason ?? $"Map location '{location.Location.Id}' is not available.");
        }

        var consumedTimeSlots = MoveHeroIfNeeded(location) + 1;
        State.Clock.AdvanceTimeSlots(1);
        _session.Events.Publish(new ClockChangedEvent());

        MarkEventCompletedIfNeeded(
            location.Event,
            location.EventIndex,
            BuildLocationEventKey(location.MapId, location.Location.Id, location.EventIndex));

        var result = ResolveMapEvent(location.Event, consumedTimeSlots);
        RecordMapEventExecution(location.MapId, location.Location, location.Event, location.EventIndex);
        return result;
    }

    private IReadOnlyList<(string MapId, MapLocationDefinition Location, MapEventDefinition? Event, int EventIndex)> BuildLocations(MapDefinition map)
    {
        var locations = new List<(string MapId, MapLocationDefinition Location, MapEventDefinition? Event, int EventIndex)>(map.Locations.Count);
        foreach (var location in map.Locations)
        {
            var mapEvent = FindTriggerEvent(map.Id, location);
            if (map.Kind == MapKind.Small && mapEvent is null)
            {
                continue;
            }

            locations.Add((map.Id, location, mapEvent?.Event, mapEvent?.Index ?? -1));
        }

        return locations;
    }

    private (string MapId, MapLocationDefinition Location, MapEventDefinition? Event, int EventIndex)? BuildLocation(
        MapDefinition map,
        string locationId,
        int eventIndex)
    {
        var location = map.Locations.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, locationId, StringComparison.Ordinal));
        if (location is null)
        {
            return null;
        }

        if (eventIndex < 0 || eventIndex >= location.Events.Count)
        {
            return map.Kind == MapKind.Small
                ? null
                : (map.Id, location, null, -1);
        }

        var mapEvent = location.Events[eventIndex];
        var availability = EvaluateMapEventAvailability(map.Id, location, mapEvent, eventIndex);
        if (!availability.IsVisible)
        {
            return map.Kind == MapKind.Small
                ? null
                : (map.Id, location, null, -1);
        }

        return (map.Id, location, mapEvent, eventIndex);
    }

    private (MapEventDefinition Event, int Index)? FindTriggerEvent(string mapId, MapLocationDefinition location)
    {
        for (var index = 0; index < location.Events.Count; index++)
        {
            var mapEvent = location.Events[index];
            var availability = EvaluateMapEventAvailability(mapId, location, mapEvent, index);
            if (!availability.IsVisible)
            {
                continue;
            }

            if (!availability.IsAvailable)
            {
                return (mapEvent, index);
            }

            if (Probability.RollPercentage(_random, mapEvent.Probability))
            {
                return (mapEvent, index);
            }
        }

        return null;
    }

    private MapEventAvailability EvaluateMapEventAvailability(
        string mapId,
        MapLocationDefinition location,
        MapEventDefinition mapEvent,
        int eventIndex)
    {
        if (mapEvent.RepeatMode == RepeatMode.Once &&
            State.World.MapEventProgress.IsCompleted(BuildLocationEventKey(mapId, location.Id, eventIndex)))
        {
            return MapEventAvailability.Hidden($"Map event '{mapId}|{location.Id}|{eventIndex}' is completed.");
        }

        if (!_conditionEvaluator.AreSatisfied(mapEvent.Conditions))
        {
            return MapEventAvailability.Hidden($"Map event '{mapId}|{location.Id}|{eventIndex}' conditions are not satisfied.");
        }

        var lifecycleEvaluation = EvaluateMapEventLifecycle(mapId, location, mapEvent, eventIndex);
        if (!lifecycleEvaluation.IsVisible)
        {
            return MapEventAvailability.Hidden(lifecycleEvaluation.BlockedReason);
        }

        return lifecycleEvaluation.IsAvailable
            ? MapEventAvailability.Available
            : MapEventAvailability.Blocked(lifecycleEvaluation.BlockedReason);
    }

    private int MoveHeroIfNeeded((string MapId, MapLocationDefinition Location, MapEventDefinition? Event, int EventIndex) location)
    {
        if (location.Location.Position is not { } targetPosition ||
            ContentRepository.GetMap(location.MapId).Kind != MapKind.Large)
        {
            return 0;
        }

        var currentPosition = State.World.Location.TryGetLargeMapPosition(location.MapId, out var position)
            ? position
            : MapPosition.Zero;
        var consumedTimeSlots = (int)(currentPosition.DistanceTo(targetPosition) / 10d);
        if (consumedTimeSlots > 0)
        {
            State.Clock.AdvanceTimeSlots(consumedTimeSlots);
        }

        State.World.Location.SetLargeMapPosition(location.MapId, targetPosition);
        return consumedTimeSlots;
    }

    private MapInteractionResult ChangeMapFromEvent(GameFlowRequest flowRequest, int consumedTimeSlots)
    {
        var targetMapId = flowRequest.TargetId;
        var enterResult = EnterMap(targetMapId);
        return new MapInteractionResult
        {
            Outcome = MapInteractionOutcome.MapChanged,
            TargetId = targetMapId,
            ConsumedTimeSlots = consumedTimeSlots + enterResult.ConsumedTimeSlots,
            EnterResult = enterResult,
            FlowRequest = flowRequest,
        };
    }

    private MapInteractionResult ResolveMapEvent(MapEventDefinition mapEvent, int consumedTimeSlots)
    {
        var flowRequest = GameFlowRequest.FromInteraction(mapEvent.Type, mapEvent.TargetId, mapEvent.Description);
        return flowRequest.Kind switch
        {
            InteractionFlowKind.Map => ChangeMapFromEvent(flowRequest, consumedTimeSlots),
            InteractionFlowKind.Story => BuildInteractionResult(MapInteractionOutcome.StoryRequested, flowRequest, consumedTimeSlots),
            InteractionFlowKind.Shop => BuildInteractionResult(MapInteractionOutcome.ShopRequested, flowRequest, consumedTimeSlots),
            InteractionFlowKind.Chest => BuildInteractionResult(MapInteractionOutcome.ChestRequested, flowRequest, consumedTimeSlots),
            InteractionFlowKind.Battle => BuildInteractionResult(MapInteractionOutcome.BattleRequested, flowRequest, consumedTimeSlots),
            _ => BuildInteractionResult(MapInteractionOutcome.PlaceholderInteraction, flowRequest, consumedTimeSlots),
        };
    }

    private void MarkEventCompletedIfNeeded(MapEventDefinition mapEvent, int eventIndex, string eventKey)
    {
        if (mapEvent.RepeatMode != RepeatMode.Once || eventIndex < 0)
        {
            return;
        }

        State.World.MapEventProgress.MarkCompleted(eventKey);
    }

    private static MapInteractionResult BuildInteractionResult(
        MapInteractionOutcome outcome,
        GameFlowRequest flowRequest,
        int consumedTimeSlots)
    {
        return new MapInteractionResult
        {
            Outcome = outcome,
            Message = flowRequest.Message,
            TargetId = flowRequest.TargetId,
            ConsumedTimeSlots = consumedTimeSlots,
            FlowRequest = flowRequest,
        };
    }

    private static MapInteractionResult BuildBlockedResult(string? message = null) =>
        new()
        {
            Outcome = MapInteractionOutcome.Blocked,
            Message = message,
        };

    private static string BuildLocationEventKey(string mapId, string locationId, int eventIndex) =>
        $"{mapId}|{locationId}|{eventIndex}";

    private InteractionLifecycleEvaluation EvaluateMapEventLifecycle(
        string mapId,
        MapLocationDefinition location,
        MapEventDefinition mapEvent,
        int eventIndex) =>
        _interactionLifecycle.Evaluate(
            InteractionLifecycleService.BuildMapEventKey(mapId, location.Id, eventIndex),
            $"{location.Id}:{eventIndex}",
            mapEvent.Execution);

    private void RecordMapEventExecution(
        string mapId,
        MapLocationDefinition location,
        MapEventDefinition mapEvent,
        int eventIndex) =>
        _interactionLifecycle.RecordExecution(
            InteractionLifecycleService.BuildMapEventKey(mapId, location.Id, eventIndex),
            mapEvent.Execution);

    private readonly record struct MapEventAvailability(
        bool IsVisible,
        bool IsAvailable,
        string? BlockedReason)
    {
        public static MapEventAvailability Available { get; } = new(true, true, null);

        public static MapEventAvailability Hidden(string? reason) => new(false, false, reason);

        public static MapEventAvailability Blocked(string? reason) => new(true, false, reason);
    }
}

public sealed record MapEnterResult
{
    public required MapDefinition Map { get; init; }
    public required int ConsumedTimeSlots { get; init; }
    public MapInteractionResult? PendingInteraction { get; init; }
    public IReadOnlyList<(string MapId, MapLocationDefinition Location, MapEventDefinition? Event, int EventIndex)> Locations { get; init; } = [];
    public MapPosition? HeroPosition { get; init; }
}

public sealed record MapInteractionResult
{
    public required MapService.MapInteractionOutcome Outcome { get; init; }
    public int ConsumedTimeSlots { get; init; }
    public MapEnterResult? EnterResult { get; init; }
    public string? Message { get; init; }
    public string? TargetId { get; init; }
    public GameFlowRequest? FlowRequest { get; init; }
}
