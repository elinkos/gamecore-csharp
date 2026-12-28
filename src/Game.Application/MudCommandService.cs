using Game.Foundation.Abstractions;
using Game.Core.Definitions;
using Game.Core.Event;
using Game.Core.Model;
using Game.Core.Quest;

namespace Game.Application;

public enum MudCommandOutcome
{
    Displayed,
    RoomChanged,
    ActionDispatched,
    Blocked,
    Failed,
}

public sealed record MudCommandResult
{
    public required bool Success { get; init; }
    public required MudCommandOutcome Outcome { get; init; }
    public required string Message { get; init; }
    public MudRoomDefinition? Room { get; init; }
    public GameActionResult? ActionResult { get; init; }
    public IReadOnlyList<string> Lines { get; init; } = [];
}

public static class MudActionKinds
{
    public const string Look = "look";
    public const string Explore = "explore";
    public const string Travel = "travel";
    public const string Interact = "interact";
    public const string Battle = "battle";
}

public sealed record MudRoomView
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public string Description { get; init; } = "";

    public bool IsCurrent { get; init; }

    public IReadOnlyList<MudActionView> Actions { get; init; } = [];
}

public sealed record MudActionView
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public required string Kind { get; init; }

    public string Description { get; init; } = "";

    public required string CommandLine { get; init; }

    public string? TargetId { get; init; }

    public string? FlowType { get; init; }

    public string? FlowTargetId { get; init; }

    public string? WorldInteractionId { get; init; }

    public int ConsumedTimeSlots { get; init; }

    public IReadOnlyList<string> PreviewLines { get; init; } = [];

    public bool IsAvailable { get; init; } = true;

    public string? BlockedReason { get; init; }
}

public sealed class MudCommandService
{
    private static readonly StringComparer CommandComparer = StringComparer.OrdinalIgnoreCase;
    private readonly GameSession _session;
    private readonly MudCommandParser _commandParser = new();
    private readonly InteractionLifecycleService _interactionLifecycle;
    private readonly MudActionRuleService _actionRules;

    private readonly record struct MudActionAvailability(bool IsAvailable, string? BlockedReason)
    {
        public static MudActionAvailability Available { get; } = new(true, null);

        public static MudActionAvailability Blocked(string reason) => new(false, reason);
    }

    public MudCommandService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
        _interactionLifecycle = new InteractionLifecycleService(session);
        _actionRules = new MudActionRuleService(session);
    }

    private GameState State => _session.State;
    private IContentRepository ContentRepository => _session.ContentRepository;

    public IReadOnlyList<MudRoomDefinition> GetRooms()
    {
        var rooms = new Dictionary<string, MudRoomDefinition>(StringComparer.Ordinal);
        foreach (var room in ProjectWorldRooms())
        {
            rooms[room.Id] = room;
        }

        foreach (var room in ContentRepository.GetMudRooms())
        {
            rooms[room.Id] = room;
        }

        return rooms.Values
            .OrderBy(static room => room.Id, StringComparer.Ordinal)
            .ToList();
    }

    public bool TryGetRoom(string roomId, out MudRoomDefinition? room)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roomId);
        if (ContentRepository.TryGetMudRoom(roomId, out room))
        {
            return true;
        }

        return TryProjectWorldRoom(roomId, out room);
    }

    public bool TryGetRoomView(string roomId, out MudRoomView? view)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roomId);
        view = null;
        if (!TryGetRoom(roomId, out var room) || room is null)
        {
            return false;
        }

        view = BuildRoomView(room);
        return true;
    }

    public MudRoomView? GetCurrentRoomView()
    {
        if (string.IsNullOrWhiteSpace(State.World.MudSession.CurrentRoomId))
        {
            return null;
        }

        return TryGetRoomView(State.World.MudSession.CurrentRoomId, out var view)
            ? view
            : null;
    }

    public MudCommandResult EnterRoom(string roomId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roomId);

        if (!TryGetRoom(roomId, out var room))
        {
            return BuildAndAppendResult(
                false,
                MudCommandOutcome.Failed,
                $"Mud room '{roomId}' does not exist.");
        }

        if (room is null)
        {
            throw new InvalidOperationException($"Mud room '{roomId}' resolved to null.");
        }

        if (IsProjectedWorldRoom(room.Id) && !EnterWorldZone(room.Id))
        {
            return BuildAndAppendResult(
                false,
                MudCommandOutcome.Blocked,
                $"Mud room '{room.Id}' is not reachable from the current world zone.");
        }

        State.World.MudSession.SetCurrentRoom(room.Id);
        var lines = BuildRoomLines(room);
        return BuildAndAppendResult(
            true,
            MudCommandOutcome.RoomChanged,
            lines[0],
            room,
            lines: lines);
    }

	/// <summary>
	/// 旧入口兼容：已有当前房间时重新投影当前房间。
	/// </summary>
	public MudCommandResult EnterInitialRoom() => InitializeInitialRoom(reenterExisting: true);

	/// <summary>
	/// 显式会话流程使用的幂等初始化：已有当前房间时不产生输出或状态写入；
	/// 未初始化时进入配置的初始房间。
	/// </summary>
	public MudCommandResult EnsureInitialRoom() => InitializeInitialRoom(reenterExisting: false);

	private MudCommandResult InitializeInitialRoom(bool reenterExisting)
	{
		if (!string.IsNullOrWhiteSpace(State.World.MudSession.CurrentRoomId))
		{
			return reenterExisting
				? EnterRoom(State.World.MudSession.CurrentRoomId)
				: new MudCommandResult
				{
					Success = true,
					Outcome = MudCommandOutcome.Displayed,
					Message = "Text location is already initialized.",
				};
		}

		if (string.IsNullOrWhiteSpace(_session.Config.InitialMudRoomId))
		{
			return BuildAndAppendResult(
				false,
				MudCommandOutcome.Blocked,
				"No initial text location is configured.");
		}

		return EnterRoom(_session.Config.InitialMudRoomId);
	}

    public MudCommandResult ExecuteAction(string actionId)
    {
        if (string.IsNullOrWhiteSpace(actionId))
        {
            return BuildAndAppendResult(false, MudCommandOutcome.Failed, "Choose an action.");
        }

        if (!TryGetCurrentRoom(out var room, out var result))
        {
            return result;
        }

        var normalizedActionId = actionId.Trim();
        var view = BuildRoomView(room);
        var action = view.Actions.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, normalizedActionId, StringComparison.Ordinal));
        if (action is null)
        {
            return BuildAndAppendResult(
                false,
                MudCommandOutcome.Blocked,
                $"Action '{normalizedActionId}' is not available here.",
                room);
        }

        if (!action.IsAvailable)
        {
            return BuildAndAppendResult(
                false,
                MudCommandOutcome.Blocked,
                action.BlockedReason ?? $"Action '{action.Name}' is blocked.",
                room);
        }

        return Execute(action.CommandLine);
    }

    public MudCommandResult Execute(string commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine))
        {
            return BuildAndAppendResult(false, MudCommandOutcome.Failed, "Enter a command.");
        }

        var parsed = _commandParser.Parse(commandLine);
        if (parsed is null)
        {
            return BuildAndAppendResult(false, MudCommandOutcome.Failed, "Enter a command.");
        }

        var command = parsed.Name;
        var argument = parsed.Argument;

        if (IsClearCommand(command))
        {
            State.World.MudSession.ClearOutput();
            return BuildAndAppendResult(true, MudCommandOutcome.Displayed, "Output cleared.");
        }

        GameAction? action = command switch
        {
            "look" => new InspectWorldAction(argument),
            "go" when !string.IsNullOrWhiteSpace(argument) => new TravelWorldAction(argument),
            "explore" => new ExploreWorldAction(),
            _ when parsed.Tokens.Count == 1 && TryGetCurrentRoom(out var currentRoom, out _) &&
                TryFindExit(currentRoom, command, out _) => new TravelWorldAction(command),
            _ when !string.IsNullOrWhiteSpace(argument) => new InteractWorldAction(command, argument),
            _ => null,
        };

        if (action is not null)
        {
            var actionResult = _session.GameActionDispatcher.Dispatch(action);
            return actionResult.MudResult ?? BuildAndAppendResult(
                actionResult.Success,
                actionResult.Success ? MudCommandOutcome.ActionDispatched : MudCommandOutcome.Blocked,
                actionResult.Message ?? "Action completed.");
        }

        if (!TryGetCurrentRoom(out var room, out var result))
        {
            return result;
        }

        if (command == "look")
        {
            return string.IsNullOrWhiteSpace(argument)
                ? Look(room)
                : LookAt(room, argument);
        }

        if (command == "go")
        {
            return string.IsNullOrWhiteSpace(argument)
                ? BuildAndAppendResult(false, MudCommandOutcome.Blocked, "Choose a direction.")
                : Go(room, argument);
        }

        if (command == "explore")
        {
            return Explore(room);
        }

        if (parsed.Tokens.Count == 1 && TryFindExit(room, command, out _))
        {
            return Go(room, command);
        }

        if (string.IsNullOrWhiteSpace(argument))
        {
            return BuildAndAppendResult(false, MudCommandOutcome.Blocked, $"Command '{command}' needs a target.");
        }

        return Interact(room, command, argument);
    }

    public MudCommandResult ExecuteSemantic(MudCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (!TryGetCurrentRoom(out var room, out var result))
        {
            return result;
        }

        return command.Name switch
        {
            "look" => string.IsNullOrWhiteSpace(command.Argument)
                ? Look(room)
                : LookAt(room, command.Argument),
            "go" => string.IsNullOrWhiteSpace(command.Argument)
                ? BuildAndAppendResult(false, MudCommandOutcome.Blocked, "Choose a direction.", room)
                : Go(room, command.Argument),
            "explore" => Explore(room),
            _ when string.IsNullOrWhiteSpace(command.Argument) =>
                BuildAndAppendResult(false, MudCommandOutcome.Blocked, $"Command '{command.Name}' needs a target.", room),
            _ => Interact(room, command.Name, command.Argument),
        };
    }

    private MudRoomView BuildRoomView(MudRoomDefinition room)
    {
        var actions = new List<MudActionView>
        {
            BuildLookAction(room),
            BuildExploreAction(room),
        };

        foreach (var exit in room.Exits)
        {
            actions.Add(BuildExitAction(exit));
        }

        var projectedWorldRoom = IsProjectedWorldRoom(room.Id);
        foreach (var interactable in room.Interactables)
        {
            var interactableAction = BuildInteractableAction(room, interactable, projectedWorldRoom);
            if (interactableAction is not null)
            {
                actions.Add(interactableAction);
            }

            if (projectedWorldRoom && IsProjectedWorldInteractable(interactable))
            {
                actions.Add(BuildProjectedBattleAction(room, interactable));
            }
        }

        return new MudRoomView
        {
            Id = room.Id,
            Name = room.Name,
            Description = room.Description,
            IsCurrent = string.Equals(State.World.MudSession.CurrentRoomId, room.Id, StringComparison.Ordinal),
            Actions = actions,
        };
    }

    private static MudActionView BuildLookAction(MudRoomDefinition room) =>
        new()
        {
            Id = "look",
            Name = "查看此地",
            Kind = MudActionKinds.Look,
            Description = "Review the current location, exits, and nearby objects.",
            CommandLine = "look",
            PreviewLines = [$"Location: {room.Name}"],
        };

    private static MudActionView BuildExploreAction(MudRoomDefinition room) =>
        new()
        {
            Id = "explore",
            Name = "探查周围",
            Kind = MudActionKinds.Explore,
            Description = "Search the current location for world events.",
            CommandLine = "explore",
            PreviewLines = [$"Explore {room.Name}."],
        };

    private MudActionView BuildExitAction(MudExitDefinition exit)
    {
        var targetLabel = string.IsNullOrWhiteSpace(exit.Label) ? exit.TargetRoomId : exit.Label!;
        var action = new MudActionView
        {
            Id = $"go:{exit.Direction}",
            Name = targetLabel,
            Kind = MudActionKinds.Travel,
            Description = $"Travel to {targetLabel}.",
            CommandLine = BuildCommandLine("go", exit.Direction),
            TargetId = exit.TargetRoomId,
            PreviewLines = [$"Destination: {targetLabel}"],
        };

        if (string.IsNullOrWhiteSpace(exit.TargetRoomId))
        {
            return BlockAction(action, "Exit target room id is empty.");
        }

        var ruleEvaluation = _actionRules.EvaluateConditions(exit.Conditions);
        action = action with
        {
            PreviewLines = action.PreviewLines.Concat(ruleEvaluation.PreviewLines).ToList(),
        };
        if (!ruleEvaluation.IsAvailable)
        {
            return BlockAction(action, ruleEvaluation.BlockedReason ?? "This route is blocked.");
        }

        return TryGetRoom(exit.TargetRoomId, out _)
            ? action
            : BlockAction(action, $"Mud room '{exit.TargetRoomId}' does not exist.");
    }

    private MudActionView? BuildInteractableAction(
        MudRoomDefinition room,
        MudInteractableDefinition interactable,
        bool projectedWorldRoom)
    {
        var command = string.IsNullOrWhiteSpace(interactable.Command)
            ? "interact"
            : interactable.Command.Trim();
        var flowRequest = interactable.Flow is null
            ? null
            : GameFlowRequest.FromDefinition(interactable.Flow);
        var action = new MudActionView
        {
            Id = $"interact:{command}:{interactable.Id}",
            Name = interactable.Name,
            Kind = ResolveInteractableActionKind(interactable.Flow),
            Description = interactable.Description ?? "",
            CommandLine = BuildCommandLine(command, interactable.Id),
            TargetId = interactable.Id,
            FlowType = flowRequest?.Type,
            FlowTargetId = flowRequest?.TargetId,
            WorldInteractionId = WorldLocationCatalogService.GetMudInteractableInteractionId(room.Id, interactable.Id),
        };
        var skipLifecycle = projectedWorldRoom && IsProjectedWorldInteractable(interactable);
        var lifecycleEvaluation = skipLifecycle
            ? new InteractionLifecycleEvaluation()
            : EvaluateInteractableLifecycle(room, interactable);
        if (!lifecycleEvaluation.IsVisible)
        {
            return null;
        }

        var ruleEvaluation = _actionRules.Evaluate(interactable);
        action = action with
        {
            ConsumedTimeSlots = ruleEvaluation.ConsumedTimeSlots,
            PreviewLines = MergePreviewLines(
                BuildFlowPreviewLines(flowRequest),
                lifecycleEvaluation.PreviewLines,
                ruleEvaluation.PreviewLines),
        };

        if (projectedWorldRoom && IsProjectedWorldInteractable(interactable))
        {
            return action with
            {
                PreviewLines = MergePreviewLines(action.PreviewLines, [$"Target: {interactable.Name}"]),
            };
        }

        if (interactable.Flow is null && interactable.Effects.Count == 0)
        {
            return BlockAction(action, $"Interactable '{interactable.Id}' has no flow or effects.");
        }

        if (!lifecycleEvaluation.IsAvailable)
        {
            return BlockAction(action, lifecycleEvaluation.BlockedReason!);
        }

        if (!ruleEvaluation.IsAvailable)
        {
            return BlockAction(action, ruleEvaluation.BlockedReason!);
        }

        if (interactable.Flow is null)
        {
            return action;
        }

        var availability = ResolveFlowAvailability(interactable.Flow);
        return availability.IsAvailable
            ? action
            : BlockAction(action, availability.BlockedReason!);
    }

    private MudActionView BuildProjectedBattleAction(
        MudRoomDefinition room,
        MudInteractableDefinition interactable)
    {
        var flowTargetId = ContentRepository.TryGetWorldNpcBattle(interactable.Id, out var binding)
            ? binding.BattleId
            : interactable.Id;
        var action = new MudActionView
        {
            Id = $"fight:{interactable.Id}",
            Name = $"Fight {interactable.Name}",
            Kind = MudActionKinds.Battle,
            Description = $"Start a battle with {interactable.Name}.",
            CommandLine = BuildCommandLine("fight", interactable.Id),
            TargetId = interactable.Id,
            FlowType = InteractionFlowTypes.Battle,
            FlowTargetId = flowTargetId,
            WorldInteractionId = WorldLocationCatalogService.GetWorldNpcBattleInteractionId(room.Id, interactable.Id),
            PreviewLines = [$"Opponent: {interactable.Name}"],
        };

        var availability = ResolveProjectedBattleAvailability(room, interactable);
        return availability.IsAvailable
            ? action
            : BlockAction(action, availability.BlockedReason!);
    }

    private static string ResolveInteractableActionKind(InteractionFlowDefinition? flow)
    {
        if (flow is null)
        {
            return MudActionKinds.Interact;
        }

        return InteractionFlowTypes.ResolveKind(flow.Type) == InteractionFlowKind.Battle
            ? MudActionKinds.Battle
            : MudActionKinds.Interact;
    }

    private MudActionAvailability ResolveFlowAvailability(InteractionFlowDefinition flow)
    {
        var flowRequest = GameFlowRequest.FromDefinition(flow);
        if (InteractionFlowTypes.RequiresTarget(flowRequest.Kind) &&
            string.IsNullOrWhiteSpace(flowRequest.TargetId))
        {
            return MudActionAvailability.Blocked($"Flow '{flowRequest.Type}' requires targetId.");
        }

        return flowRequest.Kind switch
        {
            InteractionFlowKind.Map => ContentRepository.TryGetMap(flowRequest.TargetId, out _)
                ? MudActionAvailability.Available
                : MudActionAvailability.Blocked($"Map '{flowRequest.TargetId}' does not exist."),
            InteractionFlowKind.Story => ContentRepository.TryGetStorySegment(flowRequest.TargetId, out _)
                ? MudActionAvailability.Available
                : MudActionAvailability.Blocked($"Story segment '{flowRequest.TargetId}' does not exist."),
            InteractionFlowKind.Shop => ContentRepository.TryGetShop(flowRequest.TargetId, out _)
                ? MudActionAvailability.Available
                : MudActionAvailability.Blocked($"Shop '{flowRequest.TargetId}' does not exist."),
            InteractionFlowKind.Battle => _session.BattleEncounterService.TryResolve(
                    flowRequest.TargetId,
                    out _,
                    out var failureReason)
                ? MudActionAvailability.Available
                : MudActionAvailability.Blocked(failureReason ?? $"Battle encounter or battle '{flowRequest.TargetId}' does not exist."),
            _ => MudActionAvailability.Available,
        };
    }

    private MudActionAvailability ResolveProjectedBattleAvailability(
        MudRoomDefinition room,
        MudInteractableDefinition interactable)
    {
        if (ContentRepository.TryGetWorldNpcBattle(interactable.Id, out var binding))
        {
            return _session.BattleEncounterService.TryResolve(binding.BattleId, out _, out var failureReason)
                ? MudActionAvailability.Available
                : MudActionAvailability.Blocked(
                    failureReason ?? $"Battle encounter or battle '{binding.BattleId}' does not exist.");
        }

        if (!TryFindProjectedNpc(room.Id, interactable.Id, out var npc))
        {
            return MudActionAvailability.Blocked(
                $"Projected NPC '{interactable.Id}' is no longer available in room '{room.Id}'.");
        }

        return _session.WorldNpcEncounterService.CanCreateBattle(npc, out var generatedFailureReason)
            ? MudActionAvailability.Available
            : MudActionAvailability.Blocked(
                generatedFailureReason ?? $"Command 'fight' is not available for NPC '{interactable.Id}'.");
    }

    private static IReadOnlyList<string> BuildFlowPreviewLines(GameFlowRequest? flowRequest)
    {
        if (flowRequest is null)
        {
            return [];
        }

        var lines = new List<string>
        {
            flowRequest.Kind switch
            {
                InteractionFlowKind.Map => $"Enter map: {flowRequest.TargetId}",
                InteractionFlowKind.Story => $"Run story: {flowRequest.TargetId}",
                InteractionFlowKind.Shop => $"Open shop: {flowRequest.TargetId}",
                InteractionFlowKind.Chest => "Open storage chest.",
                InteractionFlowKind.Battle => $"Start battle: {flowRequest.TargetId}",
                _ => $"Run flow: {flowRequest.Type}",
            },
        };
        if (!string.IsNullOrWhiteSpace(flowRequest.Message))
        {
            lines.Add(flowRequest.Message!);
        }

        return lines;
    }

    private static IReadOnlyList<string> MergePreviewLines(
        params IReadOnlyList<string>[] lineGroups) =>
        lineGroups.SelectMany(static lines => lines)
            .Where(static line => !string.IsNullOrWhiteSpace(line))
            .ToArray();

    private static MudActionView BlockAction(MudActionView action, string reason) =>
        action with
        {
            IsAvailable = false,
            BlockedReason = reason,
            PreviewLines = MergePreviewLines(action.PreviewLines, [$"Blocked: {reason}"]),
        };

    private static string BuildCommandLine(string command, string target) =>
        $"{command.Trim()} {QuoteCommandArgument(target)}";

    private static string QuoteCommandArgument(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.Length == 0)
        {
            return "\"\"";
        }

        if (!trimmed.Any(char.IsWhiteSpace) && !trimmed.Contains('"'))
        {
            return trimmed;
        }

        return "\"" + trimmed.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
    }

    private static string ToTitle(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.Length == 0)
        {
            return "Interact";
        }

        return string.Concat(char.ToUpperInvariant(trimmed[0]), trimmed[1..]);
    }

    private MudCommandResult Look(MudRoomDefinition room)
    {
        var lines = BuildRoomLines(room);
        return BuildAndAppendResult(
            true,
            MudCommandOutcome.Displayed,
            lines[0],
            room,
            lines: lines);
    }

    private MudCommandResult LookAt(MudRoomDefinition room, string target)
    {
        if (CommandComparer.Equals(target, "exits") || CommandComparer.Equals(target, "exit"))
        {
            var lines = BuildExitLines(room);
            return BuildAndAppendResult(
                true,
                MudCommandOutcome.Displayed,
                lines[0],
                room,
                lines: lines);
        }

        if (TryFindVisibleInteractable(room, target, out var interactable))
        {
            var lines = string.IsNullOrWhiteSpace(interactable.Description)
                ? [interactable.Name]
                : new[] { interactable.Name, interactable.Description! };
            return BuildAndAppendResult(
                true,
                MudCommandOutcome.Displayed,
                lines[0],
                room,
                lines: lines);
        }

        if (TryFindExit(room, target, out var exit))
        {
            var label = string.IsNullOrWhiteSpace(exit.Label) ? exit.TargetRoomId : exit.Label!;
            var line = $"{exit.Direction}: {label}";
            return BuildAndAppendResult(
                true,
                MudCommandOutcome.Displayed,
                line,
                room,
                lines: [line]);
        }

        return BuildAndAppendResult(false, MudCommandOutcome.Blocked, $"There is no '{target}' here.", room);
    }

    private MudCommandResult Go(MudRoomDefinition room, string direction)
    {
        if (!TryFindExit(room, direction, out var exit))
        {
            return BuildAndAppendResult(false, MudCommandOutcome.Blocked, $"You cannot go '{direction}' from here.", room);
        }

		var availability = _actionRules.EvaluateConditions(exit.Conditions);
		if (!availability.IsAvailable)
		{
			return BuildAndAppendResult(
				false,
				MudCommandOutcome.Blocked,
				availability.BlockedReason ?? "This route is blocked.",
				room);
		}

        return EnterRoom(exit.TargetRoomId);
    }

    private MudCommandResult Explore(MudRoomDefinition room)
    {
        var triggered = _session.EventEngineService.TryTrigger(EventTrigger.OnTravel);
        if (triggered is null)
        {
            return BuildAndAppendResult(
                true,
                MudCommandOutcome.Displayed,
                $"You explore {room.Name}, but nothing unusual happens.",
                room);
        }

        var lines = new[] { triggered.Name, triggered.Description };
        return BuildAndAppendResult(
            true,
            MudCommandOutcome.Displayed,
            triggered.Name,
            room,
            lines: lines);
    }

    private MudCommandResult Interact(MudRoomDefinition room, string command, string target)
    {
        var projectedWorldRoom = IsProjectedWorldRoom(room.Id);
        var candidates = room.Interactables
            .Where(interactable => MatchesCommand(interactable, command, projectedWorldRoom))
            .ToList();
        if (candidates.Count == 0)
        {
            return BuildAndAppendResult(false, MudCommandOutcome.Blocked, $"Command '{command}' is not available here.", room);
        }

        var interactable = candidates.FirstOrDefault(candidate => MatchesInteractable(candidate, target));
        if (interactable is null && projectedWorldRoom)
        {
            interactable = room.Interactables.FirstOrDefault(candidate => MatchesInteractable(candidate, target));
        }

        if (interactable is null)
        {
            return BuildAndAppendResult(false, MudCommandOutcome.Blocked, $"There is no '{target}' for '{command}' here.", room);
        }

        if (projectedWorldRoom && IsProjectedWorldInteractable(interactable))
        {
            return InteractWithProjectedWorldObject(room, interactable, command);
        }

        if (interactable.Flow is null && interactable.Effects.Count == 0)
        {
            return BuildAndAppendResult(
                false,
                MudCommandOutcome.Blocked,
                $"Interactable '{interactable.Id}' has no flow or effects.",
                room);
        }

        var lifecycleEvaluation = EvaluateInteractableLifecycle(room, interactable);
        if (!lifecycleEvaluation.IsAvailable)
        {
            return BuildAndAppendResult(
                false,
                MudCommandOutcome.Blocked,
                lifecycleEvaluation.BlockedReason ?? $"Interactable '{interactable.Id}' is blocked.",
                room);
        }

        if (interactable.Flow is not null)
        {
            var flowAvailability = ResolveFlowAvailability(interactable.Flow);
            if (!flowAvailability.IsAvailable)
            {
                return BuildAndAppendResult(
                    false,
                    MudCommandOutcome.Blocked,
                    flowAvailability.BlockedReason ?? $"Interactable '{interactable.Id}' flow is blocked.",
                    room);
            }
        }

        var ruleResult = _actionRules.Apply(interactable);
        if (!ruleResult.Success)
        {
            return BuildAndAppendResult(
                false,
                MudCommandOutcome.Blocked,
                ruleResult.BlockedReason ?? $"Interactable '{interactable.Id}' is blocked.",
                room);
        }

        if (interactable.Flow is null)
        {
            var effectLines = ruleResult.Lines.Count > 0
                ? ruleResult.Lines
                : [$"{interactable.Name} completed."];
            RecordInteractableExecution(room, interactable);
            return BuildAndAppendResult(
                true,
                MudCommandOutcome.ActionDispatched,
                effectLines[0],
                room,
                new GameActionResult
                {
                    Outcome = GameActionOutcome.Completed,
                    ConsumedTimeSlots = ruleResult.ConsumedTimeSlots,
                    TargetId = interactable.Id,
                },
                effectLines);
        }

        var actionResult = _session.GameActionDispatcher.Dispatch(new RequestFlowAction(interactable.Flow));
        var resultLines = MergePreviewLines(ruleResult.Lines, BuildActionLines(actionResult));
        if (actionResult.Success)
        {
            RecordInteractableExecution(room, interactable);
        }

        return BuildAndAppendResult(
            actionResult.Success,
            actionResult.Success ? MudCommandOutcome.ActionDispatched : MudCommandOutcome.Blocked,
            resultLines[0],
            room,
            actionResult,
            resultLines);
    }

    private bool TryGetCurrentRoom(
        out MudRoomDefinition room,
        out MudCommandResult result)
    {
        room = null!;
        result = null!;

        if (string.IsNullOrWhiteSpace(State.World.MudSession.CurrentRoomId))
        {
            result = BuildAndAppendResult(false, MudCommandOutcome.Blocked, "No MUD room is active.");
            return false;
        }

        if (!ContentRepository.TryGetMudRoom(State.World.MudSession.CurrentRoomId, out var currentRoom))
        {
            TryProjectWorldRoom(State.World.MudSession.CurrentRoomId, out currentRoom);
        }

        if (currentRoom is null)
        {
            result = BuildAndAppendResult(
                false,
                MudCommandOutcome.Failed,
                $"Current MUD room '{State.World.MudSession.CurrentRoomId}' does not exist.");
            return false;
        }

        room = currentRoom;
        return true;
    }

    private MudCommandResult InteractWithProjectedWorldObject(
        MudRoomDefinition room,
        MudInteractableDefinition interactable,
        string command)
    {
        var lines = new List<string> { interactable.Name };
        if (!string.IsNullOrWhiteSpace(interactable.Description))
        {
            lines.AddRange(SplitLines(interactable.Description!));
        }

        if (CommandComparer.Equals(command, "fight"))
        {
            return FightProjectedWorldNpc(room, interactable, command, lines);
        }

        if (CommandComparer.Equals(command, "talk"))
        {
            _session.QuestService.RecordNpcTalked(interactable.Id);
            _session.OnlineQuestService.RecordFact(nameof(ObjectiveType.Talk), interactable.Id);
        }

        return BuildAndAppendResult(
            true,
            MudCommandOutcome.Displayed,
            lines[0],
            room,
            lines: lines);
    }

    private MudCommandResult FightProjectedWorldNpc(
        MudRoomDefinition room,
        MudInteractableDefinition interactable,
        string command,
        IReadOnlyList<string> descriptionLines)
    {
        if (ContentRepository.TryGetWorldNpcBattle(interactable.Id, out var binding))
        {
            var actionResult = _session.GameActionDispatcher.Dispatch(
                new RequestBattleAction(binding.BattleId, binding.Description));
            return BuildBattleDispatchResult(room, descriptionLines, actionResult);
        }

        if (!TryFindProjectedNpc(room.Id, interactable.Id, out var npc))
        {
            var missingNpcLines = descriptionLines
                .Concat([$"Projected NPC '{interactable.Id}' is no longer available in room '{room.Id}'."])
                .ToArray();
            return BuildAndAppendResult(
                false,
                MudCommandOutcome.Blocked,
                missingNpcLines[^1],
                room,
                lines: missingNpcLines);
        }

        if (!_session.WorldNpcEncounterService.TryCreateBattle(npc, out var generatedBattle, out var failureReason))
        {
            var missingRuleLines = descriptionLines
                .Concat([failureReason ?? $"Command '{command}' is not available for NPC '{interactable.Id}'."])
                .ToArray();
            return BuildAndAppendResult(
                false,
                MudCommandOutcome.Blocked,
                missingRuleLines[^1],
                room,
                lines: missingRuleLines);
        }

        var generatedActionResult = new GameActionResult
        {
            Outcome = GameActionOutcome.BattleRequested,
            TargetId = generatedBattle!.Id,
            Message = $"Generated encounter: {generatedBattle.Name}",
            GeneratedBattle = generatedBattle,
            FlowRequest = GameFlowRequest.FromInteraction(
                InteractionFlowTypes.Battle,
                generatedBattle.Id,
                $"Generated encounter: {generatedBattle.Name}"),
        };
        return BuildBattleDispatchResult(room, descriptionLines, generatedActionResult);
    }

    private MudCommandResult BuildBattleDispatchResult(
        MudRoomDefinition room,
        IReadOnlyList<string> descriptionLines,
        GameActionResult actionResult)
    {
        var linesWithAction = descriptionLines
            .Concat(BuildActionLines(actionResult))
            .ToArray();
        return BuildAndAppendResult(
            actionResult.Success,
            actionResult.Success ? MudCommandOutcome.ActionDispatched : MudCommandOutcome.Blocked,
            linesWithAction[0],
            room,
            actionResult,
            linesWithAction);
    }

    private bool TryFindProjectedNpc(
        string zoneId,
        string npcId,
        out WorldNpcDefinition npc)
    {
        npc = null!;
        if (!_session.WorldMapService.AllZoneNpcs.TryGetValue(zoneId, out var npcs))
        {
            return false;
        }

        npc = npcs.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, npcId, StringComparison.Ordinal))!;
        return npc is not null;
    }

    private bool EnterWorldZone(string zoneId)
    {
        if (!_session.WorldMapService.AllZones.ContainsKey(zoneId))
        {
            return false;
        }

        if (string.Equals(_session.WorldMapService.CurrentZoneId, zoneId, StringComparison.Ordinal))
        {
            _session.WorldMapService.UnlockZone(zoneId);
            return true;
        }

        return _session.WorldMapService.TravelTo(zoneId);
    }

    private bool TryProjectWorldRoom(string roomId, out MudRoomDefinition? room)
    {
        room = null;
        if (!_session.WorldMapService.AllZones.TryGetValue(roomId, out var zone))
        {
            return false;
        }

        room = ProjectWorldRoom(roomId, zone);
        return true;
    }

    private IReadOnlyList<MudRoomDefinition> ProjectWorldRooms() =>
        _session.WorldMapService.AllZones
            .Select(entry => ProjectWorldRoom(entry.Key, entry.Value))
            .ToList();

    private MudRoomDefinition ProjectWorldRoom(
        string zoneId,
        WorldZoneDefinition zone)
    {
        var exits = zone.Connects
            .Where(targetId => _session.WorldMapService.AllZones.ContainsKey(targetId))
            .Select(targetId =>
            {
                var target = _session.WorldMapService.AllZones[targetId];
                return new MudExitDefinition
                {
                    Direction = targetId,
                    TargetRoomId = targetId,
                    Label = target.Name,
                    Aliases = string.IsNullOrWhiteSpace(target.Name) ? [] : [target.Name],
                };
            })
            .ToList();

        var interactables = _session.WorldMapService.AllZoneNpcs.TryGetValue(zoneId, out var npcs)
            ? npcs.Select(ProjectNpcInteractable).ToList()
            : [];

        return new MudRoomDefinition
        {
            Id = zoneId,
            Name = zone.Name,
            Description = $"World zone: {zone.Type}, tier {zone.Tier}.",
            Exits = exits,
            Interactables = interactables,
        };
    }

    private static MudInteractableDefinition ProjectNpcInteractable(WorldNpcDefinition npc) =>
        new()
        {
            Id = npc.Id,
            Name = npc.Name,
            Command = "talk",
            Description = $"{npc.Description}\nLevel: {npc.Level}",
            Aliases = BuildNpcAliases(npc),
        };

    private static IReadOnlyList<string> BuildNpcAliases(WorldNpcDefinition npc)
    {
        var aliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AddAlias(npc.Id);
        if (npc.Id.StartsWith("npc_", StringComparison.OrdinalIgnoreCase))
        {
            AddAlias(npc.Id["npc_".Length..]);
        }

        AddAlias(npc.Name);
        var nameParts = npc.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (nameParts.Length > 1)
        {
            AddAlias(nameParts[^1]);
        }

        return aliases.ToArray();

        void AddAlias(string value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                aliases.Add(value.Trim());
            }
        }
    }

    private MudCommandResult BuildAndAppendResult(
        bool success,
        MudCommandOutcome outcome,
        string message,
        MudRoomDefinition? room = null,
        GameActionResult? actionResult = null,
        IReadOnlyList<string>? lines = null)
    {
        var outputLines = lines is { Count: > 0 } ? lines : [message];
        State.World.MudSession.AppendOutput(outputLines);
        return new MudCommandResult
        {
            Success = success,
            Outcome = outcome,
            Message = message,
            Room = room,
            ActionResult = actionResult,
            Lines = outputLines,
        };
    }

    private IReadOnlyList<string> BuildRoomLines(MudRoomDefinition room)
    {
        var lines = new List<string> { $"Room: {room.Name}" };
        if (!string.IsNullOrWhiteSpace(room.Description))
        {
            lines.Add(room.Description);
        }

        lines.AddRange(BuildExitLines(room));

        var visibleInteractables = room.Interactables
            .Where(interactable => IsInteractableVisibleInRoom(room, interactable))
            .ToArray();
        if (visibleInteractables.Length > 0)
        {
            lines.Add("Here: " + string.Join(", ", visibleInteractables.Select(FormatInteractable)));
        }

        return lines;
    }

    private static IReadOnlyList<string> BuildExitLines(MudRoomDefinition room) =>
        room.Exits.Count == 0
            ? ["Exits: none"]
            : ["Exits: " + string.Join(", ", room.Exits.Select(static exit => exit.Direction))];

    private static string FormatInteractable(MudInteractableDefinition interactable) =>
        $"{interactable.Name} ({interactable.Command} {interactable.Id})";

    private bool TryFindVisibleInteractable(
        MudRoomDefinition room,
        string target,
        out MudInteractableDefinition interactable)
    {
        interactable = room.Interactables.FirstOrDefault(candidate =>
            IsInteractableVisibleInRoom(room, candidate) &&
            MatchesInteractable(candidate, target))!;
        return interactable is not null;
    }

    private bool IsInteractableVisibleInRoom(
        MudRoomDefinition room,
        MudInteractableDefinition interactable)
    {
        if (IsProjectedWorldRoom(room.Id) && IsProjectedWorldInteractable(interactable))
        {
            return true;
        }

        return EvaluateInteractableLifecycle(room, interactable).IsVisible;
    }

    private InteractionLifecycleEvaluation EvaluateInteractableLifecycle(
        MudRoomDefinition room,
        MudInteractableDefinition interactable) =>
        _interactionLifecycle.Evaluate(
            InteractionLifecycleService.BuildMudActionKey(room.Id, interactable.Id),
            interactable.Id,
            interactable.Execution);

    private void RecordInteractableExecution(
        MudRoomDefinition room,
        MudInteractableDefinition interactable) =>
        _interactionLifecycle.RecordExecution(
            InteractionLifecycleService.BuildMudActionKey(room.Id, interactable.Id),
            interactable.Execution);

    private static IReadOnlyList<string> BuildActionLines(GameActionResult result)
    {
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(result.Message))
        {
            lines.Add(result.Message);
        }

        var targetSuffix = string.IsNullOrWhiteSpace(result.TargetId) ? "" : $" -> {result.TargetId}";
        lines.Add($"Action: {result.Outcome}{targetSuffix}");
        return lines;
    }

    private static IEnumerable<string> SplitLines(string text) =>
        text.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static bool TryFindExit(
        MudRoomDefinition room,
        string value,
        out MudExitDefinition exit)
    {
        exit = room.Exits.FirstOrDefault(candidate =>
            MatchesExit(candidate, value))!;
        return exit is not null;
    }

    private static bool TryFindInteractable(
        MudRoomDefinition room,
        string target,
        out MudInteractableDefinition interactable)
    {
        interactable = room.Interactables.FirstOrDefault(candidate =>
            MatchesInteractable(candidate, target))!;
        return interactable is not null;
    }

    private static bool MatchesExit(MudExitDefinition exit, string value) =>
        CommandComparer.Equals(exit.Direction, value) ||
        CommandComparer.Equals(exit.TargetRoomId, value) ||
        (!string.IsNullOrWhiteSpace(exit.Label) && CommandComparer.Equals(exit.Label, value)) ||
        exit.Aliases.Any(alias => CommandComparer.Equals(alias, value));

    private static bool MatchesCommand(MudInteractableDefinition interactable, string command, bool projectedWorldRoom) =>
        CommandComparer.Equals(command, "interact") ||
        CommandComparer.Equals(interactable.Command, command) ||
        (projectedWorldRoom && IsProjectedWorldInteractable(interactable) && CommandComparer.Equals(command, "fight"));

    private static bool MatchesInteractable(MudInteractableDefinition interactable, string target) =>
        CommandComparer.Equals(interactable.Id, target) ||
        CommandComparer.Equals(interactable.Name, target) ||
        interactable.Aliases.Any(alias => CommandComparer.Equals(alias, target));

    private static bool IsClearCommand(string command) =>
        CommandComparer.Equals(command, "clear");

    private bool IsProjectedWorldRoom(string roomId) =>
        _session.WorldMapService.AllZones.ContainsKey(roomId) &&
        !ContentRepository.TryGetMudRoom(roomId, out _);

    private static bool IsProjectedWorldInteractable(MudInteractableDefinition interactable) =>
        interactable.Flow is null;

}
