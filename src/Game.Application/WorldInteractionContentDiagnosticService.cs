using Game.Foundation.Abstractions;
using Game.Core.Definitions;
using Game.Core.Story;

namespace Game.Application;

public sealed record WorldInteractionContentDiagnosticReport(
    int MapCount,
    int MapEventCount,
    int MudRoomCount,
    int MudExitCount,
    int MudInteractableCount,
    int WorldZoneCount,
    int WorldNpcCount,
    int ErrorCount,
    int WarningCount,
    IReadOnlyList<WorldInteractionContentDiagnosticIssue> Issues)
{
    public int IssueCount => Issues.Count;

    public bool IsClean => ErrorCount == 0 && WarningCount == 0;
}

public sealed record WorldInteractionContentDiagnosticIssue(
    string Severity,
    string Code,
    string Scope,
    string OwnerId,
    string? TargetId,
    string Message);

public sealed class WorldInteractionContentDiagnosticService
{
    public const string SeverityError = "error";
    public const string SeverityWarning = "warning";

    private readonly GameSession _session;
    private readonly MapConditionInvocationParser _mapConditionParser = new();

    public WorldInteractionContentDiagnosticService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    private IContentRepository ContentRepository => _session.ContentRepository;

    public WorldInteractionContentDiagnosticReport Scan()
    {
        var maps = ContentRepository.GetMaps()
            .OrderBy(static map => map.Id, StringComparer.Ordinal)
            .ToArray();
        var mudRooms = ContentRepository.GetMudRooms()
            .OrderBy(static room => room.Id, StringComparer.Ordinal)
            .ToArray();
        var worldZones = ContentRepository.GetWorldZones()
            .OrderBy(static zone => zone.Id, StringComparer.Ordinal)
            .ToArray();
        var worldNpcs = ContentRepository.GetWorldNpcs()
            .OrderBy(static npc => npc.Id, StringComparer.Ordinal)
            .ToArray();

        var issues = new List<WorldInteractionContentDiagnosticIssue>();
        ScanMaps(maps, issues);
        ScanMudRooms(mudRooms, worldZones, issues);
        ScanWorld(worldZones, worldNpcs, issues);

        var orderedIssues = issues
            .OrderBy(static issue => issue.Severity, SeverityComparer.Instance)
            .ThenBy(static issue => issue.Scope, StringComparer.Ordinal)
            .ThenBy(static issue => issue.OwnerId, StringComparer.Ordinal)
            .ThenBy(static issue => issue.Code, StringComparer.Ordinal)
            .ThenBy(static issue => issue.TargetId ?? "", StringComparer.Ordinal)
            .ThenBy(static issue => issue.Message, StringComparer.Ordinal)
            .ToArray();

        return new WorldInteractionContentDiagnosticReport(
            maps.Length,
            maps.Sum(static map => map.Locations.Sum(static location => location.Events.Count)),
            mudRooms.Length,
            mudRooms.Sum(static room => room.Exits.Count),
            mudRooms.Sum(static room => room.Interactables.Count),
            worldZones.Length,
            worldNpcs.Length,
            orderedIssues.Count(static issue => issue.Severity == SeverityError),
            orderedIssues.Count(static issue => issue.Severity == SeverityWarning),
            orderedIssues);
    }

    private void ScanMaps(
        IReadOnlyList<MapDefinition> maps,
        List<WorldInteractionContentDiagnosticIssue> issues)
    {
        foreach (var map in maps)
        {
            foreach (var location in map.Locations.OrderBy(static location => location.Id, StringComparer.Ordinal))
            {
                for (var eventIndex = 0; eventIndex < location.Events.Count; eventIndex += 1)
                {
                    var mapEvent = location.Events[eventIndex];
                    var ownerId = $"{map.Id}/{location.Id}/{eventIndex}";
                    ValidateFlow(
                        "map_event",
                        ownerId,
                        mapEvent.Type,
                        mapEvent.TargetId,
                        issues);
                    ValidateMapEvent(mapEvent, ownerId, issues);
                }
            }
        }
    }

    private void ValidateMapEvent(
        MapEventDefinition mapEvent,
        string ownerId,
        List<WorldInteractionContentDiagnosticIssue> issues)
    {
        if (mapEvent.Probability is < 0 or > 100)
        {
            AddError(
                issues,
                "map_event_probability_out_of_range",
                "map_event",
                ownerId,
                mapEvent.Probability.ToString(),
                $"Map event probability must be between 0 and 100, got {mapEvent.Probability}.");
        }

        for (var conditionIndex = 0; conditionIndex < mapEvent.Conditions.Count; conditionIndex += 1)
        {
            var condition = mapEvent.Conditions[conditionIndex];
            var conditionOwnerId = $"{ownerId}/condition/{conditionIndex}";
            PredicateInvocation invocation;
            try
            {
                invocation = _mapConditionParser.Parse(condition);
            }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
            {
                AddError(
                    issues,
                    "map_condition_invalid",
                    "map_event_condition",
                    conditionOwnerId,
                    condition.Type,
                    exception.Message);
                continue;
            }

            ValidateMapConditionInvocation(invocation, conditionOwnerId, issues);
        }
    }

    private void ValidateMapConditionInvocation(
        PredicateInvocation invocation,
        string ownerId,
        List<WorldInteractionContentDiagnosticIssue> issues)
    {
        switch (invocation.Name)
        {
            case "have_item":
            case "not_have_item":
                ValidateItemPredicate(invocation, ownerId, issues);
                break;
        }
    }

    private void ValidateItemPredicate(
        PredicateInvocation invocation,
        string ownerId,
        List<WorldInteractionContentDiagnosticIssue> issues)
    {
        if (invocation.Arguments.Count == 0 ||
            invocation.Arguments[0].Kind != ExprValueKind.String ||
            string.IsNullOrWhiteSpace(invocation.Arguments[0].Text))
        {
            AddError(
                issues,
                "map_condition_item_missing_target",
                "map_event_condition",
                ownerId,
                invocation.Name,
                $"Map condition '{invocation.Name}' requires an item id.");
            return;
        }

        var itemId = invocation.Arguments[0].Text!.Trim();
        if (!ContentRepository.TryGetItem(itemId, out _))
        {
            AddError(
                issues,
                "map_condition_item_missing",
                "map_event_condition",
                ownerId,
                itemId,
                $"Map condition '{invocation.Name}' references missing item '{itemId}'.");
        }

        if (invocation.Arguments.Count >= 2)
        {
            if (invocation.Arguments[1].Kind != ExprValueKind.Number)
            {
                AddError(
                    issues,
                    "map_condition_item_invalid_quantity",
                    "map_event_condition",
                    ownerId,
                    itemId,
                    $"Map condition '{invocation.Name}' item quantity must be numeric.");
                return;
            }

            var quantity = invocation.Arguments[1].Number;
            if (quantity <= 0d || quantity % 1d != 0d)
            {
                AddError(
                    issues,
                    "map_condition_item_invalid_quantity",
                    "map_event_condition",
                    ownerId,
                    itemId,
                    $"Map condition '{invocation.Name}' item quantity must be a positive integer, got {quantity}.");
            }
        }
    }

    private void ScanMudRooms(
        IReadOnlyList<MudRoomDefinition> mudRooms,
        IReadOnlyList<WorldZoneDefinition> worldZones,
        List<WorldInteractionContentDiagnosticIssue> issues)
    {
        var mudRoomIds = mudRooms
            .Select(static room => room.Id)
            .ToHashSet(StringComparer.Ordinal);
        var worldZoneIds = worldZones
            .Select(static zone => zone.Id)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var room in mudRooms)
        {
            foreach (var exit in room.Exits.OrderBy(static exit => exit.Direction, StringComparer.Ordinal))
            {
                ValidateMudExit(room, exit, mudRoomIds, worldZoneIds, issues);
            }

            foreach (var interactable in room.Interactables.OrderBy(static interactable => interactable.Id, StringComparer.Ordinal))
            {
                ValidateMudInteractable(room, interactable, issues);
            }
        }
    }

    private static void ValidateMudExit(
        MudRoomDefinition room,
        MudExitDefinition exit,
        HashSet<string> mudRoomIds,
        HashSet<string> worldZoneIds,
        List<WorldInteractionContentDiagnosticIssue> issues)
    {
        var ownerId = $"{room.Id}/exit/{NormalizePart(exit.Direction)}";
        if (string.IsNullOrWhiteSpace(exit.TargetRoomId))
        {
            AddError(
                issues,
                "mud_exit_missing_target",
                "mud_exit",
                ownerId,
                null,
                $"MUD exit '{exit.Direction}' in room '{room.Id}' has no target room.");
            return;
        }

        var targetRoomId = exit.TargetRoomId.Trim();
        if (!mudRoomIds.Contains(targetRoomId) && !worldZoneIds.Contains(targetRoomId))
        {
            AddError(
                issues,
                "mud_exit_missing_room",
                "mud_exit",
                ownerId,
                targetRoomId,
                $"MUD exit '{exit.Direction}' in room '{room.Id}' references missing room or world zone '{targetRoomId}'.");
        }
    }

    private void ValidateMudInteractable(
        MudRoomDefinition room,
        MudInteractableDefinition interactable,
        List<WorldInteractionContentDiagnosticIssue> issues)
    {
        var ownerId = $"{room.Id}/interactable/{interactable.Id}";
        if (interactable.Flow is null && interactable.Effects.Count == 0)
        {
            AddError(
                issues,
                "mud_interactable_empty",
                "mud_interactable",
                ownerId,
                null,
                $"MUD interactable '{interactable.Id}' in room '{room.Id}' has no flow or effects.");
        }

        if (interactable.Flow is not null)
        {
            ValidateFlow(
                "mud_interactable",
                ownerId,
                interactable.Flow.Type,
                interactable.Flow.TargetId,
                issues);
        }

        for (var index = 0; index < interactable.Conditions.Count; index += 1)
        {
            ValidateMudCondition(
                interactable.Conditions[index],
                $"{ownerId}/condition/{index}",
                issues);
        }

        for (var index = 0; index < interactable.Effects.Count; index += 1)
        {
            ValidateMudEffect(
                interactable.Effects[index],
                $"{ownerId}/effect/{index}",
                issues);
        }
    }

    private void ValidateMudCondition(
        MudActionConditionDefinition condition,
        string ownerId,
        List<WorldInteractionContentDiagnosticIssue> issues)
    {
        switch (NormalizeType(condition.Type))
        {
            case MudActionConditionTypes.HasStoryFlag:
            case MudActionConditionTypes.MissingStoryFlag:
                ValidateRequiredTarget(
                    condition.TargetId,
                    "mud_condition_missing_story_flag",
                    "mud_condition",
                    ownerId,
                    $"MUD condition '{condition.Type}' requires targetId.",
                    issues);
                break;
            case MudActionConditionTypes.HasItem:
                ValidateItemReference(
                    condition.TargetId,
                    condition.Quantity,
                    "mud_condition_item_missing_target",
                    "mud_condition_item_invalid_quantity",
                    "mud_condition_item_missing",
                    "mud_condition",
                    ownerId,
                    issues);
                break;
            case MudActionConditionTypes.HasSilver:
            case MudActionConditionTypes.HasGold:
                ValidatePositiveAmount(
                    condition.Amount,
                    "mud_condition_currency_invalid_amount",
                    "mud_condition",
                    ownerId,
                    condition.Type,
                    issues);
                break;
            case MudActionConditionTypes.TimeSlot:
                if (condition.TimeSlots.Count == 0)
                {
                    AddError(
                        issues,
                        "mud_condition_time_slot_empty",
                        "mud_condition",
                        ownerId,
                        condition.Type,
                        "MUD time_slot condition requires at least one time slot.");
                }

                break;
            default:
                AddError(
                    issues,
                    "mud_condition_unsupported",
                    "mud_condition",
                    ownerId,
                    condition.Type,
                    $"Unsupported MUD action condition '{condition.Type}'.");
                break;
        }
    }

    private void ValidateMudEffect(
        MudActionEffectDefinition effect,
        string ownerId,
        List<WorldInteractionContentDiagnosticIssue> issues)
    {
        switch (NormalizeType(effect.Type))
        {
			case MudActionEffectTypes.Text:
				if (string.IsNullOrWhiteSpace(effect.Text))
				{
					AddError(
						issues,
						"mud_effect_text_missing_text",
						"mud_effect",
						ownerId,
						effect.Type,
						"MUD text effect requires text.");
				}

				break;
            case MudActionEffectTypes.AdvanceTime:
                if (effect.TimeSlots < 0 || effect.Days < 0 || (effect.TimeSlots == 0 && effect.Days == 0))
                {
                    AddError(
                        issues,
                        "mud_effect_advance_time_invalid",
                        "mud_effect",
                        ownerId,
                        effect.Type,
                        "MUD advance_time effect requires a positive day or time-slot cost.");
                }

                break;
            case MudActionEffectTypes.AddItem:
            case MudActionEffectTypes.RemoveItem:
                ValidateItemReference(
                    effect.TargetId,
                    effect.Quantity,
                    "mud_effect_item_missing_target",
                    "mud_effect_item_invalid_quantity",
                    "mud_effect_item_missing",
                    "mud_effect",
                    ownerId,
                    issues);
                break;
            case MudActionEffectTypes.AddSilver:
            case MudActionEffectTypes.SpendSilver:
            case MudActionEffectTypes.AddGold:
            case MudActionEffectTypes.SpendGold:
                ValidatePositiveAmount(
                    effect.Amount,
                    "mud_effect_currency_invalid_amount",
                    "mud_effect",
                    ownerId,
                    effect.Type,
                    issues);
                break;
            case MudActionEffectTypes.SetStoryFlag:
            case MudActionEffectTypes.ClearStoryFlag:
                ValidateRequiredTarget(
                    effect.TargetId,
                    "mud_effect_missing_story_flag",
                    "mud_effect",
                    ownerId,
                    $"MUD effect '{effect.Type}' requires targetId.",
                    issues);
                break;
            case MudActionEffectTypes.Journal:
                if (string.IsNullOrWhiteSpace(effect.Text))
                {
                    AddError(
                        issues,
                        "mud_effect_journal_missing_text",
                        "mud_effect",
                        ownerId,
                        effect.Type,
                        "MUD journal effect requires text.");
                }

                break;
            default:
                AddError(
                    issues,
                    "mud_effect_unsupported",
                    "mud_effect",
                    ownerId,
                    effect.Type,
                    $"Unsupported MUD action effect '{effect.Type}'.");
                break;
        }
    }

    private void ValidateItemReference(
        string itemId,
        int quantity,
        string missingTargetCode,
        string invalidQuantityCode,
        string missingItemCode,
        string scope,
        string ownerId,
        List<WorldInteractionContentDiagnosticIssue> issues)
    {
        if (string.IsNullOrWhiteSpace(itemId))
        {
            AddError(
                issues,
                missingTargetCode,
                scope,
                ownerId,
                null,
                "Item rule requires targetId.");
            return;
        }

        var targetId = itemId.Trim();
        if (quantity <= 0)
        {
            AddError(
                issues,
                invalidQuantityCode,
                scope,
                ownerId,
                targetId,
                $"Item '{targetId}' quantity must be positive, got {quantity}.");
        }

        if (!ContentRepository.TryGetItem(targetId, out _))
        {
            AddError(
                issues,
                missingItemCode,
                scope,
                ownerId,
                targetId,
                $"Item '{targetId}' does not exist.");
        }
    }

    private static void ValidatePositiveAmount(
        int amount,
        string code,
        string scope,
        string ownerId,
        string targetId,
        List<WorldInteractionContentDiagnosticIssue> issues)
    {
        if (amount <= 0)
        {
            AddError(
                issues,
                code,
                scope,
                ownerId,
                targetId,
                $"Amount must be positive, got {amount}.");
        }
    }

    private static void ValidateRequiredTarget(
        string targetId,
        string code,
        string scope,
        string ownerId,
        string message,
        List<WorldInteractionContentDiagnosticIssue> issues)
    {
        if (string.IsNullOrWhiteSpace(targetId))
        {
            AddError(
                issues,
                code,
                scope,
                ownerId,
                null,
                message);
        }
    }

    private void ValidateFlow(
        string scope,
        string ownerId,
        string type,
        string targetId,
        List<WorldInteractionContentDiagnosticIssue> issues)
    {
        var flow = GameFlowRequest.FromInteraction(type, targetId);
        if (string.IsNullOrWhiteSpace(flow.Type))
        {
            AddError(
                issues,
                "interaction_flow_empty_type",
                scope,
                ownerId,
                null,
                "Interaction flow type cannot be empty.");
            return;
        }

        if (flow.Kind == InteractionFlowKind.Placeholder)
        {
            AddWarning(
                issues,
                "interaction_flow_placeholder",
                scope,
                ownerId,
                flow.Type,
                $"Interaction flow type '{flow.Type}' is not handled by the runtime and will be treated as a placeholder.");
            return;
        }

        if (InteractionFlowTypes.RequiresTarget(flow.Kind) &&
            string.IsNullOrWhiteSpace(flow.TargetId))
        {
            AddError(
                issues,
                "interaction_flow_missing_target",
                scope,
                ownerId,
                flow.Type,
                $"Interaction flow '{flow.Type}' requires targetId.");
            return;
        }

        switch (flow.Kind)
        {
            case InteractionFlowKind.Map:
                if (!ContentRepository.TryGetMap(flow.TargetId, out _))
                {
                    AddError(
                        issues,
                        "interaction_flow_missing_map",
                        scope,
                        ownerId,
                        flow.TargetId,
                        $"Interaction flow references missing map '{flow.TargetId}'.");
                }

                break;
            case InteractionFlowKind.Story:
                if (!ContentRepository.TryGetStorySegment(flow.TargetId, out _))
                {
                    AddError(
                        issues,
                        "interaction_flow_missing_story",
                        scope,
                        ownerId,
                        flow.TargetId,
                        $"Interaction flow references missing story segment '{flow.TargetId}'.");
                }

                break;
            case InteractionFlowKind.Shop:
                if (!ContentRepository.TryGetShop(flow.TargetId, out _))
                {
                    AddError(
                        issues,
                        "interaction_flow_missing_shop",
                        scope,
                        ownerId,
                        flow.TargetId,
                        $"Interaction flow references missing shop '{flow.TargetId}'.");
                }

                break;
            case InteractionFlowKind.Battle:
                if (!_session.BattleEncounterService.TryResolve(flow.TargetId, out _, out var failureReason))
                {
                    AddError(
                        issues,
                        "interaction_flow_missing_battle",
                        scope,
                        ownerId,
                        flow.TargetId,
                        failureReason ?? $"Interaction flow references missing battle encounter '{flow.TargetId}'.");
                }

                break;
        }
    }

    private void ScanWorld(
        IReadOnlyList<WorldZoneDefinition> worldZones,
        IReadOnlyList<WorldNpcDefinition> worldNpcs,
        List<WorldInteractionContentDiagnosticIssue> issues)
    {
        var worldZoneIds = worldZones
            .Select(static zone => zone.Id)
            .ToHashSet(StringComparer.Ordinal);
        var worldNpcIds = worldNpcs
            .Select(static npc => npc.Id)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var zone in worldZones)
        {
            foreach (var connectedZoneId in zone.Connects.Order(StringComparer.Ordinal))
            {
                if (string.IsNullOrWhiteSpace(connectedZoneId) ||
                    !worldZoneIds.Contains(connectedZoneId.Trim()))
                {
                    AddError(
                        issues,
                        "world_zone_missing_connection",
                        "world_zone",
                        zone.Id,
                        connectedZoneId,
                        $"World zone '{zone.Id}' connects to missing zone '{connectedZoneId}'.");
                }
            }
        }

        foreach (var npc in worldNpcs)
        {
            if (string.IsNullOrWhiteSpace(npc.ZoneId) ||
                !worldZoneIds.Contains(npc.ZoneId.Trim()))
            {
                AddError(
                    issues,
                    "world_npc_missing_zone",
                    "world_npc",
                    npc.Id,
                    npc.ZoneId,
                    $"World NPC '{npc.Id}' references missing zone '{npc.ZoneId}'.");
            }
        }

        ScanWorldNpcBattles(worldNpcIds, issues);
        ScanWorldNpcEncounterRules(issues);
    }

    private void ScanWorldNpcBattles(
        HashSet<string> worldNpcIds,
        List<WorldInteractionContentDiagnosticIssue> issues)
    {
        foreach (var binding in ContentRepository.GetWorldNpcBattles()
                     .OrderBy(static binding => binding.NpcId, StringComparer.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(binding.NpcId) ||
                !worldNpcIds.Contains(binding.NpcId.Trim()))
            {
                AddError(
                    issues,
                    "world_npc_battle_missing_npc",
                    "world_npc_battle",
                    binding.NpcId,
                    binding.NpcId,
                    $"World NPC battle binding references missing NPC '{binding.NpcId}'.");
            }

            if (!_session.BattleEncounterService.TryResolve(binding.BattleId, out _, out var failureReason))
            {
                AddError(
                    issues,
                    "world_npc_battle_missing_battle",
                    "world_npc_battle",
                    binding.NpcId,
                    binding.BattleId,
                    failureReason ?? $"World NPC battle binding references missing battle encounter '{binding.BattleId}'.");
            }
        }
    }

    private void ScanWorldNpcEncounterRules(List<WorldInteractionContentDiagnosticIssue> issues)
    {
        foreach (var rule in ContentRepository.GetWorldNpcEncounterRules()
                     .OrderBy(static rule => rule.Id, StringComparer.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(rule.MapId))
            {
                AddError(
                    issues,
                    "world_npc_rule_missing_map",
                    "world_npc_encounter_rule",
                    rule.Id,
                    rule.MapId,
                    $"World NPC encounter rule '{rule.Id}' requires a battle map id.");
            }

            if (rule.Enemies.Count == 0)
            {
                AddWarning(
                    issues,
                    "world_npc_rule_empty_enemies",
                    "world_npc_encounter_rule",
                    rule.Id,
                    null,
                    $"World NPC encounter rule '{rule.Id}' has no enemy templates.");
            }
        }
    }

    private static void AddError(
        List<WorldInteractionContentDiagnosticIssue> issues,
        string code,
        string scope,
        string ownerId,
        string? targetId,
        string message) =>
        AddIssue(issues, SeverityError, code, scope, ownerId, targetId, message);

    private static void AddWarning(
        List<WorldInteractionContentDiagnosticIssue> issues,
        string code,
        string scope,
        string ownerId,
        string? targetId,
        string message) =>
        AddIssue(issues, SeverityWarning, code, scope, ownerId, targetId, message);

    private static void AddIssue(
        List<WorldInteractionContentDiagnosticIssue> issues,
        string severity,
        string code,
        string scope,
        string ownerId,
        string? targetId,
        string message) =>
        issues.Add(new WorldInteractionContentDiagnosticIssue(
            severity,
            code,
            scope,
            ownerId,
            string.IsNullOrWhiteSpace(targetId) ? null : targetId.Trim(),
            message));

    private static string NormalizeType(string type) =>
        string.IsNullOrWhiteSpace(type)
            ? ""
            : type.Trim().ToLowerInvariant();

    private static string NormalizePart(string value) =>
        string.IsNullOrWhiteSpace(value)
            ? "unknown"
            : value.Trim();

    private sealed class SeverityComparer : IComparer<string>
    {
        public static SeverityComparer Instance { get; } = new();

        public int Compare(string? x, string? y) =>
            GetRank(x).CompareTo(GetRank(y));

        private static int GetRank(string? severity) =>
            severity switch
            {
                SeverityError => 0,
                SeverityWarning => 1,
                _ => 2,
            };
    }
}
