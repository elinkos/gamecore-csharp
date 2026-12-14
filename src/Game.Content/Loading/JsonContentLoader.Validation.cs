using System.Text.Json;
using Game.Core.Affix;
using Game.Core.Activity;
using Game.Core.Battle;
using Game.Core.Crafting;
using Game.Core.Cultivation;
using Game.Core.Definitions;
using Game.Core.Definitions.Skills;
using Game.Core.Dungeon;
using Game.Core.Ending;
using Game.Core.Event;
using Game.Core.Formation;
using Game.Core.Mount;
using Game.Core.Model;
using Game.Core.Quest;
using Game.Core.Story;
using Game.Core.Worldview;
using Game.Content.Validation;

namespace Game.Content.Loading;

public sealed partial class JsonContentLoader
{
    private const string GoldShopProductContentId = "元宝";
    private const string AchievementResourceGroup = "nick";
    private const string AchievementResourcePrefix = AchievementResourceGroup + ".";
    private const int BattlePlayerTeam = 1;

    private static void ValidateRepository(InMemoryContentRepository repository)
    {
        ValidateCharacters(repository);
        ValidateBattleAiProfiles(repository);
        ValidateBattles(repository);
        ValidateBattleEncounters(repository);
        ValidateBattleHookAffixes(repository);
        ValidateSkillAffixes(repository);
        ValidateSpecialSkills(repository);
        ValidateItemReferences(repository);
        ValidateEquipmentRandomAffixTables(repository);
        ValidateEventEffectProfiles(repository);
        ValidateShops(repository);
        ValidateLegendSkills(repository);
        ValidateWorldTriggers(repository);
        ValidateMudRooms(repository);
        ValidateWorldNpcBattles(repository);
        ValidateWorldNpcEncounterRules(repository);
        ValidateWorldZones(repository);
        ValidateWorldNpcs(repository);
        ValidateWorldEvents(repository);
        ValidateWorldviews(repository);
        ValidateTowers(repository);
        ValidateAlchemyRecipes(repository);
        ValidateActivities(repository);
        ValidateMounts(repository);
        ValidateQuests(repository);
        ValidateFormations(repository);
        ValidateDungeons(repository);
        ValidateLifeOriginTalents(repository);
        ValidateStoryBeats(repository);
        ValidateEndings(repository);
        ValidateStoryContent(repository);
        ValidateSkillTaxonomy(repository);

        if (repository.CultivationRepository is { } cultRepo)
        {
            CultivationValidator.Validate(cultRepo);
        }
    }

    private static void ValidateEventEffectProfiles(InMemoryContentRepository repository)
    {
        foreach (var profile in repository.EventEffectProfiles.Values)
        {
            Ensure(!string.IsNullOrWhiteSpace(profile.Id), "EventEffectProfile has empty id.");
            var sources = new HashSet<string>(StringComparer.Ordinal);
            foreach (var rule in profile.Rules)
            {
                Ensure(!string.IsNullOrWhiteSpace(rule.Source),
                    $"EventEffectProfile '{profile.Id}' has empty rule source.");
                Ensure(sources.Add(rule.Source.Trim().ToUpperInvariant()),
                    $"EventEffectProfile '{profile.Id}' has duplicated rule source '{rule.Source}'.");
                Ensure(rule.Actions.Count > 0,
                    $"EventEffectProfile '{profile.Id}' rule '{rule.Source}' has no actions.");

                foreach (var action in rule.Actions)
                {
                    ValidateEventEffectAction(profile, rule, action);
                }
            }
        }

        if (repository.WorldviewRepository is null)
        {
            return;
        }

        foreach (var worldview in repository.WorldviewRepository.GetWorldviews())
        {
            if (worldview.Settings.TryGetValue("eventEffectProfile", out var profileId) &&
                !string.IsNullOrWhiteSpace(profileId))
            {
                EnsureReference(repository.EventEffectProfiles.ContainsKey(profileId),
                    $"Worldview '{worldview.Id}' references missing eventEffectProfile '{profileId}'.");
            }
        }
    }

    private static void ValidateLifeOriginTalents(InMemoryContentRepository repository)
    {
        foreach (var definition in repository.LifeOriginTalents.Values)
        {
            Ensure(!string.IsNullOrWhiteSpace(definition.Id), "LifeOriginTalent definition has empty id.");
            Ensure(!string.IsNullOrWhiteSpace(definition.Name),
                $"LifeOriginTalent '{definition.Id}' has empty name.");
            Ensure(definition.Grade >= 0 && definition.Grade <= 5,
                $"LifeOriginTalent '{definition.Id}' grade must be between 0 and 5.");
            Ensure(definition.Weight > 0,
                $"LifeOriginTalent '{definition.Id}' weight must be positive.");
            Ensure(definition.BonusStatPoints >= 0,
                $"LifeOriginTalent '{definition.Id}' bonusStatPoints must be non-negative.");

            ValidateLifeOriginTalentIdList(
                repository,
                definition,
                definition.ExclusiveTalentIds,
                "exclusiveTalentIds",
                requireExistingTalent: true);
            ValidateLifeOriginTalentDeltaMap(definition, definition.AttributeChanges, "attributeChanges");
            ValidateLifeOriginTalentIdList(
                repository,
                definition,
                definition.StoryFlags,
                "storyFlags",
                requireExistingTalent: false);
            ValidateLifeOriginTalentIdList(
                repository,
                definition,
                definition.Tags,
                "tags",
                requireExistingTalent: false);
        }
    }

    private static void ValidateLifeOriginTalentIdList(
        InMemoryContentRepository repository,
        LifeOriginTalentDefinition definition,
        IReadOnlyList<string> values,
        string fieldName,
        bool requireExistingTalent)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < values.Count; index++)
        {
            var value = values[index];
            Ensure(!string.IsNullOrWhiteSpace(value),
                $"LifeOriginTalent '{definition.Id}' {fieldName}[{index}] is empty.");
            Ensure(seen.Add(value),
                $"LifeOriginTalent '{definition.Id}' {fieldName} contains duplicated value '{value}'.");
            Ensure(!requireExistingTalent || !string.Equals(value, definition.Id, StringComparison.Ordinal),
                $"LifeOriginTalent '{definition.Id}' cannot be exclusive with itself.");
            EnsureReference(!requireExistingTalent || repository.LifeOriginTalents.ContainsKey(value),
                $"LifeOriginTalent '{definition.Id}' references missing exclusive talent '{value}'.");
        }
    }

    private static void ValidateLifeOriginTalentDeltaMap(
        LifeOriginTalentDefinition definition,
        IReadOnlyDictionary<string, int> values,
        string fieldName)
    {
        foreach (var (key, value) in values)
        {
            Ensure(!string.IsNullOrWhiteSpace(key),
                $"LifeOriginTalent '{definition.Id}' {fieldName} has empty key.");
            Ensure(value != 0,
                $"LifeOriginTalent '{definition.Id}' {fieldName}.{key} has zero delta.");
        }
    }

    private static void ValidateEventEffectAction(
        EventEffectProfileDefinition profile,
        EventEffectRuleDefinition rule,
        EventEffectActionDefinition action)
    {
        Ensure(!string.IsNullOrWhiteSpace(action.Type),
            $"EventEffectProfile '{profile.Id}' rule '{rule.Source}' has empty action type.");
        Ensure(!double.IsNaN(action.Scale) && !double.IsInfinity(action.Scale),
            $"EventEffectProfile '{profile.Id}' rule '{rule.Source}' action '{action.Type}' has invalid scale.");
        ValidateEventEffectActionWhen(profile, rule, action);

        switch (action.Type)
        {
            case EventEffectActionTypes.LifeAttribute:
            case EventEffectActionTypes.StoryFlag:
            case EventEffectActionTypes.HeroStat:
                Ensure(!string.IsNullOrWhiteSpace(action.TargetId),
                    $"EventEffectProfile '{profile.Id}' rule '{rule.Source}' action '{action.Type}' requires targetId.");
                break;
            case EventEffectActionTypes.Silver:
            case EventEffectActionTypes.Gold:
            case EventEffectActionTypes.Favorability:
            case EventEffectActionTypes.Morality:
            case EventEffectActionTypes.DeathCount:
                break;
            default:
                throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, 
                    $"EventEffectProfile '{profile.Id}' rule '{rule.Source}' has unsupported action type '{action.Type}'.");
        }
    }

    private static void ValidateEventEffectActionWhen(
        EventEffectProfileDefinition profile,
        EventEffectRuleDefinition rule,
        EventEffectActionDefinition action)
    {
        var when = string.IsNullOrWhiteSpace(action.When)
            ? EventEffectActionWhen.Always
            : action.When.Trim().ToLowerInvariant();
        switch (when)
        {
            case EventEffectActionWhen.Always:
            case EventEffectActionWhen.Positive:
            case EventEffectActionWhen.Negative:
                break;
            default:
                throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, 
                    $"EventEffectProfile '{profile.Id}' rule '{rule.Source}' action '{action.Type}' has unsupported when '{action.When}'.");
        }
    }

    private static void ValidateWorldTriggers(InMemoryContentRepository repository)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var trigger in repository.WorldTriggers)
        {
            Ensure(!string.IsNullOrWhiteSpace(trigger.Id), "WorldTrigger definition has empty id.");
            Ensure(ids.Add(trigger.Id), $"WorldTrigger '{trigger.Id}' is duplicated.");
        }
    }

    private static void ValidateWorldEvents(InMemoryContentRepository repository)
    {
        foreach (var definition in repository.WorldEvents.Values)
        {
            Ensure(!string.IsNullOrWhiteSpace(definition.Id), "WorldEvent definition has empty id.");
            Ensure(!string.IsNullOrWhiteSpace(definition.Name),
                $"WorldEvent '{definition.Id}' has empty name.");
            Ensure(!string.IsNullOrWhiteSpace(definition.Description),
                $"WorldEvent '{definition.Id}' has empty description.");
            Ensure(Enum.IsDefined(definition.Trigger),
                $"WorldEvent '{definition.Id}' has unsupported trigger '{definition.Trigger}'.");
            Ensure(definition.Weight >= 0,
                $"WorldEvent '{definition.Id}' weight must be non-negative.");

            if (definition.IncludeCondition is { } include)
            {
                ValidateWorldEventCondition(include, $"WorldEvent '{definition.Id}' include");
            }

            if (definition.ExcludeCondition is { } exclude)
            {
                ValidateWorldEventCondition(exclude, $"WorldEvent '{definition.Id}' exclude");
            }

            if (definition.Branches is { Count: > 0 })
            {
                ValidateWorldEventBranches(repository, definition);
            }

            if (definition.Effects is { } effects)
            {
                ValidateWorldEventEffect(effects, $"WorldEvent '{definition.Id}' effects");
            }
        }
    }

    private static void ValidateWorldEventBranches(
        InMemoryContentRepository repository,
        EventDefinition definition)
    {
        for (var index = 0; index < definition.Branches!.Count; index++)
        {
            var branch = definition.Branches[index];
            var ownerName = $"WorldEvent '{definition.Id}' branch {index}";
            ValidateWorldEventCondition(branch.Condition, $"{ownerName} condition");
            Ensure(!string.IsNullOrWhiteSpace(branch.TargetEventId),
                $"{ownerName} has empty targetEventId.");
            EnsureReference(repository.WorldEvents.ContainsKey(branch.TargetEventId),
                $"{ownerName} references missing event '{branch.TargetEventId}'.");
        }
    }

    private static void ValidateWorldEventCondition(
        EventConditionExpression condition,
        string ownerName)
    {
        switch (condition)
        {
            case EventConditionAlways:
            case EventConditionNever:
                break;
            case EventConditionAll all:
                ValidateNestedWorldEventConditions(all.Conditions, ownerName);
                break;
            case EventConditionAny any:
                ValidateNestedWorldEventConditions(any.Conditions, ownerName);
                break;
            case EventConditionNot not:
                ValidateWorldEventCondition(not.Condition, $"{ownerName} not");
                break;
            case EventLifeAttributeCondition attribute:
                Ensure(!string.IsNullOrWhiteSpace(attribute.AttributeId),
                    $"{ownerName} has empty life attribute id.");
                Ensure(Enum.IsDefined(attribute.Operator),
                    $"{ownerName} has unsupported comparison operator '{attribute.Operator}'.");
                break;
            case EventSeenAnyCondition seen:
                ValidateWorldEventMembership(seen.EventIds, $"{ownerName} eventIds");
                break;
            case EventTraitAnyCondition trait:
                ValidateWorldEventMembership(trait.TraitIds, $"{ownerName} traitIds");
                break;
            default:
                throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, 
                    $"{ownerName} has unsupported event condition '{condition.GetType().Name}'.");
        }
    }

    private static void ValidateNestedWorldEventConditions(
        IReadOnlyList<EventConditionExpression> conditions,
        string ownerName)
    {
        Ensure(conditions.Count > 0,
            $"{ownerName} must declare at least one nested condition.");
        for (var index = 0; index < conditions.Count; index++)
        {
            ValidateWorldEventCondition(conditions[index], $"{ownerName}[{index}]");
        }
    }

    private static void ValidateWorldEventMembership(IReadOnlyList<string> ids, string ownerName)
    {
        Ensure(ids.Count > 0, $"{ownerName} must declare at least one value.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < ids.Count; index++)
        {
            var id = ids[index];
            Ensure(!string.IsNullOrWhiteSpace(id), $"{ownerName}[{index}] is empty.");
            Ensure(seen.Add(id), $"{ownerName} contains duplicated value '{id}'.");
        }
    }

    private static void ValidateWorldEventEffect(EventEffect effect, string ownerName)
    {
        ValidateWorldEventDeltaMap(effect.StatChanges, $"{ownerName}.stats");
        ValidateWorldEventDeltaMap(effect.ResourceChanges, $"{ownerName}.resources");
        ValidateWorldEventDeltaMap(effect.InventoryChanges, $"{ownerName}.inventory");
        ValidateWorldEventDeltaMap(effect.LifeAttributeChanges, $"{ownerName}.lifeAttributes");

        if (effect.SetFlagValue is not null)
        {
            Ensure(!string.IsNullOrWhiteSpace(effect.SetFlag),
                $"{ownerName}.setFlagValue requires setFlag.");
        }
    }

    private static void ValidateWorldEventDeltaMap(
        IReadOnlyDictionary<string, int>? changes,
        string ownerName)
    {
        if (changes is null)
        {
            return;
        }

        foreach (var (id, delta) in changes)
        {
            Ensure(!string.IsNullOrWhiteSpace(id), $"{ownerName} has empty key.");
            Ensure(delta != 0, $"{ownerName}.{id} has zero delta.");
        }
    }

    private static void ValidateWorldNpcBattles(InMemoryContentRepository repository)
    {
        foreach (var definition in repository.WorldNpcBattles.Values)
        {
            Ensure(!string.IsNullOrWhiteSpace(definition.NpcId), "WorldNpcBattle definition has empty npcId.");
            Ensure(!string.IsNullOrWhiteSpace(definition.BattleId),
                $"WorldNpcBattle npc '{definition.NpcId}' has empty battleId.");
            EnsureReference(repository.Battles.ContainsKey(definition.BattleId),
                $"WorldNpcBattle npc '{definition.NpcId}' references missing battle '{definition.BattleId}'.");
        }
    }

    private static void ValidateWorldNpcEncounterRules(InMemoryContentRepository repository)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rule in repository.WorldNpcEncounterRules)
        {
            Ensure(!string.IsNullOrWhiteSpace(rule.Id), "WorldNpcEncounterRule definition has empty id.");
            Ensure(ids.Add(rule.Id), $"WorldNpcEncounterRule '{rule.Id}' is duplicated.");
            Ensure(rule.MinNpcLevel >= 0, $"WorldNpcEncounterRule '{rule.Id}' minNpcLevel must be non-negative.");
            if (rule.MaxNpcLevel is { } maxLevel)
            {
                Ensure(maxLevel >= rule.MinNpcLevel,
                    $"WorldNpcEncounterRule '{rule.Id}' maxNpcLevel must be greater than or equal to minNpcLevel.");
            }

            Ensure(!string.IsNullOrWhiteSpace(rule.MapId),
                $"WorldNpcEncounterRule '{rule.Id}' has empty mapId.");
            Ensure(rule.Enemies.Count > 0,
                $"WorldNpcEncounterRule '{rule.Id}' must declare at least one enemy.");

            var occupiedPositions = new HashSet<GridPosition>();
            var field = new BattleFieldDefinition();
            var deploymentReport = BattleDeploymentRules.InspectPlayerDeploySlots(
                rule.PlayerParticipants,
                BattlePlayerTeam);
            ValidateBattleDeploymentSlots(deploymentReport, $"WorldNpcEncounterRule '{rule.Id}'");
            foreach (var participant in rule.PlayerParticipants)
            {
                ValidateBattlePosition(
                    field,
                    participant.Position,
                    occupiedPositions,
                    $"WorldNpcEncounterRule '{rule.Id}' player participant");
                Ensure(participant.CharacterId is null,
                    $"WorldNpcEncounterRule '{rule.Id}' player participant cannot declare characterId.");
                Ensure(participant.PartyIndex is not null,
                    $"WorldNpcEncounterRule '{rule.Id}' player participant must declare partyIndex.");
            }

            foreach (var enemy in rule.Enemies)
            {
                ValidateBattlePosition(
                    field,
                    enemy.Position,
                    occupiedPositions,
                    $"WorldNpcEncounterRule '{rule.Id}' enemy");
                Ensure(enemy.Tier >= 0,
                    $"WorldNpcEncounterRule '{rule.Id}' enemy tier must be non-negative.");
                Ensure(enemy.Boss || enemy.Tier <= 3,
                    $"WorldNpcEncounterRule '{rule.Id}' non-boss enemy tier must be between 0 and 3.");
                Ensure(enemy.Team is 1 or 2,
                    $"WorldNpcEncounterRule '{rule.Id}' enemy team '{enemy.Team}' is unsupported.");
            }
        }
    }

    private static void ValidateWorldZones(InMemoryContentRepository repository)
    {
        foreach (var zone in repository.WorldZones.Values)
        {
            Ensure(!string.IsNullOrWhiteSpace(zone.Id), "WorldZone definition has empty id.");
            Ensure(!string.IsNullOrWhiteSpace(zone.Name), $"WorldZone '{zone.Id}' has empty name.");
            Ensure(Enum.IsDefined(zone.Type), $"WorldZone '{zone.Id}' has unsupported type '{zone.Type}'.");
            Ensure(zone.Tier >= 0, $"WorldZone '{zone.Id}' tier must be non-negative.");

            var connects = new HashSet<string>(StringComparer.Ordinal);
            for (var index = 0; index < zone.Connects.Count; index++)
            {
                var targetZoneId = zone.Connects[index];
                Ensure(!string.IsNullOrWhiteSpace(targetZoneId),
                    $"WorldZone '{zone.Id}' connect {index} is empty.");
                Ensure(connects.Add(targetZoneId),
                    $"WorldZone '{zone.Id}' has duplicated connect '{targetZoneId}'.");
                EnsureReference(repository.WorldZones.ContainsKey(targetZoneId),
                    $"WorldZone '{zone.Id}' references missing connected zone '{targetZoneId}'.");
            }
        }
    }

    private static void ValidateWorldNpcs(InMemoryContentRepository repository)
    {
        foreach (var npc in repository.WorldNpcs.Values)
        {
            Ensure(!string.IsNullOrWhiteSpace(npc.Id), "WorldNpc definition has empty id.");
            Ensure(!string.IsNullOrWhiteSpace(npc.Name), $"WorldNpc '{npc.Id}' has empty name.");
            Ensure(!string.IsNullOrWhiteSpace(npc.ZoneId), $"WorldNpc '{npc.Id}' has empty zoneId.");
            EnsureReference(repository.WorldZones.ContainsKey(npc.ZoneId),
                $"WorldNpc '{npc.Id}' references missing zone '{npc.ZoneId}'.");
            Ensure(npc.Level >= 0, $"WorldNpc '{npc.Id}' level must be non-negative.");
        }
    }

    private static void ValidateMudRooms(InMemoryContentRepository repository)
    {
        foreach (var room in repository.MudRooms.Values)
        {
            Ensure(!string.IsNullOrWhiteSpace(room.Id), "MudRoom definition has empty id.");
            Ensure(!string.IsNullOrWhiteSpace(room.Name), $"MudRoom '{room.Id}' has empty name.");

            var exitDirections = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var exit in room.Exits)
            {
                Ensure(!string.IsNullOrWhiteSpace(exit.Direction), $"MudRoom '{room.Id}' has exit with empty direction.");
                Ensure(exitDirections.Add(exit.Direction.Trim()),
                    $"MudRoom '{room.Id}' has duplicated exit direction '{exit.Direction}'.");
                Ensure(!string.IsNullOrWhiteSpace(exit.TargetRoomId),
                    $"MudRoom '{room.Id}' exit '{exit.Direction}' has empty targetRoomId.");
                EnsureReference(repository.MudRooms.ContainsKey(exit.TargetRoomId),
                    $"MudRoom '{room.Id}' exit '{exit.Direction}' references missing room '{exit.TargetRoomId}'.");
                ValidateMudAliases(exit.Aliases, $"MudRoom '{room.Id}' exit '{exit.Direction}'");
				for (var index = 0; index < exit.Conditions.Count; index++)
				{
					ValidateMudActionCondition(
						repository,
						exit.Conditions[index],
						$"MudRoom '{room.Id}' exit '{exit.Direction}' condition {index}");
				}
            }

            var interactableIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var interactable in room.Interactables)
            {
                ValidateMudInteractable(repository, room, interactable, interactableIds);
            }
        }
    }

    private static void ValidateMudInteractable(
        InMemoryContentRepository repository,
        MudRoomDefinition room,
        MudInteractableDefinition interactable,
        ISet<string> interactableIds)
    {
        Ensure(!string.IsNullOrWhiteSpace(interactable.Id), $"MudRoom '{room.Id}' has interactable with empty id.");
        Ensure(interactableIds.Add(interactable.Id),
            $"MudRoom '{room.Id}' has duplicated interactable '{interactable.Id}'.");
        Ensure(!string.IsNullOrWhiteSpace(interactable.Name),
            $"MudRoom '{room.Id}' interactable '{interactable.Id}' has empty name.");
        Ensure(!string.IsNullOrWhiteSpace(interactable.Command),
            $"MudRoom '{room.Id}' interactable '{interactable.Id}' has empty command.");
        ValidateMudAliases(interactable.Aliases, $"MudRoom '{room.Id}' interactable '{interactable.Id}'");
        ValidateInteractionExecutionPolicy(
            interactable.Execution,
            $"MudRoom '{room.Id}' interactable '{interactable.Id}' execution");

        Ensure(interactable.Flow is not null || interactable.Effects.Count > 0,
            $"MudRoom '{room.Id}' interactable '{interactable.Id}' must declare flow or effects.");
        if (interactable.Flow is not null)
        {
            ValidateInteractionFlowReference(
                repository,
                interactable.Flow,
                $"MudRoom '{room.Id}' interactable '{interactable.Id}' flow");
        }

        for (var index = 0; index < interactable.Conditions.Count; index++)
        {
            ValidateMudActionCondition(
                repository,
                interactable.Conditions[index],
                $"MudRoom '{room.Id}' interactable '{interactable.Id}' condition {index}");
        }

        for (var index = 0; index < interactable.Effects.Count; index++)
        {
            ValidateMudActionEffect(
                repository,
                interactable.Effects[index],
                $"MudRoom '{room.Id}' interactable '{interactable.Id}' effect {index}");
        }
    }

    private static void ValidateInteractionExecutionPolicy(
        InteractionExecutionPolicyDefinition execution,
        string ownerName)
    {
        ArgumentNullException.ThrowIfNull(execution);

        Ensure(execution.MaxExecutions >= 0, $"{ownerName} maxExecutions must be non-negative.");
        Ensure(execution.CooldownTimeSlots >= 0, $"{ownerName} cooldownTimeSlots must be non-negative.");
        Ensure(execution.CooldownDays >= 0, $"{ownerName} cooldownDays must be non-negative.");
        ValidateInteractionExecutionBehavior(
            execution.ExhaustedBehavior,
            $"{ownerName} exhaustedBehavior");
        ValidateInteractionExecutionBehavior(
            execution.CooldownBehavior,
            $"{ownerName} cooldownBehavior");

        if (execution.ExhaustedMessage is not null)
        {
            Ensure(!string.IsNullOrWhiteSpace(execution.ExhaustedMessage),
                $"{ownerName} exhaustedMessage is empty.");
        }

        if (execution.CooldownMessage is not null)
        {
            Ensure(!string.IsNullOrWhiteSpace(execution.CooldownMessage),
                $"{ownerName} cooldownMessage is empty.");
        }
    }

    private static void ValidateInteractionExecutionBehavior(
        string behavior,
        string ownerName)
    {
        Ensure(!string.IsNullOrWhiteSpace(behavior), $"{ownerName} is empty.");
        var normalized = NormalizeRuleType(behavior);
        Ensure(
            string.Equals(normalized, InteractionExecutionBehaviors.Disable, StringComparison.Ordinal) ||
            string.Equals(normalized, InteractionExecutionBehaviors.Hide, StringComparison.Ordinal),
            $"{ownerName} has unsupported behavior '{behavior}'.");
    }

    private static void ValidateMudActionCondition(
        InMemoryContentRepository repository,
        MudActionConditionDefinition condition,
        string ownerName)
    {
        Ensure(!string.IsNullOrWhiteSpace(condition.Type), $"{ownerName} has empty type.");
        if (condition.Message is not null)
        {
            Ensure(!string.IsNullOrWhiteSpace(condition.Message), $"{ownerName} has empty message.");
        }

        switch (NormalizeRuleType(condition.Type))
        {
            case MudActionConditionTypes.HasStoryFlag:
            case MudActionConditionTypes.MissingStoryFlag:
                Ensure(!string.IsNullOrWhiteSpace(condition.TargetId), $"{ownerName} requires targetId.");
                break;
            case MudActionConditionTypes.HasItem:
                Ensure(!string.IsNullOrWhiteSpace(condition.TargetId), $"{ownerName} requires targetId.");
                EnsureReference(repository.Items.ContainsKey(condition.TargetId),
                    $"{ownerName} references missing item '{condition.TargetId}'.");
                Ensure(condition.Quantity > 0, $"{ownerName} quantity must be positive.");
                break;
            case MudActionConditionTypes.HasSilver:
            case MudActionConditionTypes.HasGold:
                Ensure(condition.Amount > 0, $"{ownerName} amount must be positive.");
                break;
            case MudActionConditionTypes.TimeSlot:
                Ensure(condition.TimeSlots.Count > 0, $"{ownerName} must declare at least one time slot.");
                foreach (var timeSlot in condition.TimeSlots)
                {
                    Ensure(Enum.IsDefined(timeSlot), $"{ownerName} has unsupported time slot '{timeSlot}'.");
                }

                break;
            default:
                throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, $"{ownerName} has unsupported type '{condition.Type}'.");
        }
    }

    private static void ValidateMudActionEffect(
        InMemoryContentRepository repository,
        MudActionEffectDefinition effect,
        string ownerName)
    {
        Ensure(!string.IsNullOrWhiteSpace(effect.Type), $"{ownerName} has empty type.");
        switch (NormalizeRuleType(effect.Type))
        {
			case MudActionEffectTypes.Text:
				Ensure(!string.IsNullOrWhiteSpace(effect.Text), $"{ownerName} requires text.");
				break;
            case MudActionEffectTypes.AdvanceTime:
                Ensure(effect.TimeSlots >= 0, $"{ownerName} timeSlots must be non-negative.");
                Ensure(effect.Days >= 0, $"{ownerName} days must be non-negative.");
                Ensure(effect.TimeSlots > 0 || effect.Days > 0,
                    $"{ownerName} must advance at least one time slot or day.");
                break;
            case MudActionEffectTypes.AddItem:
            case MudActionEffectTypes.RemoveItem:
                Ensure(!string.IsNullOrWhiteSpace(effect.TargetId), $"{ownerName} requires targetId.");
                EnsureReference(repository.Items.ContainsKey(effect.TargetId),
                    $"{ownerName} references missing item '{effect.TargetId}'.");
                Ensure(effect.Quantity > 0, $"{ownerName} quantity must be positive.");
                break;
            case MudActionEffectTypes.AddSilver:
            case MudActionEffectTypes.SpendSilver:
            case MudActionEffectTypes.AddGold:
            case MudActionEffectTypes.SpendGold:
                Ensure(effect.Amount > 0, $"{ownerName} amount must be positive.");
                break;
            case MudActionEffectTypes.SetStoryFlag:
            case MudActionEffectTypes.ClearStoryFlag:
                Ensure(!string.IsNullOrWhiteSpace(effect.TargetId), $"{ownerName} requires targetId.");
                break;
            case MudActionEffectTypes.Journal:
                Ensure(!string.IsNullOrWhiteSpace(effect.Text), $"{ownerName} requires text.");
                break;
            default:
                throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, $"{ownerName} has unsupported type '{effect.Type}'.");
        }
    }

    private static string NormalizeRuleType(string type) =>
        string.IsNullOrWhiteSpace(type)
            ? ""
            : type.Trim().ToLowerInvariant();

    private static void ValidateMudAliases(IReadOnlyList<string> aliases, string ownerName)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var alias in aliases)
        {
            Ensure(!string.IsNullOrWhiteSpace(alias), $"{ownerName} has empty alias.");
            Ensure(seen.Add(alias.Trim()), $"{ownerName} has duplicated alias '{alias}'.");
        }
    }

    private static void ValidateWorldviews(InMemoryContentRepository repository)
    {
        if (repository.WorldviewRepository is null)
        {
            return;
        }

        Ensure(!string.IsNullOrWhiteSpace(repository.WorldviewRepository.ActiveWorldviewId),
            "Worldview catalog has empty activeWorldview.");
        EnsureReference(repository.WorldviewRepository.Worldviews.ContainsKey(repository.WorldviewRepository.ActiveWorldviewId),
            $"Worldview catalog activeWorldview '{repository.WorldviewRepository.ActiveWorldviewId}' does not exist.");

        foreach (var (key, worldview) in repository.WorldviewRepository.Worldviews)
        {
            Ensure(!string.IsNullOrWhiteSpace(key), "Worldview catalog has empty worldview key.");
            Ensure(!string.IsNullOrWhiteSpace(worldview.Id), $"Worldview '{key}' has empty id.");
            Ensure(string.Equals(key, worldview.Id, StringComparison.Ordinal),
                $"Worldview key '{key}' does not match id '{worldview.Id}'.");
            Ensure(!string.IsNullOrWhiteSpace(worldview.Name), $"Worldview '{worldview.Id}' has empty name.");
            Ensure(!string.IsNullOrWhiteSpace(worldview.Genre), $"Worldview '{worldview.Id}' has empty genre.");
            ValidateWorldviewFeatures(worldview);
            ValidateWorldviewTerms(worldview);
            ValidateWorldviewSettings(worldview);
            ValidateWorldviewWorldData(worldview);
        }
    }

    private static void ValidateWorldviewFeatures(WorldviewDefinition worldview)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var featureId in worldview.Features)
        {
            Ensure(!string.IsNullOrWhiteSpace(featureId),
                $"Worldview '{worldview.Id}' has empty feature id.");
            Ensure(ids.Add(featureId),
                $"Worldview '{worldview.Id}' has duplicated feature '{featureId}'.");
        }
    }

    private static void ValidateWorldviewTerms(WorldviewDefinition worldview)
    {
        foreach (var (termId, value) in worldview.Terms)
        {
            Ensure(!string.IsNullOrWhiteSpace(termId),
                $"Worldview '{worldview.Id}' has empty term id.");
            Ensure(!string.IsNullOrWhiteSpace(value),
                $"Worldview '{worldview.Id}' term '{termId}' has empty value.");
        }
    }

    private static void ValidateWorldviewSettings(WorldviewDefinition worldview)
    {
        foreach (var (settingId, value) in worldview.Settings)
        {
            Ensure(!string.IsNullOrWhiteSpace(settingId),
                $"Worldview '{worldview.Id}' has empty setting id.");
            Ensure(!string.IsNullOrWhiteSpace(value),
                $"Worldview '{worldview.Id}' setting '{settingId}' has empty value.");
        }
    }

    private static void ValidateWorldviewWorldData(WorldviewDefinition worldview)
    {
        var worldData = worldview.WorldData;
        ValidateOptionalRelativePath(worldview, "worldData.directory", worldData.Directory);
        ValidateOptionalRelativePath(worldview, "worldData.zones", worldData.Zones);
        ValidateOptionalRelativePath(worldview, "worldData.npcs", worldData.Npcs);
        ValidateOptionalRelativePath(worldview, "worldData.events", worldData.Events);
    }

    private static void ValidateOptionalRelativePath(WorldviewDefinition worldview, string fieldName, string? value)
    {
        if (value is null)
        {
            return;
        }

        Ensure(!string.IsNullOrWhiteSpace(value),
            $"Worldview '{worldview.Id}' {fieldName} is empty.");
        Ensure(!value.Contains('\\'),
            $"Worldview '{worldview.Id}' {fieldName} must use '/' as path separator.");
        Ensure(!value.Contains("..", StringComparison.Ordinal),
            $"Worldview '{worldview.Id}' {fieldName} cannot contain '..'.");
    }

    private static void ValidateCharacters(InMemoryContentRepository repository)
    {
        foreach (var character in repository.Characters.Values)
        {
            Ensure(character.InternalSkills.Count(skill => skill.Equipped) <= 1,
                $"Character '{character.Id}' has more than one equipped internal skill.");
            ValidateInitialSkillLevels(character.Id, "external", character.ExternalSkills.Select(skill => (skill.Id, skill.Level, skill.MaxLevel)));
            ValidateInitialSkillLevels(character.Id, "internal", character.InternalSkills.Select(skill => (skill.Id, skill.Level, skill.MaxLevel)));
            ValidateCharacterAppearance(character);
        }

    }

    private static void ValidateCharacterAppearance(CharacterDefinition character)
    {
        if (character.Appearance is not { } appearance)
        {
            return;
        }

        ValidateOptionalAppearanceId(character.Id, "portrait", appearance.Portrait);
        ValidateOptionalAppearanceId(character.Id, "dialogueBust", appearance.DialogueBust);
    }

    private static void ValidateOptionalAppearanceId(string characterId, string field, string? value)
    {
        if (value is null)
        {
            return;
        }

        Ensure(!string.IsNullOrWhiteSpace(value),
            $"Character '{characterId}' appearance {field} is empty.");
    }

    private static void ValidateInitialSkillLevels(
        string characterId,
        string kind,
        IEnumerable<(string Id, int Level, int? MaxLevel)> skills)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var skill in skills)
        {
            Ensure(ids.Add(skill.Id), $"Character '{characterId}' has duplicate {kind} skill '{skill.Id}'.");
            Ensure(skill.Level >= 1,
                $"Character '{characterId}' {kind} skill '{skill.Id}' has invalid level '{skill.Level}'.");
            if (skill.MaxLevel is not { } maxLevel)
            {
                continue;
            }

            Ensure(maxLevel >= 1,
                $"Character '{characterId}' {kind} skill '{skill.Id}' has invalid maxLevel '{maxLevel}'.");
        }
    }

    private static void ValidateEquipmentRandomAffixTables(InMemoryContentRepository repository)
    {
        foreach (var table in repository.EquipmentRandomAffixTables)
        {
            Ensure(table.MinItemLevel > 0,
                "Equipment random affix table minItemLevel must be positive.");
            Ensure(table.MaxItemLevel >= table.MinItemLevel,
                $"Equipment random affix table level range '{table.MinItemLevel}-{table.MaxItemLevel}' is invalid.");
            Ensure(table.Options.Count > 0,
                $"Equipment random affix table level range '{table.MinItemLevel}-{table.MaxItemLevel}' has no options.");

            foreach (var option in table.Options)
            {
                Ensure(option.Weight > 0,
                    $"Equipment random affix option '{option.Kind}' must have positive weight.");

                if (option.Kind == EquipmentRandomAffixKind.Talent)
                {
                    Ensure(option.Pool.Count > 0,
                        "Equipment random affix talent option must have a non-empty pool.");
                    foreach (var talentId in option.Pool)
                    {
                        EnsureReference(repository.Talents.ContainsKey(talentId),
                            $"Equipment random affix talent '{talentId}' does not exist.");
                    }
                }

                if (option.Kind == EquipmentRandomAffixKind.WeaponBonus)
                {
                    Ensure(option.WeaponType is not null,
                        "Equipment random affix weapon bonus option must declare weaponType.");
                    Ensure(option.Ranges.Count > 0,
                        "Equipment random affix weapon bonus option must declare at least one range.");
                }
            }
        }
    }

    private static void ValidateSpecialSkills(InMemoryContentRepository repository)
    {
        foreach (var skill in repository.SpecialSkills.Values)
        {
            ValidateSpecialSkillSpeech(skill, repository);

            foreach (var effect in skill.Effects ?? [])
            {
                switch (effect)
                {
                    case ModifyDamageBattleHookEffectDefinition:
                    case ModifyDamageContextBattleHookEffectDefinition:
                    case ModifyMpCostBattleHookEffectDefinition:
                    case StrengthenContextBuffBattleHookEffectDefinition:
                    case CancelHitBattleHookEffectDefinition:
                    case SetHitSuccessBattleHookEffectDefinition:
                        throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, 
                            $"SpecialSkill '{skill.Id}' uses unsupported hook-only effect '{effect.GetType().Name}'.");
                    default:
                        ValidateSharedBattleEffect(effect, $"SpecialSkill '{skill.Id}'", repository);
                        break;
                }
            }
        }
    }

    private static void ValidateSpecialSkillSpeech(
        SpecialSkillDefinition skill,
        InMemoryContentRepository repository)
    {
        if (skill.Speech is null)
        {
            return;
        }

        ValidateBattleSpeech(skill.Speech, $"SpecialSkill '{skill.Id}'");
        Ensure(skill.Speech.Speaker == BattleSpeechSpeaker.Owner,
            $"SpecialSkill '{skill.Id}' speech speaker must be owner.");
    }

    private static void ValidateSkillTaxonomy(InMemoryContentRepository repository)
    {
        if (repository.CultivationRepository is not { } cultRepo)
        {
            return;
        }

        foreach (var skill in repository.ExternalSkills.Values)
        {
            ValidateSkillPath(skill.PathId, $"ExternalSkill '{skill.Id}'", cultRepo);
            foreach (var form in skill.FormSkills)
            {
                ValidateSkillPath(form.PathId, $"FormSkill '{form.Id}'", cultRepo);
            }
        }

        foreach (var skill in repository.InternalSkills.Values)
        {
            ValidateSkillPath(skill.PathId, $"InternalSkill '{skill.Id}'", cultRepo);
            foreach (var form in skill.FormSkills)
            {
                ValidateSkillPath(form.PathId, $"FormSkill '{form.Id}'", cultRepo);
            }
        }

        foreach (var skill in repository.SpecialSkills.Values)
        {
            ValidateSkillPath(skill.PathId, $"SpecialSkill '{skill.Id}'", cultRepo);
        }
    }

    private static void ValidateSkillPath(string? pathId, string ownerName, ICultivationRepository cultRepo)
    {
        if (pathId is null)
        {
            return;
        }

        EnsureReference(cultRepo.TryGetPath(pathId, out _),
            $"{ownerName} references unknown cultivation path '{pathId}'.");
    }

    private static void ValidateBattles(InMemoryContentRepository repository)
    {
        foreach (var battle in repository.Battles.Values)
        {
            ValidateBattleField(battle.Field, $"Battle '{battle.Id}' field");
            var requiredCharacterIds = ValidateRequiredCharacterIds(
                repository,
                battle.RequiredCharacterIds,
                $"Battle '{battle.Id}'");
            var deploySlotCount = CountPlayerDeploySlots(battle);
            Ensure(deploySlotCount <= 0 || requiredCharacterIds.Count <= deploySlotCount,
                $"Battle '{battle.Id}' requires {requiredCharacterIds.Count} characters but only has {deploySlotCount} player deployment slots.");

            var occupiedPositions = new HashSet<GridPosition>();
            var explicitUnitIds = new HashSet<string>(StringComparer.Ordinal);
            var referencedCharacterIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var participant in battle.Participants)
            {
                if (!string.IsNullOrWhiteSpace(participant.CharacterId))
                {
                    var characterId = participant.CharacterId.Trim();
                    EnsureReference(repository.Characters.ContainsKey(characterId),
                        $"Battle '{battle.Id}' participant references missing character '{characterId}'.");
                    referencedCharacterIds.Add(characterId);
                }

                ValidateBattleAiProfileReference(
                    repository,
                    participant.AiProfileId,
                    $"Battle '{battle.Id}' participant");
                ValidateBattleUnitId(
                    participant.UnitId,
                    explicitUnitIds,
                    $"Battle '{battle.Id}' participant");
                ValidateBattlePosition(
                    battle.Field,
                    participant.Position,
                    occupiedPositions,
                    $"Battle '{battle.Id}' participant");
            }

            foreach (var participant in battle.RandomParticipants)
            {
                ValidateBattleAiProfileReference(
                    repository,
                    participant.AiProfileId,
                    $"Battle '{battle.Id}' random participant");
                ValidateBattleUnitId(
                    participant.UnitId,
                    explicitUnitIds,
                    $"Battle '{battle.Id}' random participant");
                ValidateBattlePosition(
                    battle.Field,
                    participant.Position,
                    occupiedPositions,
                    $"Battle '{battle.Id}' random participant");

                Ensure(participant.Tier >= 0,
                    $"Battle '{battle.Id}' random participant tier '{participant.Tier}' must be non-negative.");
                Ensure(participant.Boss || participant.Tier <= 3,
                    $"Battle '{battle.Id}' non-boss random participant tier '{participant.Tier}' must be between 0 and 3.");
                Ensure(participant.Team is 1 or 2,
                    $"Battle '{battle.Id}' random participant team '{participant.Team}' is unsupported.");
            }

            ValidateBattleCompletion(
                repository,
                battle.Completion,
                battle.Field,
                explicitUnitIds,
                referencedCharacterIds,
                $"Battle '{battle.Id}' completion");

            ValidateBattleObjects(
                repository,
                battle.Field,
                occupiedPositions,
                $"Battle '{battle.Id}' field");
            ValidateBattleFieldTriggers(
                repository,
                battle.Field,
                $"Battle '{battle.Id}' field");
            ValidateBattleReactions(
                repository,
                battle.Reactions,
                $"Battle '{battle.Id}' reactions");
            ValidateBattleChains(
                repository,
                battle.Chains,
                $"Battle '{battle.Id}' chains");
        }
    }

    private static void ValidateBattleAiProfiles(InMemoryContentRepository repository)
    {
        EnsureReference(repository.BattleAiProfiles.ContainsKey(BattleAiProfileIds.Default),
            $"BattleAiProfile '{BattleAiProfileIds.Default}' is required.");
        foreach (var profile in repository.BattleAiProfiles.Values)
        {
            Ensure(!string.IsNullOrWhiteSpace(profile.Id), "BattleAiProfile definition has empty id.");
            Ensure(profile.ScoreWeights.LowHpThreshold >= 0d && profile.ScoreWeights.LowHpThreshold <= 1d,
                $"BattleAiProfile '{profile.Id}' lowHpThreshold must be between 0 and 1.");
            ValidateFinite(profile.ScoreWeights.EnemyDamage, profile.Id, nameof(profile.ScoreWeights.EnemyDamage));
            ValidateFinite(profile.ScoreWeights.AllyDamage, profile.Id, nameof(profile.ScoreWeights.AllyDamage));
            ValidateFinite(profile.ScoreWeights.EnemyKill, profile.Id, nameof(profile.ScoreWeights.EnemyKill));
            ValidateFinite(profile.ScoreWeights.AllyKill, profile.Id, nameof(profile.ScoreWeights.AllyKill));
            ValidateFinite(profile.ScoreWeights.ExtraEnemyHit, profile.Id, nameof(profile.ScoreWeights.ExtraEnemyHit));
            ValidateFinite(profile.ScoreWeights.RestRecovery, profile.Id, nameof(profile.ScoreWeights.RestRecovery));
            ValidateFinite(profile.ScoreWeights.RestWhenLowHp, profile.Id, nameof(profile.ScoreWeights.RestWhenLowHp));
            ValidateFinite(profile.ScoreWeights.RestWhenHealthy, profile.Id, nameof(profile.ScoreWeights.RestWhenHealthy));
            ValidateFinite(profile.ScoreWeights.Wait, profile.Id, nameof(profile.ScoreWeights.Wait));
            ValidateFinite(profile.ScoreWeights.Guard, profile.Id, nameof(profile.ScoreWeights.Guard));
            ValidateFinite(profile.ScoreWeights.GuardWhenLowHp, profile.Id, nameof(profile.ScoreWeights.GuardWhenLowHp));
            ValidateFinite(profile.ScoreWeights.Reaction, profile.Id, nameof(profile.ScoreWeights.Reaction));
            ValidateFinite(profile.ScoreWeights.BattleObjectInteract, profile.Id, nameof(profile.ScoreWeights.BattleObjectInteract));
            ValidateFinite(profile.ScoreWeights.LowHpDistance, profile.Id, nameof(profile.ScoreWeights.LowHpDistance));
            ValidateFinite(profile.ScoreWeights.HealthyDistance, profile.Id, nameof(profile.ScoreWeights.HealthyDistance));
        }
    }

    private static void ValidateFinite(double value, string profileId, string fieldName)
    {
        Ensure(!double.IsNaN(value) && !double.IsInfinity(value),
            $"BattleAiProfile '{profileId}' scoreWeights.{fieldName} must be finite.");
    }

    private static void ValidateBattleAiProfileReference(
        InMemoryContentRepository repository,
        string? aiProfileId,
        string ownerName)
    {
        if (string.IsNullOrWhiteSpace(aiProfileId))
        {
            return;
        }

        EnsureReference(repository.BattleAiProfiles.ContainsKey(aiProfileId.Trim()),
            $"{ownerName} references missing battle AI profile '{aiProfileId}'.");
    }

    private static void ValidateBattleField(BattleFieldDefinition field, string ownerName)
    {
        Ensure(field.Width > 0, $"{ownerName} width must be positive.");
        Ensure(field.Height > 0, $"{ownerName} height must be positive.");
        // 枚举型描述符（网格拓扑）是取值校验，不是跨定义引用完整性 —— 用泛化校验码。
        Ensure(BattleGridTopologyCatalog.TryGetDescriptor(field.Topology, out var topologyDescriptor),
            $"{ownerName} topology '{field.Topology}' is unsupported.");
        Ensure(topologyDescriptor.IsImplemented,
            $"{ownerName} topology '{field.Topology}' is not implemented yet.");
        Ensure(field.Movement.DefaultMoveCost > 0,
            $"{ownerName} movement.defaultMoveCost must be positive.");
        Ensure(field.Movement.EnemyZoneOfControlExtraCost >= 0,
            $"{ownerName} movement.enemyZoneOfControlExtraCost must be non-negative.");

        var blockedPositions = new HashSet<GridPosition>();
        foreach (var position in field.Blocked)
        {
            ValidateBattlePositionInBounds(field, position, $"{ownerName} blocked cell");
            Ensure(blockedPositions.Add(position),
                $"{ownerName} blocked cell position ({position.X}, {position.Y}) is duplicated.");
        }

        var cellPositions = new HashSet<GridPosition>();
        foreach (var cell in field.Cells)
        {
            ValidateBattlePositionInBounds(field, cell.Position, $"{ownerName} cell");
            Ensure(cellPositions.Add(cell.Position),
                $"{ownerName} cell position ({cell.Position.X}, {cell.Position.Y}) is duplicated.");
            Ensure(cell.MoveCost is null or > 0,
                $"{ownerName} cell position ({cell.Position.X}, {cell.Position.Y}) moveCost must be positive when specified.");

            var tags = new HashSet<string>(StringComparer.Ordinal);
            for (var index = 0; index < cell.Tags.Count; index++)
            {
                var tag = cell.Tags[index];
                Ensure(!string.IsNullOrWhiteSpace(tag),
                    $"{ownerName} cell position ({cell.Position.X}, {cell.Position.Y}) tags[{index}] is empty.");
                Ensure(tags.Add(tag.Trim()),
                    $"{ownerName} cell position ({cell.Position.X}, {cell.Position.Y}) has duplicated tag '{tag}'.");
            }
        }
    }

    private static void ValidateBattleObjects(
        InMemoryContentRepository repository,
        BattleFieldDefinition field,
        ISet<GridPosition> occupiedPositions,
        string ownerName)
    {
        var objectIds = new HashSet<string>(StringComparer.Ordinal);
        var blockingPositions = new HashSet<GridPosition>(occupiedPositions);
        for (var index = 0; index < field.Objects.Count; index++)
        {
            var battleObject = field.Objects[index];
            var objectName = $"{ownerName} objects[{index}]";
            Ensure(!string.IsNullOrWhiteSpace(battleObject.Id), $"{objectName} has empty id.");
            Ensure(objectIds.Add(battleObject.Id.Trim()),
                $"{objectName} id '{battleObject.Id}' duplicates another battle object id.");
            ValidateBattlePositionInBounds(field, battleObject.Position, objectName);
            Ensure(IsBattleFieldCellWalkable(field, battleObject.Position),
                $"{objectName} position ({battleObject.Position.X}, {battleObject.Position.Y}) is not walkable.");
            Ensure(battleObject.InteractionRange >= 0,
                $"{objectName} interactionRange must be non-negative.");
            Ensure(!battleObject.Interactable || battleObject.InteractionRange > 0 || !battleObject.BlocksMovement,
                $"{objectName} cannot be both blocking and self-only interactable.");

            var tags = new HashSet<string>(StringComparer.Ordinal);
            for (var tagIndex = 0; tagIndex < battleObject.Tags.Count; tagIndex++)
            {
                var tag = battleObject.Tags[tagIndex];
                Ensure(!string.IsNullOrWhiteSpace(tag), $"{objectName} tags[{tagIndex}] is empty.");
                Ensure(tags.Add(tag.Trim()), $"{objectName} has duplicated tag '{tag}'.");
            }

            for (var effectIndex = 0; effectIndex < battleObject.Effects.Count; effectIndex++)
            {
                ValidateBattleFieldObjectEffect(
                    battleObject.Effects[effectIndex],
                    $"{objectName} effects[{effectIndex}]",
                    repository);
            }

            if (battleObject.BlocksMovement)
            {
                Ensure(blockingPositions.Add(battleObject.Position),
                    $"{objectName} position ({battleObject.Position.X}, {battleObject.Position.Y}) overlaps another blocking occupant.");
            }
        }
    }

    private static void ValidateBattleFieldObjectEffect(
        BattleEffectDefinition effect,
        string ownerName,
        InMemoryContentRepository repository)
    {
        switch (effect)
        {
            case CancelHitBattleHookEffectDefinition:
            case SetHitSuccessBattleHookEffectDefinition:
            case ModifyDamageBattleHookEffectDefinition:
            case ModifyDamageContextBattleHookEffectDefinition:
            case ModifyMpCostBattleHookEffectDefinition:
            case StrengthenContextBuffBattleHookEffectDefinition:
                throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, 
                    $"{ownerName} uses unsupported hook-only effect '{effect.GetType().Name}'.");
            default:
                ValidateSharedBattleEffect(effect, ownerName, repository);
                break;
        }
    }

    private static void ValidateBattleFieldTriggers(
        InMemoryContentRepository repository,
        BattleFieldDefinition field,
        string ownerName)
    {
        var triggerIds = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < field.Triggers.Count; index++)
        {
            var trigger = field.Triggers[index];
            var triggerName = $"{ownerName} triggers[{index}]";
            Ensure(!string.IsNullOrWhiteSpace(trigger.Id), $"{triggerName} has empty id.");
            Ensure(triggerIds.Add(trigger.Id.Trim()),
                $"{triggerName} id '{trigger.Id}' duplicates another battle trigger id.");
            Ensure(BattleFieldTriggerTimings.IsKnown(trigger.Timing),
                $"{triggerName} timing '{trigger.Timing}' is unsupported.");
            Ensure(trigger.Radius >= 0, $"{triggerName} radius must be non-negative.");
            Ensure(trigger.Team is null or > 0, $"{triggerName} team must be positive when specified.");
            Ensure(trigger.Effects.Count > 0, $"{triggerName} must declare at least one effect.");

            if (trigger.Position is { } position)
            {
                ValidateBattlePositionInBounds(field, position, $"{triggerName} position");
                Ensure(IsBattleFieldCellWalkable(field, position),
                    $"{triggerName} position ({position.X}, {position.Y}) is not walkable.");
            }

            var tags = new HashSet<string>(StringComparer.Ordinal);
            for (var tagIndex = 0; tagIndex < trigger.Tags.Count; tagIndex++)
            {
                var tag = trigger.Tags[tagIndex];
                Ensure(!string.IsNullOrWhiteSpace(tag), $"{triggerName} tags[{tagIndex}] is empty.");
                Ensure(tags.Add(tag.Trim()), $"{triggerName} has duplicated tag '{tag}'.");
            }

            for (var effectIndex = 0; effectIndex < trigger.Effects.Count; effectIndex++)
            {
                ValidateBattleFieldObjectEffect(
                    trigger.Effects[effectIndex],
                    $"{triggerName} effects[{effectIndex}]",
                    repository);
            }
        }
    }

    private static void ValidateBattleReactions(
        InMemoryContentRepository repository,
        IReadOnlyList<BattleReactionDefinition> reactions,
        string ownerName)
    {
        var reactionIds = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < reactions.Count; index++)
        {
            var reaction = reactions[index];
            var reactionName = $"{ownerName}[{index}]";
            Ensure(!string.IsNullOrWhiteSpace(reaction.Id), $"{reactionName} has empty id.");
            Ensure(reactionIds.Add(reaction.Id.Trim()),
                $"{reactionName} id '{reaction.Id}' duplicates another battle reaction id.");
            Ensure(BattleReactionTimings.IsKnown(reaction.Timing),
                $"{reactionName} timing '{reaction.Timing}' is unsupported.");
            Ensure(reaction.Chance is >= 0 and <= 100,
                $"{reactionName} chance must be between 0 and 100.");
            Ensure(reaction.MaxTriggersPerBattle >= -1,
                $"{reactionName} maxTriggersPerBattle must be -1 or greater.");
            Ensure(reaction.RequiredTeam is null or > 0,
                $"{reactionName} requiredTeam must be positive when specified.");
            Ensure(reaction.MaxDistance is null or >= 0,
                $"{reactionName} maxDistance must be non-negative when specified.");
            Ensure(reaction.Effects.Count > 0,
                $"{reactionName} must declare at least one effect.");

            for (var effectIndex = 0; effectIndex < reaction.Effects.Count; effectIndex++)
            {
                ValidateBattleReactionEffect(
                    reaction.Effects[effectIndex],
                    $"{reactionName} effects[{effectIndex}]",
                    repository);
            }
        }
    }

    private static void ValidateBattleReactionEffect(
        BattleEffectDefinition effect,
        string ownerName,
        InMemoryContentRepository repository)
    {
        switch (effect)
        {
            case CancelHitBattleHookEffectDefinition:
            case SetHitSuccessBattleHookEffectDefinition:
            case ModifyDamageBattleHookEffectDefinition:
            case ModifyDamageContextBattleHookEffectDefinition:
            case ModifyMpCostBattleHookEffectDefinition:
            case StrengthenContextBuffBattleHookEffectDefinition:
                throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, 
                    $"{ownerName} uses unsupported hook-only effect '{effect.GetType().Name}'.");
            default:
                ValidateSharedBattleEffect(effect, ownerName, repository);
                break;
        }
    }

    private static void ValidateBattleChains(
        InMemoryContentRepository repository,
        IReadOnlyList<BattleChainRuleDefinition> chains,
        string ownerName)
    {
        var chainIds = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < chains.Count; index++)
        {
            var chain = chains[index];
            var chainName = $"{ownerName}[{index}]";
            Ensure(!string.IsNullOrWhiteSpace(chain.Id), $"{chainName} has empty id.");
            Ensure(chainIds.Add(chain.Id.Trim()),
                $"{chainName} id '{chain.Id}' duplicates another battle chain id.");
            Ensure(BattleChainKinds.IsKnown(chain.Kind),
                $"{chainName} kind '{chain.Kind}' is unsupported.");
            Ensure(BattleChainTimings.IsKnown(chain.Timing),
                $"{chainName} timing '{chain.Timing}' is unsupported.");
            Ensure(chain.Chance is >= 0 and <= 100,
                $"{chainName} chance must be between 0 and 100.");
            Ensure(chain.MaxTriggersPerBattle >= -1,
                $"{chainName} maxTriggersPerBattle must be -1 or greater.");
            Ensure(chain.MaxTriggersPerAction >= -1,
                $"{chainName} maxTriggersPerAction must be -1 or greater.");
            Ensure(chain.MaxDepth >= -1,
                $"{chainName} maxDepth must be -1 or greater.");
            Ensure(chain.RequiredSourceTeam is null or > 0,
                $"{chainName} requiredSourceTeam must be positive when specified.");
            Ensure(chain.RequiredTargetTeam is null or > 0,
                $"{chainName} requiredTargetTeam must be positive when specified.");
            Ensure(chain.MaxDistance is null or >= 0,
                $"{chainName} maxDistance must be non-negative when specified.");
            Ensure(chain.SkillHit is not null || chain.Effects.Count > 0,
                $"{chainName} must declare skillHit or at least one effect.");

            ValidateBattleChainActorSelector(repository, chain.Actor, chainName);
            ValidateBattleChainTargetSelector(chain.Target, chainName);
            if (chain.SkillHit is { } skillHit)
            {
                ValidateBattleChainSkillHit(repository, skillHit, chainName);
            }

            for (var conditionIndex = 0; conditionIndex < chain.Conditions.Count; conditionIndex++)
            {
                ValidateBattleChainCondition(
                    repository,
                    chain.Conditions[conditionIndex],
                    $"{chainName} conditions[{conditionIndex}]");
            }

            for (var effectIndex = 0; effectIndex < chain.Effects.Count; effectIndex++)
            {
                ValidateBattleReactionEffect(
                    chain.Effects[effectIndex],
                    $"{chainName} effects[{effectIndex}]",
                    repository);
            }
        }
    }

    private static void ValidateBattleChainActorSelector(
        InMemoryContentRepository repository,
        BattleChainActorSelectorDefinition selector,
        string ownerName)
    {
        switch (selector)
        {
            case SourceBattleChainActorSelectorDefinition:
            case TargetBattleChainActorSelectorDefinition:
                break;
            case NearbyAlliesOfSourceBattleChainActorSelectorDefinition nearby:
                Ensure(nearby.Radius >= 0,
                    $"{ownerName} nearby_allies_of_source actor radius must be non-negative.");
                break;
            case NearbyAlliesOfTargetBattleChainActorSelectorDefinition nearby:
                Ensure(nearby.Radius >= 0,
                    $"{ownerName} nearby_allies_of_target actor radius must be non-negative.");
                break;
            case CharacterBattleChainActorSelectorDefinition character:
                Ensure(character.CharacterIds.Count > 0,
                    $"{ownerName} character actor selector must declare characterIds.");
                foreach (var characterId in character.CharacterIds)
                {
                    Ensure(!string.IsNullOrWhiteSpace(characterId),
                        $"{ownerName} character actor selector has empty character id.");
                    EnsureReference(repository.Characters.ContainsKey(characterId),
                        $"{ownerName} character actor selector references missing character '{characterId}'.");
                }

                Ensure(character.Team is null or > 0,
                    $"{ownerName} character actor team must be positive when specified.");
                Ensure(character.RadiusFromSource is null or >= 0,
                    $"{ownerName} character actor radiusFromSource must be non-negative.");
                Ensure(character.RadiusFromTarget is null or >= 0,
                    $"{ownerName} character actor radiusFromTarget must be non-negative.");
                break;
            default:
                throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, 
                    $"{ownerName} has unsupported battle chain actor selector '{selector.GetType().Name}'.");
        }
    }

    private static void ValidateBattleChainTargetSelector(
        BattleChainTargetSelectorDefinition selector,
        string ownerName)
    {
        switch (selector)
        {
            case TriggerSourceBattleChainTargetSelectorDefinition:
            case TriggerTargetBattleChainTargetSelectorDefinition:
            case TriggerTargetsBattleChainTargetSelectorDefinition:
            case ActorBattleChainTargetSelectorDefinition:
            case AllEnemiesOfActorBattleChainTargetSelectorDefinition:
                break;
            case NearbyEnemiesOfActorBattleChainTargetSelectorDefinition nearby:
                Ensure(nearby.Radius >= 0,
                    $"{ownerName} nearby_enemies_of_actor target radius must be non-negative.");
                break;
            default:
                throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, 
                    $"{ownerName} has unsupported battle chain target selector '{selector.GetType().Name}'.");
        }
    }

    private static void ValidateBattleChainSkillHit(
        InMemoryContentRepository repository,
        BattleChainSkillHitDefinition skillHit,
        string ownerName)
    {
        if (!string.IsNullOrWhiteSpace(skillHit.SkillId))
        {
            Ensure(IsKnownBattleSkillId(repository, skillHit.SkillId),
                $"{ownerName} skillHit references missing skill '{skillHit.SkillId}'.");
        }

        Ensure(skillHit.HitCount > 0,
            $"{ownerName} skillHit.hitCount must be positive.");
        Ensure(double.IsFinite(skillHit.DamageMultiplier) && skillHit.DamageMultiplier >= 0d,
            $"{ownerName} skillHit.damageMultiplier must be finite and non-negative.");
    }

    private static void ValidateBattleChainCondition(
        InMemoryContentRepository repository,
        BattleChainConditionDefinition condition,
        string ownerName)
    {
        switch (condition)
        {
            case DamagePositiveBattleChainConditionDefinition:
                break;
            case SkillIdBattleChainConditionDefinition skillId:
                Ensure(skillId.SkillIds.Count > 0, $"{ownerName} skill_id condition must declare skillIds.");
                foreach (var id in skillId.SkillIds)
                {
                    Ensure(!string.IsNullOrWhiteSpace(id), $"{ownerName} skill_id condition has empty skill id.");
                    Ensure(IsKnownBattleSkillId(repository, id),
                        $"{ownerName} references missing skill '{id}'.");
                }
                break;
            case ActorHpRatioBattleChainConditionDefinition hpRatio:
                ValidateBattleChainHpRatioCondition(hpRatio, ownerName);
                break;
            case ActorEffectiveTalentBattleChainConditionDefinition talent:
                Ensure(talent.TalentIds.Count > 0,
                    $"{ownerName} actor_effective_talent condition must declare talentIds.");
                foreach (var talentId in talent.TalentIds)
                {
                    Ensure(!string.IsNullOrWhiteSpace(talentId),
                        $"{ownerName} actor_effective_talent condition has empty talent id.");
                    EnsureReference(repository.Talents.ContainsKey(talentId),
                        $"{ownerName} references missing talent '{talentId}'.");
                }
                break;
            case ActorSelectableSkillBattleChainConditionDefinition selectableSkill:
                Ensure(selectableSkill.SkillIds.Count > 0,
                    $"{ownerName} actor_selectable_skill condition must declare skillIds.");
                foreach (var skillId in selectableSkill.SkillIds)
                {
                    Ensure(!string.IsNullOrWhiteSpace(skillId),
                        $"{ownerName} actor_selectable_skill condition has empty skill id.");
                    Ensure(IsKnownBattleSkillId(repository, skillId),
                        $"{ownerName} references missing skill '{skillId}'.");
                }
                break;
            default:
                throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, 
                    $"{ownerName} has unsupported battle chain condition '{condition.GetType().Name}'.");
        }
    }

    private static bool IsKnownBattleSkillId(InMemoryContentRepository repository, string skillId)
    {
        if (repository.ExternalSkills.ContainsKey(skillId) ||
            repository.InternalSkills.ContainsKey(skillId) ||
            repository.SpecialSkills.ContainsKey(skillId))
        {
            return true;
        }

        return repository.ExternalSkills.Values.Any(skill => skill.FormSkills.Any(form => string.Equals(form.Id, skillId, StringComparison.Ordinal))) ||
               repository.InternalSkills.Values.Any(skill => skill.FormSkills.Any(form => string.Equals(form.Id, skillId, StringComparison.Ordinal)));
    }

    private static void ValidateBattleChainHpRatioCondition(
        ActorHpRatioBattleChainConditionDefinition condition,
        string ownerName)
    {
        Ensure(
            condition.MinInclusive is not null ||
            condition.MinExclusive is not null ||
            condition.MaxInclusive is not null ||
            condition.MaxExclusive is not null,
            $"{ownerName} actor_hp_ratio condition must declare at least one bound.");

        if (condition.MinInclusive is { } minInclusive)
        {
            Ensure(minInclusive >= 0d && minInclusive <= 1d,
                $"{ownerName} actor_hp_ratio minInclusive must be between 0 and 1.");
        }

        if (condition.MinExclusive is { } minExclusive)
        {
            Ensure(minExclusive >= 0d && minExclusive <= 1d,
                $"{ownerName} actor_hp_ratio minExclusive must be between 0 and 1.");
        }

        if (condition.MaxInclusive is { } maxInclusive)
        {
            Ensure(maxInclusive >= 0d && maxInclusive <= 1d,
                $"{ownerName} actor_hp_ratio maxInclusive must be between 0 and 1.");
        }

        if (condition.MaxExclusive is { } maxExclusive)
        {
            Ensure(maxExclusive >= 0d && maxExclusive <= 1d,
                $"{ownerName} actor_hp_ratio maxExclusive must be between 0 and 1.");
        }
    }

    private static void ValidateBattleCompletion(
        InMemoryContentRepository repository,
        BattleCompletionDefinition completion,
        BattleFieldDefinition field,
        IReadOnlySet<string> explicitUnitIds,
        IReadOnlySet<string> referencedCharacterIds,
        string ownerName)
    {
        Ensure(completion.MaxActionCount is null or >= 0,
            $"{ownerName} maxActionCount must be non-negative when specified.");
        var timeoutOutcome = BattleResultProjectionOutcomes.Normalize(completion.TimeoutOutcome);
        Ensure(BattleResultProjectionOutcomes.IsKnown(timeoutOutcome),
            $"{ownerName} timeoutOutcome '{completion.TimeoutOutcome}' is unsupported.");

        for (var index = 0; index < completion.WinConditions.Count; index++)
        {
            ValidateBattleCompletionCondition(
                completion.WinConditions[index],
                repository,
                field,
                explicitUnitIds,
                referencedCharacterIds,
                $"{ownerName} winConditions[{index}]");
        }

        for (var index = 0; index < completion.LoseConditions.Count; index++)
        {
            ValidateBattleCompletionCondition(
                completion.LoseConditions[index],
                repository,
                field,
                explicitUnitIds,
                referencedCharacterIds,
                $"{ownerName} loseConditions[{index}]");
        }
    }

    private static void ValidateBattleCompletionCondition(
        BattleCompletionConditionDefinition condition,
        InMemoryContentRepository repository,
        BattleFieldDefinition field,
        IReadOnlySet<string> explicitUnitIds,
        IReadOnlySet<string> referencedCharacterIds,
        string ownerName)
    {
        var kind = BattleCompletionConditionKinds.Normalize(condition.Kind);
        Ensure(BattleCompletionConditionKinds.IsKnown(kind),
            $"{ownerName} kind '{condition.Kind}' is unsupported.");

        var requiresTeam = kind is
            BattleCompletionConditionKinds.TeamDefeated or
            BattleCompletionConditionKinds.TeamAlive or
            BattleCompletionConditionKinds.TeamAnyReachedPosition or
            BattleCompletionConditionKinds.TeamAllReachedPosition;
        Ensure(!requiresTeam || condition.Team is > 0,
            $"{ownerName} requires a positive team.");
        Ensure(requiresTeam || condition.Team is null,
            $"{ownerName} must not specify team for kind '{condition.Kind}'.");

        var requiresCharacter = kind is
            BattleCompletionConditionKinds.CharacterDefeated or
            BattleCompletionConditionKinds.CharacterAlive or
            BattleCompletionConditionKinds.CharacterReachedPosition;
        Ensure(!requiresCharacter || !string.IsNullOrWhiteSpace(condition.CharacterId),
            $"{ownerName} requires a characterId.");
        Ensure(requiresCharacter || condition.CharacterId is null,
            $"{ownerName} must not specify characterId for kind '{condition.Kind}'.");
        if (requiresCharacter)
        {
            var characterId = condition.CharacterId!.Trim();
            EnsureReference(repository.Characters.ContainsKey(characterId) || referencedCharacterIds.Contains(characterId),
                $"{ownerName} references missing character '{condition.CharacterId}'.");
        }

        var requiresUnit = kind is
            BattleCompletionConditionKinds.UnitDefeated or
            BattleCompletionConditionKinds.UnitAlive or
            BattleCompletionConditionKinds.UnitReachedPosition;
        Ensure(!requiresUnit || !string.IsNullOrWhiteSpace(condition.UnitId),
            $"{ownerName} requires a unitId.");
        Ensure(requiresUnit || condition.UnitId is null,
            $"{ownerName} must not specify unitId for kind '{condition.Kind}'.");
        if (requiresUnit)
        {
            Ensure(explicitUnitIds.Contains(condition.UnitId!.Trim()),
                $"{ownerName} references missing explicit unitId '{condition.UnitId}'.");
        }

        var requiresPosition = kind is
            BattleCompletionConditionKinds.CharacterReachedPosition or
            BattleCompletionConditionKinds.UnitReachedPosition or
            BattleCompletionConditionKinds.TeamAnyReachedPosition or
            BattleCompletionConditionKinds.TeamAllReachedPosition;
        Ensure(!requiresPosition || condition.Position is not null,
            $"{ownerName} requires a position.");
        Ensure(requiresPosition || condition.Position is null,
            $"{ownerName} must not specify position for kind '{condition.Kind}'.");
        Ensure(requiresPosition || condition.Radius is null,
            $"{ownerName} must not specify radius for kind '{condition.Kind}'.");
        Ensure(condition.Radius is null or >= 0,
            $"{ownerName} radius must be non-negative when specified.");
        if (condition.Position is { } position)
        {
            ValidateBattlePositionInBounds(field, position, $"{ownerName} position");
            Ensure(IsBattleFieldCellWalkable(field, position),
                $"{ownerName} position ({position.X}, {position.Y}) is not walkable.");
        }

        var requiresActionCount = kind is BattleCompletionConditionKinds.ActionCountReached;
        Ensure(!requiresActionCount || condition.ActionCount is >= 0,
            $"{ownerName} requires a non-negative actionCount.");
        Ensure(requiresActionCount || condition.ActionCount is null,
            $"{ownerName} must not specify actionCount for kind '{condition.Kind}'.");
    }

    private static void ValidateBattleUnitId(
        string? unitId,
        ISet<string> explicitUnitIds,
        string ownerName)
    {
        if (unitId is null)
        {
            return;
        }

        Ensure(!string.IsNullOrWhiteSpace(unitId), $"{ownerName} has empty unitId.");
        Ensure(explicitUnitIds.Add(unitId.Trim()),
            $"{ownerName} unitId '{unitId}' duplicates another battle unit id.");
    }

    private static void ValidateBattleEncounters(InMemoryContentRepository repository)
    {
        foreach (var encounter in repository.BattleEncounters.Values)
        {
            Ensure(!string.IsNullOrWhiteSpace(encounter.Id), "BattleEncounter definition has empty id.");
            Ensure(!string.IsNullOrWhiteSpace(encounter.BattleId),
                $"BattleEncounter '{encounter.Id}' has empty battleId.");
            var hasBattle = repository.Battles.TryGetValue(encounter.BattleId, out var battle);
            Ensure(hasBattle,
                $"BattleEncounter '{encounter.Id}' references missing battle '{encounter.BattleId}'.");

            var requiredCharacterIds = new HashSet<string>(StringComparer.Ordinal);
            if (battle is not null)
            {
                AddNormalizedRequiredCharacterIds(requiredCharacterIds, battle.RequiredCharacterIds);
            }

            if (encounter.Deployment is { } deployment)
            {
                var deploymentRequiredCharacterIds = ValidateRequiredCharacterIds(
                    repository,
                    deployment.RequiredCharacterIds,
                    $"BattleEncounter '{encounter.Id}' deployment");
                requiredCharacterIds.UnionWith(deploymentRequiredCharacterIds);
            }

            if (battle is not null)
            {
                var deploySlotCount = CountPlayerDeploySlots(battle);
                Ensure(deploySlotCount <= 0 || requiredCharacterIds.Count <= deploySlotCount,
                    $"BattleEncounter '{encounter.Id}' requires {requiredCharacterIds.Count} characters but battle '{battle.Id}' only has {deploySlotCount} player deployment slots.");
            }

            var outcomes = new HashSet<string>(StringComparer.Ordinal);
            for (var index = 0; index < encounter.ResultProjections.Count; index++)
            {
                var projection = encounter.ResultProjections[index];
                var ownerName = $"BattleEncounter '{encounter.Id}' resultProjections[{index}]";
                var normalizedOutcome = BattleResultProjectionOutcomes.Normalize(projection.Outcome);
                Ensure(!string.IsNullOrWhiteSpace(normalizedOutcome), $"{ownerName} has empty outcome.");
                Ensure(BattleResultProjectionOutcomes.IsKnown(normalizedOutcome),
                    $"{ownerName} has unsupported outcome '{projection.Outcome}'.");
                Ensure(outcomes.Add(normalizedOutcome),
                    $"BattleEncounter '{encounter.Id}' has duplicated result projection outcome '{projection.Outcome}'.");

                if (projection.Flow is { } flow)
                {
                    ValidateInteractionFlowReference(repository, flow, $"{ownerName} flow");
                }

                if (projection.JournalLog is not null)
                {
                    Ensure(!string.IsNullOrWhiteSpace(projection.JournalLog),
                        $"{ownerName} has empty journalLog.");
                }

                for (var effectIndex = 0; effectIndex < projection.Effects.Count; effectIndex++)
                {
                    ValidateBattleResultProjectionEffect(
                        repository,
                        projection.Effects[effectIndex],
                        $"{ownerName} effects[{effectIndex}]");
                }
            }
        }
    }

    private static void ValidateBattleResultProjectionEffect(
        InMemoryContentRepository repository,
        BattleResultProjectionEffectDefinition effect,
        string ownerName)
    {
        switch (effect)
        {
            case BattleResultCurrencyEffectDefinition currency:
                var normalizedCurrency = BattleResultProjectionCurrencies.Normalize(currency.Currency);
                Ensure(!string.IsNullOrWhiteSpace(normalizedCurrency),
                    $"{ownerName} has empty currency.");
                Ensure(BattleResultProjectionCurrencies.IsKnown(normalizedCurrency),
                    $"{ownerName} has unsupported currency '{currency.Currency}'.");
                Ensure(currency.Amount != 0, $"{ownerName} currency amount cannot be zero.");
                Ensure(currency.Amount != int.MinValue,
                    $"{ownerName} currency amount is outside supported range.");
                break;
            case BattleResultItemEffectDefinition item:
                Ensure(!string.IsNullOrWhiteSpace(item.ItemId),
                    $"{ownerName} has empty itemId.");
                EnsureReference(repository.Items.ContainsKey(item.ItemId),
                    $"{ownerName} references missing item '{item.ItemId}'.");
                Ensure(item.Quantity != 0, $"{ownerName} item quantity cannot be zero.");
                Ensure(item.Quantity != int.MinValue,
                    $"{ownerName} item quantity is outside supported range.");
                break;
            case BattleResultSetStoryFlagEffectDefinition flag:
                Ensure(!string.IsNullOrWhiteSpace(flag.Flag),
                    $"{ownerName} has empty flag.");
                break;
            case BattleResultClearStoryFlagEffectDefinition flag:
                Ensure(!string.IsNullOrWhiteSpace(flag.Flag),
                    $"{ownerName} has empty flag.");
                break;
            default:
                throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, 
                    $"{ownerName} has unsupported effect '{effect.GetType().Name}'.");
        }
    }

    private static HashSet<string> ValidateRequiredCharacterIds(
        InMemoryContentRepository repository,
        IEnumerable<string> characterIds,
        string ownerName)
    {
        var requiredCharacterIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var characterId in characterIds)
        {
            Ensure(!string.IsNullOrWhiteSpace(characterId),
                $"{ownerName} has empty requiredCharacterId.");
            var normalizedCharacterId = characterId.Trim();
            Ensure(requiredCharacterIds.Add(normalizedCharacterId),
                $"{ownerName} has duplicated requiredCharacterId '{characterId}'.");
            EnsureReference(repository.Characters.ContainsKey(normalizedCharacterId),
                $"{ownerName} references missing required character '{characterId}'.");
        }

        return requiredCharacterIds;
    }

    private static void AddNormalizedRequiredCharacterIds(
        ISet<string> target,
        IEnumerable<string> characterIds)
    {
        foreach (var characterId in characterIds)
        {
            if (!string.IsNullOrWhiteSpace(characterId))
            {
                target.Add(characterId.Trim());
            }
        }
    }

    private static void ValidateBattlePosition(
        BattleFieldDefinition field,
        GridPosition position,
        ISet<GridPosition> occupiedPositions,
        string ownerName)
    {
        ValidateBattlePositionInBounds(field, position, ownerName);
        Ensure(IsBattleFieldCellWalkable(field, position),
            $"{ownerName} position ({position.X}, {position.Y}) is not walkable.");
        Ensure(occupiedPositions.Add(position),
            $"{ownerName} position ({position.X}, {position.Y}) overlaps another participant.");
    }

    private static void ValidateBattlePositionInBounds(
        BattleFieldDefinition field,
        GridPosition position,
        string ownerName)
    {
        Ensure(position.X >= 0 && position.X < field.Width && position.Y >= 0 && position.Y < field.Height,
            $"{ownerName} position ({position.X}, {position.Y}) exceeds battle grid size {field.Width}x{field.Height}.");
    }

    private static bool IsBattleFieldCellWalkable(BattleFieldDefinition field, GridPosition position)
    {
        if (field.Blocked.Contains(position))
        {
            return false;
        }

        var cell = field.Cells.FirstOrDefault(cell => cell.Position == position);
        return cell?.Walkable is not false;
    }

    private static int CountPlayerDeploySlots(BattleDefinition battle)
    {
        var report = BattleDeploymentRules.InspectPlayerDeploySlots(battle, BattlePlayerTeam);
        ValidateBattleDeploymentSlots(report, $"Battle '{battle.Id}'");
        return report.DeploySlotCount;
    }

    private static void ValidateBattleDeploymentSlots(
        BattleDeploymentSlotReport report,
        string ownerName)
    {
        Ensure(report.NegativeSlotIndices.Count == 0,
            $"{ownerName} player deployment partyIndex must be non-negative: {string.Join(", ", report.NegativeSlotIndices)}.");
        Ensure(report.DuplicateSlotIndices.Count == 0,
            $"{ownerName} player deployment partyIndex must be unique: {string.Join(", ", report.DuplicateSlotIndices)}.");
        Ensure(report.MissingSlotIndices.Count == 0,
            $"{ownerName} player deployment partyIndex must be contiguous from 0; missing {string.Join(", ", report.MissingSlotIndices)}.");
    }

    private static void ValidateSkillAffixes(InMemoryContentRepository repository)
    {
        foreach (var skill in repository.ExternalSkills.Values)
        {
            foreach (var affix in skill.Affixes)
            {
                ValidateSkillAffix(affix, $"ExternalSkill '{skill.Id}'", repository);
                Ensure(!affix.RequiresEquippedInternalSkill,
                    $"ExternalSkill '{skill.Id}' skill affix cannot require equipped internal skill.");
            }
        }

        foreach (var skill in repository.InternalSkills.Values)
        {
            foreach (var affix in skill.Affixes)
            {
                ValidateSkillAffix(affix, $"InternalSkill '{skill.Id}'", repository);
            }
        }
    }

    private static void ValidateSkillAffix(
        SkillAffixDefinition affix,
        string ownerName,
        InMemoryContentRepository repository)
    {
        Ensure(affix.MinimumLevel >= 1, $"{ownerName} has skill affix with invalid minimum level '{affix.MinimumLevel}'.");
        Ensure(affix.Effect is not null, $"{ownerName} has skill affix without effect.");
        ValidateBattleHookAffix(affix.Effect!, ownerName, repository);
    }

    private static void ValidateBattleHookAffixes(InMemoryContentRepository repository)
    {
        foreach (var talent in repository.Talents.Values)
        {
            ValidateBattleHookAffixes(talent.Affixes, repository, $"Talent '{talent.Id}'");
        }

        foreach (var buff in repository.Buffs.Values)
        {
            Ensure(BuffStackPolicies.IsKnown(buff.StackPolicy),
                $"Buff '{buff.Id}' has unknown stack policy '{buff.StackPolicy}'.");
            Ensure(buff.MaxStacks >= 1,
                $"Buff '{buff.Id}' has invalid max stacks '{buff.MaxStacks}'.");
            Ensure(BuffDurationTimings.IsKnown(buff.DurationTiming),
                $"Buff '{buff.Id}' has unknown duration timing '{buff.DurationTiming}'.");
            ValidateBattleHookAffixes(buff.Affixes, repository, $"Buff '{buff.Id}'");
        }

        foreach (var equipment in repository.Equipments.Values)
        {
            ValidateBattleHookAffixes(equipment.Affixes, repository, $"Equipment '{equipment.Id}'");
        }
    }

    private static void ValidateBattleHookAffixes(
        IEnumerable<AffixDefinition> affixes,
        InMemoryContentRepository repository,
        string ownerName)
    {
        foreach (var affix in affixes)
        {
            ValidateBattleHookAffix(affix, ownerName, repository);
        }
    }

    private static void ValidateBattleHookAffix(
        AffixDefinition affix,
        string ownerName,
        InMemoryContentRepository? repository = null)
    {
        if (affix is not HookAffix hook)
        {
            return;
        }

        BattleHookPhaseRules.EnsureValid(hook, ownerName);

        Ensure(hook.Effects.Count > 0 || hook.Speech is not null,
            $"{ownerName} has battle hook '{hook.Timing}' without effects or speech.");
        ValidateBattleHookSpeech(hook, ownerName);

        foreach (var condition in hook.Conditions)
        {
            switch (condition)
            {
                case ChanceBattleHookConditionDefinition chance:
                    Ensure(chance.Value >= 0d && chance.Value <= 1d,
                        $"{ownerName} has battle hook '{hook.Timing}' with invalid chance '{chance.Value}'.");
                    break;
                case DamagePositiveBattleHookConditionDefinition:
                    break;
                case ContextBuffIdBattleHookConditionDefinition buffCondition:
                    Ensure(!string.IsNullOrWhiteSpace(buffCondition.BuffId),
                        $"{ownerName} has battle hook '{hook.Timing}' condition with empty buffId.");
                    if (repository is not null)
                    {
                        EnsureReference(repository.Buffs.ContainsKey(buffCondition.BuffId),
                            $"{ownerName} has battle hook '{hook.Timing}' condition referencing missing buff '{buffCondition.BuffId}'.");
                    }
                    break;
                case ContextUnitHpRatioBattleHookConditionDefinition hpRatioCondition:
                    Ensure(
                        hpRatioCondition.MinInclusive is not null ||
                        hpRatioCondition.MinExclusive is not null ||
                        hpRatioCondition.MaxExclusive is not null ||
                        hpRatioCondition.MaxInclusive is not null,
                        $"{ownerName} has battle hook '{hook.Timing}' hp ratio condition without bounds.");
                    if (hpRatioCondition.MinInclusive is { } minInclusive)
                    {
                        Ensure(minInclusive >= 0d && minInclusive <= 1d,
                            $"{ownerName} has battle hook '{hook.Timing}' hp ratio condition with invalid minInclusive '{minInclusive}'.");
                    }

                    if (hpRatioCondition.MinExclusive is { } minExclusive)
                    {
                        Ensure(minExclusive >= 0d && minExclusive <= 1d,
                            $"{ownerName} has battle hook '{hook.Timing}' hp ratio condition with invalid minExclusive '{minExclusive}'.");
                    }

                    if (hpRatioCondition.MaxExclusive is { } maxExclusive)
                    {
                        Ensure(maxExclusive >= 0d && maxExclusive <= 1d,
                            $"{ownerName} has battle hook '{hook.Timing}' hp ratio condition with invalid maxExclusive '{maxExclusive}'.");
                    }

                    if (hpRatioCondition.MaxInclusive is { } maxInclusive)
                    {
                        Ensure(maxInclusive >= 0d && maxInclusive <= 1d,
                            $"{ownerName} has battle hook '{hook.Timing}' hp ratio condition with invalid maxInclusive '{maxInclusive}'.");
                    }

                    var lowerBound = hpRatioCondition.MinInclusive ?? hpRatioCondition.MinExclusive;
                    var upperBound = hpRatioCondition.MaxExclusive ?? hpRatioCondition.MaxInclusive;
                    if (lowerBound is { } min && upperBound is { } max)
                    {
                        Ensure(min < max,
                            $"{ownerName} has battle hook '{hook.Timing}' hp ratio condition with invalid range '{min}'..'{max}'.");
                    }

                    break;
                case ContextUnitEffectiveTalentBattleHookConditionDefinition talentCondition:
                    Ensure(talentCondition.TalentIds.Count > 0,
                        $"{ownerName} has battle hook '{hook.Timing}' effective talent condition without talentIds.");
                    foreach (var talentId in talentCondition.TalentIds)
                    {
                        Ensure(!string.IsNullOrWhiteSpace(talentId),
                            $"{ownerName} has battle hook '{hook.Timing}' effective talent condition with empty talent id.");
                        if (repository is not null)
                        {
                            EnsureReference(repository.Talents.ContainsKey(talentId),
                                $"{ownerName} has battle hook '{hook.Timing}' effective talent condition referencing missing talent '{talentId}'.");
                        }
                    }

                    break;
                case ContextUnitEquippedInternalSkillBattleHookConditionDefinition internalSkillCondition:
                    Ensure(internalSkillCondition.InternalSkillIds.Count > 0,
                        $"{ownerName} has battle hook '{hook.Timing}' equipped internal skill condition without internalSkillIds.");
                    if (repository is not null)
                    {
                        foreach (var internalSkillId in internalSkillCondition.InternalSkillIds)
                        {
                            Ensure(!string.IsNullOrWhiteSpace(internalSkillId),
                                $"{ownerName} has battle hook '{hook.Timing}' equipped internal skill condition with empty skill id.");
                            EnsureReference(repository.InternalSkills.ContainsKey(internalSkillId),
                                $"{ownerName} has battle hook '{hook.Timing}' equipped internal skill condition referencing missing internal skill '{internalSkillId}'.");
                        }
                    }
                    break;
                case ContextUnitRelationBattleHookConditionDefinition:
                    break;
                case ContextUnitGenderBattleHookConditionDefinition genderCondition:
                    Ensure(genderCondition.Genders.Count > 0,
                        $"{ownerName} has battle hook '{hook.Timing}' unit gender condition without genders.");
                    break;
                case ContextHitStateBattleHookConditionDefinition:
                    break;
                case ContextUnitRoleBattleHookConditionDefinition:
                    break;
                case ContextSkillNameEqualsBattleHookConditionDefinition skillNameEqualsCondition:
                    Ensure(skillNameEqualsCondition.Values.Count > 0,
                        $"{ownerName} has battle hook '{hook.Timing}' skill name equals condition without values.");
                    foreach (var value in skillNameEqualsCondition.Values)
                    {
                        Ensure(!string.IsNullOrWhiteSpace(value),
                            $"{ownerName} has battle hook '{hook.Timing}' skill name equals condition with empty value.");
                    }
                    break;
                case ContextSkillNameContainsBattleHookConditionDefinition skillNameCondition:
                    Ensure(skillNameCondition.Values.Count > 0,
                        $"{ownerName} has battle hook '{hook.Timing}' skill name condition without values.");
                    foreach (var value in skillNameCondition.Values)
                    {
                        Ensure(!string.IsNullOrWhiteSpace(value),
                            $"{ownerName} has battle hook '{hook.Timing}' skill name condition with empty value.");
                    }
                    break;
                case ContextSkillWeaponTypeBattleHookConditionDefinition skillWeaponTypeCondition:
                    Ensure(skillWeaponTypeCondition.WeaponTypes.Count > 0,
                        $"{ownerName} has battle hook '{hook.Timing}' skill weapon type condition without weaponTypes.");
                    foreach (var weaponType in skillWeaponTypeCondition.WeaponTypes)
                    {
                        Ensure(weaponType != WeaponType.Unknown,
                            $"{ownerName} has battle hook '{hook.Timing}' skill weapon type condition with unknown weapon type.");
                    }
                    break;
                default:
                    throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, $"{ownerName} has unsupported battle hook condition '{condition.GetType().Name}'.");
            }
        }

        foreach (var effect in hook.Effects)
        {
            switch (effect)
            {
                case ModifyDamageBattleHookEffectDefinition:
                case ModifyMpCostBattleHookEffectDefinition:
                    break;
                case ModifyDamageContextBattleHookEffectDefinition modifyDamageContext:
                    ValidateModifyDamageContextEffect(modifyDamageContext, $"{ownerName} battle hook '{hook.Timing}'");
                    break;
                case StrengthenContextBuffBattleHookEffectDefinition strengthenBuff:
                    Ensure(strengthenBuff.LevelDelta >= 0,
                        $"{ownerName} has battle hook '{hook.Timing}' with invalid buff level delta '{strengthenBuff.LevelDelta}'.");
                    Ensure(strengthenBuff.TurnDelta >= 0,
                        $"{ownerName} has battle hook '{hook.Timing}' with invalid buff turn delta '{strengthenBuff.TurnDelta}'.");
                    break;
                case ApplyBuffBattleEffectDefinition:
                case RemoveBuffBattleEffectDefinition:
                case RemoveNegativeBuffsBattleEffectDefinition:
                case RemovePositiveBuffsBattleEffectDefinition:
                case AddRageBattleEffectDefinition:
                case SetRageBattleEffectDefinition:
                case SetActionGaugeBattleEffectDefinition:
                case AddHpBattleEffectDefinition:
                case AddMpBattleEffectDefinition:
                case CancelHitBattleHookEffectDefinition:
                case SetHitSuccessBattleHookEffectDefinition:
                    ValidateSharedBattleEffect(effect, $"{ownerName} battle hook '{hook.Timing}'", repository);
                    break;
                default:
                    throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, $"{ownerName} has unsupported battle hook effect '{effect.GetType().Name}'.");
            }
        }
    }

    private static void ValidateModifyDamageContextEffect(
        ModifyDamageContextBattleHookEffectDefinition effect,
        string ownerName)
    {
        var hasRange = effect.DeltaMin is not null || effect.DeltaMax is not null;
        if (!hasRange)
        {
            return;
        }

        Ensure(effect.DeltaMin is not null && effect.DeltaMax is not null,
            $"{ownerName} modify_damage_context effect must provide both deltaMin and deltaMax.");
        Ensure(Math.Abs(effect.Delta) <= double.Epsilon,
            $"{ownerName} modify_damage_context effect cannot combine delta with deltaMin/deltaMax.");
        Ensure(effect.DeltaMin <= effect.DeltaMax,
            $"{ownerName} modify_damage_context effect has invalid range '{effect.DeltaMin}'..'{effect.DeltaMax}'.");
    }

    private static void ValidateSharedBattleEffect(
        BattleEffectDefinition effect,
        string ownerName,
        InMemoryContentRepository? repository)
    {
        switch (effect)
        {
            case ApplyBuffBattleEffectDefinition applyBuff:
                Ensure(applyBuff.Target is not null, $"{ownerName} apply_buff effect is missing target.");
                Ensure(!string.IsNullOrWhiteSpace(applyBuff.BuffId), $"{ownerName} apply_buff effect is missing buffId.");
                if (repository is not null)
                {
                    EnsureReference(repository.Buffs.ContainsKey(applyBuff.BuffId), $"{ownerName} references missing buff '{applyBuff.BuffId}'.");
                }
                Ensure(applyBuff.Level >= 0, $"{ownerName} apply_buff effect has invalid level '{applyBuff.Level}'.");
                Ensure(applyBuff.Duration >= 1, $"{ownerName} apply_buff effect has invalid duration '{applyBuff.Duration}'.");
                Ensure(applyBuff.Chance is >= 0 and <= 100, $"{ownerName} apply_buff effect has invalid chance '{applyBuff.Chance}'.");
                ValidateBattleTargetSelector(applyBuff.Target!, ownerName, null);
                break;
            case RemoveBuffBattleEffectDefinition removeBuff:
                Ensure(removeBuff.Target is not null, $"{ownerName} remove_buff effect is missing target.");
                Ensure(!string.IsNullOrWhiteSpace(removeBuff.BuffId), $"{ownerName} remove_buff effect is missing buffId.");
                if (repository is not null)
                {
                    EnsureReference(repository.Buffs.ContainsKey(removeBuff.BuffId), $"{ownerName} references missing buff '{removeBuff.BuffId}'.");
                }
                ValidateBattleTargetSelector(removeBuff.Target!, ownerName, null);
                break;
            case RemoveNegativeBuffsBattleEffectDefinition removeNegativeBuffs:
                Ensure(removeNegativeBuffs.Target is not null, $"{ownerName} remove_negative_buffs effect is missing target.");
                ValidateBattleTargetSelector(removeNegativeBuffs.Target!, ownerName, null);
                break;
            case RemovePositiveBuffsBattleEffectDefinition removePositiveBuffs:
                Ensure(removePositiveBuffs.Target is not null, $"{ownerName} remove_positive_buffs effect is missing target.");
                ValidateBattleTargetSelector(removePositiveBuffs.Target!, ownerName, null);
                break;
            case AddRageBattleEffectDefinition addRage:
                Ensure(addRage.Target is not null, $"{ownerName} add_rage effect is missing target.");
                Ensure(addRage.Value >= 0, $"{ownerName} add_rage effect has invalid value '{addRage.Value}'.");
                ValidateBattleTargetSelector(addRage.Target!, ownerName, null);
                break;
            case SetRageBattleEffectDefinition setRage:
                Ensure(setRage.Target is not null, $"{ownerName} set_rage effect is missing target.");
                Ensure(setRage.Value >= 0 && setRage.Value <= BattleUnit.MaxRage,
                    $"{ownerName} set_rage effect has invalid value '{setRage.Value}'.");
                ValidateBattleTargetSelector(setRage.Target!, ownerName, null);
                break;
            case SetActionGaugeBattleEffectDefinition setActionGauge:
                Ensure(setActionGauge.Target is not null, $"{ownerName} set_action_gauge effect is missing target.");
                Ensure(setActionGauge.Value >= 0, $"{ownerName} set_action_gauge effect has invalid value '{setActionGauge.Value}'.");
                ValidateBattleTargetSelector(setActionGauge.Target!, ownerName, null);
                break;
            case AddHpBattleEffectDefinition addHp:
                Ensure(addHp.Target is not null, $"{ownerName} add_hp effect is missing target.");
                Ensure(addHp.Value >= 0, $"{ownerName} add_hp effect has invalid value '{addHp.Value}'.");
                ValidateBattleTargetSelector(addHp.Target!, ownerName, null);
                break;
            case AddMpBattleEffectDefinition addMp:
                Ensure(addMp.Target is not null, $"{ownerName} add_mp effect is missing target.");
                Ensure(addMp.Value >= 0, $"{ownerName} add_mp effect has invalid value '{addMp.Value}'.");
                ValidateBattleTargetSelector(addMp.Target!, ownerName, null);
                break;
            case DamageBattleEffectDefinition damage:
                Ensure(damage.Target is not null, $"{ownerName} damage effect is missing target.");
                Ensure(damage.Value > 0, $"{ownerName} damage effect has invalid value '{damage.Value}'.");
                ValidateBattleTargetSelector(damage.Target!, ownerName, null);
                break;
            case CancelHitBattleHookEffectDefinition:
            case SetHitSuccessBattleHookEffectDefinition:
                break;
            default:
                throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, $"{ownerName} has unsupported shared battle effect '{effect.GetType().Name}'.");
        }
    }

    private static void ValidateBattleHookSpeech(HookAffix hook, string ownerName)
    {
        if (hook.Speech is null)
        {
            return;
        }

        ValidateBattleSpeech(hook.Speech, $"{ownerName} battle hook '{hook.Timing}'");
    }

    private static void ValidateBattleSpeech(BattleSpeechDefinition speech, string ownerName)
    {
        Ensure(speech.Lines.Count > 0,
            $"{ownerName} speech without lines.");
        Ensure(speech.Chance >= 0d && speech.Chance <= 1d,
            $"{ownerName} speech with invalid chance '{speech.Chance}'.");

        foreach (var line in speech.Lines)
        {
            Ensure(!string.IsNullOrWhiteSpace(line),
                $"{ownerName} speech with empty line.");
        }
    }

    private static void ValidateBattleTargetSelector(
        BattleTargetSelectorDefinition selector,
        string ownerName,
        HookTiming? timing)
    {
        var scope = timing is null ? ownerName : $"{ownerName} '{timing}'";
        switch (selector)
        {
            case SelfBattleTargetSelectorDefinition:
            case SourceBattleTargetSelectorDefinition:
            case TargetBattleTargetSelectorDefinition:
            case AllAlliesBattleTargetSelectorDefinition:
            case AllEnemiesBattleTargetSelectorDefinition:
                break;
            case NearbyAlliesBattleTargetSelectorDefinition nearbyAllies:
                Ensure(nearbyAllies.Radius >= 0,
                    $"{scope} nearby_allies selector has invalid radius '{nearbyAllies.Radius}'.");
                break;
            default:
                throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, $"{scope} has unsupported battle target selector '{selector.GetType().Name}'.");
        }
    }

    private static void ValidateItemReferences(InMemoryContentRepository repository)
    {
        var buffIds = repository.Buffs.Keys.ToHashSet(StringComparer.Ordinal);
        var externalSkillIds = repository.ExternalSkills.Keys.ToHashSet(StringComparer.Ordinal);
        var internalSkillIds = repository.InternalSkills.Keys.ToHashSet(StringComparer.Ordinal);
        var specialSkillIds = repository.SpecialSkills.Keys.ToHashSet(StringComparer.Ordinal);
        var talentIds = repository.Talents.Keys.ToHashSet(StringComparer.Ordinal);
        foreach (var item in repository.Items.Values)
        {
            foreach (var requirement in item.Requirements ?? [])
            {
                switch (requirement)
                {
                    case TalentItemRequirementDefinition talentRequirement:
                        Ensure(!string.IsNullOrWhiteSpace(talentRequirement.TalentId), $"Item '{item.Id}' talent requirement is missing talentId.");
                        Ensure(talentIds.Contains(talentRequirement.TalentId), $"Item '{item.Id}' references missing talent '{talentRequirement.TalentId}'.");
                        break;

                    case StatItemRequirementDefinition:
                        break;
                }
            }

            foreach (var useEffect in item.UseEffects ?? [])
            {
                switch (useEffect)
                {
                    case AddBuffItemUseEffectDefinition addBuff:
                        Ensure(!string.IsNullOrWhiteSpace(addBuff.BuffId), $"Item '{item.Id}' add_buff effect is missing buffId.");
                        Ensure(buffIds.Contains(addBuff.BuffId), $"Item '{item.Id}' references missing buff '{addBuff.BuffId}'.");
                        Ensure(addBuff.Level >= 0, $"Item '{item.Id}' add_buff effect has invalid level '{addBuff.Level}'.");
                        Ensure(addBuff.Duration >= 1, $"Item '{item.Id}' add_buff effect has invalid duration '{addBuff.Duration}'.");
                        break;

                    case GrantExternalSkillItemUseEffectDefinition externalSkill:
                        Ensure(!string.IsNullOrWhiteSpace(externalSkill.SkillId), $"Item '{item.Id}' external_skill effect is missing skillId.");
                        Ensure(externalSkillIds.Contains(externalSkill.SkillId), $"Item '{item.Id}' references missing external skill '{externalSkill.SkillId}'.");
                        Ensure(externalSkill.Level is null or >= 1, $"Item '{item.Id}' external_skill effect has invalid level '{externalSkill.Level}'.");
                        break;

                    case GrantInternalSkillItemUseEffectDefinition internalSkill:
                        Ensure(!string.IsNullOrWhiteSpace(internalSkill.SkillId), $"Item '{item.Id}' internal_skill effect is missing skillId.");
                        Ensure(internalSkillIds.Contains(internalSkill.SkillId), $"Item '{item.Id}' references missing internal skill '{internalSkill.SkillId}'.");
                        Ensure(internalSkill.Level is null or >= 1, $"Item '{item.Id}' internal_skill effect has invalid level '{internalSkill.Level}'.");
                        break;

                    case GrantSpecialSkillItemUseEffectDefinition specialSkill:
                        Ensure(!string.IsNullOrWhiteSpace(specialSkill.SkillId), $"Item '{item.Id}' special_skill effect is missing skillId.");
                        Ensure(specialSkillIds.Contains(specialSkill.SkillId), $"Item '{item.Id}' references missing special skill '{specialSkill.SkillId}'.");
                        break;

                    case GrantTalentItemUseEffectDefinition talent:
                        Ensure(!string.IsNullOrWhiteSpace(talent.TalentId), $"Item '{item.Id}' grant_talent effect is missing talentId.");
                        Ensure(talentIds.Contains(talent.TalentId), $"Item '{item.Id}' references missing talent '{talent.TalentId}'.");
                        break;
                }
            }
        }
    }

    private static void ValidateShops(InMemoryContentRepository repository)
    {
        var itemIds = repository.Items.Keys.ToHashSet(StringComparer.Ordinal);
        foreach (var shop in repository.Shops.Values)
        {
            for (var index = 0; index < shop.Products.Count; index += 1)
            {
                var product = shop.Products[index];
                Ensure(!string.IsNullOrWhiteSpace(product.ContentId), $"Shop '{shop.Id}' product {index} is missing contentId.");
                Ensure(
                    itemIds.Contains(product.ContentId) ||
                    IsIgnoredShopProduct(product.ContentId),
                    $"Shop '{shop.Id}' product {index} references missing item '{product.ContentId}'.");
                Ensure(product.PurchaseLimit is null or >= 0, $"Shop '{shop.Id}' product {index} has invalid purchaseLimit.");
                Ensure(product.Price is null or >= 0, $"Shop '{shop.Id}' product {index} has invalid price.");
                Ensure(product.PremiumPrice is null or >= 0, $"Shop '{shop.Id}' product {index} has invalid premiumPrice.");
            }
        }
    }

    private static bool IsIgnoredShopProduct(string contentId) =>
        string.Equals(contentId, GoldShopProductContentId, StringComparison.Ordinal) ||
        contentId.EndsWith("残章", StringComparison.Ordinal);

    private static void ValidateTowers(InMemoryContentRepository repository)
    {
        foreach (var tower in repository.Towers.Values)
        {
            Ensure(!string.IsNullOrWhiteSpace(tower.Id), "Tower definition has empty id.");

            foreach (var stage in tower.Stages)
            {
                Ensure(!string.IsNullOrWhiteSpace(stage.Id), $"Tower '{tower.Id}' has a stage with empty id.");
                Ensure(!string.IsNullOrWhiteSpace(stage.BattleId), $"Tower '{tower.Id}' stage '{stage.Id}' has empty battleId.");
                EnsureReference(repository.Battles.ContainsKey(stage.BattleId),
                    $"Tower '{tower.Id}' stage '{stage.Id}' references missing battle '{stage.BattleId}'.");

                foreach (var reward in stage.Rewards)
                {
                    Ensure(!string.IsNullOrWhiteSpace(reward.ContentId),
                        $"Tower '{tower.Id}' stage '{stage.Id}' has reward with empty contentId.");
                    EnsureReference(repository.Items.ContainsKey(reward.ContentId) ||
                           string.Equals(reward.ContentId, GoldShopProductContentId, StringComparison.Ordinal),
                        $"Tower '{tower.Id}' stage '{stage.Id}' references missing reward item '{reward.ContentId}'.");
                    Ensure(reward.Probability >= 0d && reward.Probability <= 1d,
                        $"Tower '{tower.Id}' stage '{stage.Id}' reward '{reward.ContentId}' has invalid probability '{reward.Probability}'.");
                    Ensure(reward.MaxClaims is null or >= 0,
                        $"Tower '{tower.Id}' stage '{stage.Id}' reward '{reward.ContentId}' has invalid maxClaims '{reward.MaxClaims}'.");
                }

                foreach (var achievementId in stage.AchievementIds)
                {
                    Ensure(!string.IsNullOrWhiteSpace(achievementId),
                        $"Tower '{tower.Id}' stage '{stage.Id}' has empty achievement id.");

                    var resourceId = AchievementResourcePrefix + achievementId;
                    if (!repository.Resources.TryGetValue(resourceId, out var resource))
                    {
                        throw new ContentLoadException(ContentDiagnosticCodes.MissingReference, 
                            $"Tower '{tower.Id}' stage '{stage.Id}' references missing achievement resource '{resourceId}'.");
                    }

                    Ensure(string.Equals(resource.Group, AchievementResourceGroup, StringComparison.Ordinal),
                        $"Tower '{tower.Id}' stage '{stage.Id}' achievement '{achievementId}' must resolve to a '{AchievementResourceGroup}' resource.");
                }
            }
        }
    }

    private static void ValidateAlchemyRecipes(InMemoryContentRepository repository)
    {
        foreach (var recipe in repository.AlchemyRecipes.Values)
        {
            Ensure(!string.IsNullOrWhiteSpace(recipe.Id), "AlchemyRecipe definition has empty id.");
            Ensure(!string.IsNullOrWhiteSpace(recipe.Name), $"AlchemyRecipe '{recipe.Id}' has empty name.");
            Ensure(!string.IsNullOrWhiteSpace(recipe.ResultItemId), $"AlchemyRecipe '{recipe.Id}' has empty resultItemId.");
            EnsureReference(repository.Items.ContainsKey(recipe.ResultItemId),
                $"AlchemyRecipe '{recipe.Id}' references missing result item '{recipe.ResultItemId}'.");
            Ensure(recipe.RecipeLevel > 0, $"AlchemyRecipe '{recipe.Id}' recipeLevel must be positive.");
            Ensure(recipe.RequiredAlchemyLevel > 0, $"AlchemyRecipe '{recipe.Id}' requiredAlchemyLevel must be positive.");
            Ensure(recipe.BaseSuccessRate >= 0d && recipe.BaseSuccessRate <= 1d,
                $"AlchemyRecipe '{recipe.Id}' baseSuccessRate must be between 0 and 1.");
            Ensure(recipe.Materials.Count > 0, $"AlchemyRecipe '{recipe.Id}' must declare materials.");

            var materialIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var material in recipe.Materials)
            {
                Ensure(!string.IsNullOrWhiteSpace(material.ItemId),
                    $"AlchemyRecipe '{recipe.Id}' has material with empty itemId.");
                Ensure(materialIds.Add(material.ItemId),
                    $"AlchemyRecipe '{recipe.Id}' has duplicated material '{material.ItemId}'.");
                Ensure(material.Quantity > 0,
                    $"AlchemyRecipe '{recipe.Id}' material '{material.ItemId}' quantity must be positive.");
                EnsureReference(repository.Items.ContainsKey(material.ItemId),
                    $"AlchemyRecipe '{recipe.Id}' references missing material item '{material.ItemId}'.");
            }
        }
    }

    private static void ValidateActivities(InMemoryContentRepository repository)
    {
        foreach (var activity in repository.Activities.Values)
        {
            Ensure(!string.IsNullOrWhiteSpace(activity.Id), "Activity has empty id.");
            Ensure(!string.IsNullOrWhiteSpace(activity.Name), $"Activity '{activity.Id}' has empty name.");
            Ensure(activity.MaxCompletions > 0, $"Activity '{activity.Id}' maxCompletions must be positive.");
            Ensure(activity.PointsReward >= 0, $"Activity '{activity.Id}' pointsReward must not be negative.");
            Ensure(activity.ExpReward >= 0, $"Activity '{activity.Id}' expReward must not be negative.");
        }
    }

    private static void ValidateMounts(InMemoryContentRepository repository)
    {
        foreach (var mount in repository.Mounts.Values)
        {
            Ensure(!string.IsNullOrWhiteSpace(mount.Id), "Mount has empty id.");
            Ensure(!string.IsNullOrWhiteSpace(mount.Name), $"Mount '{mount.Id}' has empty name.");
            Ensure(mount.SpeedBonus > 0, $"Mount '{mount.Id}' speed bonus must be positive.");
            Ensure(mount.Stamina > 0, $"Mount '{mount.Id}' stamina must be positive.");
        }
    }

    private static void ValidateQuests(InMemoryContentRepository repository)
    {
        foreach (var quest in repository.Quests.Values)
        {
            Ensure(!string.IsNullOrWhiteSpace(quest.Id), "Quest definition has empty id.");
            Ensure(!string.IsNullOrWhiteSpace(quest.Name), $"Quest '{quest.Id}' has empty name.");
            Ensure(!string.IsNullOrWhiteSpace(quest.Description), $"Quest '{quest.Id}' has empty description.");
            Ensure(Enum.IsDefined(quest.Type), $"Quest '{quest.Id}' has unsupported type '{quest.Type}'.");
            Ensure(quest.RequiredLevel >= 0, $"Quest '{quest.Id}' requiredLevel must be non-negative.");
            Ensure(quest.TimeLimitHours >= 0d, $"Quest '{quest.Id}' timeLimitHours must be non-negative.");
            Ensure(quest.Objectives.Count > 0, $"Quest '{quest.Id}' must declare objectives.");

            var objectiveIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var objective in quest.Objectives)
            {
                Ensure(!string.IsNullOrWhiteSpace(objective.Id),
                    $"Quest '{quest.Id}' has objective with empty id.");
                Ensure(objectiveIds.Add(objective.Id),
                    $"Quest '{quest.Id}' has duplicated objective '{objective.Id}'.");
                Ensure(Enum.IsDefined(objective.Type),
                    $"Quest '{quest.Id}' objective '{objective.Id}' has unsupported type '{objective.Type}'.");
                Ensure(!string.IsNullOrWhiteSpace(objective.TargetId),
                    $"Quest '{quest.Id}' objective '{objective.Id}' has empty targetId.");
                Ensure(objective.RequiredCount > 0,
                    $"Quest '{quest.Id}' objective '{objective.Id}' requiredCount must be positive.");
                Ensure(!string.IsNullOrWhiteSpace(objective.Description),
                    $"Quest '{quest.Id}' objective '{objective.Id}' has empty description.");
            }

            if (quest.Generation is { } generation)
            {
                Ensure(quest.IsRepeatable, $"Quest '{quest.Id}' generation requires isRepeatable=true.");
                Ensure(generation.ObjectivePool.Count > 0,
                    $"Quest '{quest.Id}' generation objectivePool must not be empty.");
                Ensure(generation.MinObjectives > 0,
                    $"Quest '{quest.Id}' generation minObjectives must be positive.");
                Ensure(generation.MaxObjectives >= generation.MinObjectives,
                    $"Quest '{quest.Id}' generation maxObjectives must be greater than or equal to minObjectives.");
                Ensure(generation.MinRequiredCount > 0,
                    $"Quest '{quest.Id}' generation minRequiredCount must be positive.");
                Ensure(generation.MaxRequiredCount >= generation.MinRequiredCount,
                    $"Quest '{quest.Id}' generation maxRequiredCount must be greater than or equal to minRequiredCount.");
                var poolIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var objective in generation.ObjectivePool)
                {
                    Ensure(poolIds.Add(objective.Id),
                        $"Quest '{quest.Id}' generation objectivePool duplicates '{objective.Id}'.");
                    Ensure(Enum.IsDefined(objective.Type),
                        $"Quest '{quest.Id}' generation objective '{objective.Id}' has unsupported type '{objective.Type}'.");
                    Ensure(!string.IsNullOrWhiteSpace(objective.TargetId),
                        $"Quest '{quest.Id}' generation objective '{objective.Id}' has empty targetId.");
                }
                Ensure(generation.MaxObjectives <= generation.ObjectivePool.Count,
                    $"Quest '{quest.Id}' generation maxObjectives exceeds objectivePool size.");
            }

            foreach (var prerequisiteId in quest.PrerequisiteQuestIds ?? [])
            {
                EnsureReference(repository.Quests.ContainsKey(prerequisiteId),
                    $"Quest '{quest.Id}' references missing prerequisite quest '{prerequisiteId}'.");
            }

            if (quest.Reward.Items is not null)
            {
                foreach (var rewardItem in quest.Reward.Items)
                {
                    Ensure(!string.IsNullOrWhiteSpace(rewardItem.ItemId), $"Quest '{quest.Id}' has reward item with empty id.");
                    Ensure(rewardItem.Quantity > 0, $"Quest '{quest.Id}' reward item '{rewardItem.ItemId}' quantity must be positive.");
                    EnsureReference(repository.Items.ContainsKey(rewardItem.ItemId),
                        $"Quest '{quest.Id}' references missing reward item '{rewardItem.ItemId}'.");
                }
            }
        }
    }

    private static void ValidateFormations(InMemoryContentRepository repository)
    {
        foreach (var formation in repository.Formations.Values)
        {
            Ensure(!string.IsNullOrWhiteSpace(formation.Id), "Formation definition has empty id.");
            Ensure(!string.IsNullOrWhiteSpace(formation.Name), $"Formation '{formation.Id}' has empty name.");
            Ensure(Enum.IsDefined(formation.Category),
                $"Formation '{formation.Id}' has unsupported category '{formation.Category}'.");
            Ensure(Enum.IsDefined(formation.Grade),
                $"Formation '{formation.Id}' has unsupported grade '{formation.Grade}'.");
            Ensure(formation.RequiredLevel >= 0, $"Formation '{formation.Id}' requiredLevel must be non-negative.");
            Ensure(formation.MinMembers > 0, $"Formation '{formation.Id}' minMembers must be positive.");
            Ensure(formation.MaxMembers >= formation.MinMembers,
                $"Formation '{formation.Id}' maxMembers must be greater than or equal to minMembers.");
            Ensure(formation.SetupTimeMinutes >= 0,
                $"Formation '{formation.Id}' setupTimeMinutes must be non-negative.");
            Ensure(formation.HourlyCost >= 0, $"Formation '{formation.Id}' hourlyCost must be non-negative.");
            Ensure(formation.Bonuses.Count > 0, $"Formation '{formation.Id}' must declare bonuses.");
        }
    }

    private static void ValidateDungeons(InMemoryContentRepository repository)
    {
        foreach (var dungeon in repository.Dungeons.Values)
        {
            Ensure(!string.IsNullOrWhiteSpace(dungeon.Id), "Dungeon definition has empty id.");
            Ensure(!string.IsNullOrWhiteSpace(dungeon.Name), $"Dungeon '{dungeon.Id}' has empty name.");
            Ensure(!string.IsNullOrWhiteSpace(dungeon.Description), $"Dungeon '{dungeon.Id}' has empty description.");
            Ensure(Enum.IsDefined(dungeon.Difficulty),
                $"Dungeon '{dungeon.Id}' has unsupported difficulty '{dungeon.Difficulty}'.");
            Ensure(dungeon.RequiredLevel >= 0, $"Dungeon '{dungeon.Id}' requiredLevel must be non-negative.");
            Ensure(dungeon.MaxAttemptsPerDay > 0, $"Dungeon '{dungeon.Id}' maxAttemptsPerDay must be positive.");
            Ensure(dungeon.Rooms.Count > 0, $"Dungeon '{dungeon.Id}' must declare rooms.");

            var roomIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var room in dungeon.Rooms)
            {
                Ensure(!string.IsNullOrWhiteSpace(room.Id), $"Dungeon '{dungeon.Id}' has room with empty id.");
                Ensure(roomIds.Add(room.Id), $"Dungeon '{dungeon.Id}' has duplicated room '{room.Id}'.");
                Ensure(!string.IsNullOrWhiteSpace(room.Name),
                    $"Dungeon '{dungeon.Id}' room '{room.Id}' has empty name.");
                Ensure(!string.IsNullOrWhiteSpace(room.Description),
                    $"Dungeon '{dungeon.Id}' room '{room.Id}' has empty description.");
                if (!string.IsNullOrWhiteSpace(room.BattleId))
                {
                    EnsureReference(repository.BattleEncounters.ContainsKey(room.BattleId),
                        $"Dungeon '{dungeon.Id}' room '{room.Id}' references missing battle encounter '{room.BattleId}'.");
                }

                foreach (var rewardItemId in room.RewardItemIds ?? [])
                {
                    EnsureReference(repository.Items.ContainsKey(rewardItemId),
                        $"Dungeon '{dungeon.Id}' room '{room.Id}' references missing reward item '{rewardItemId}'.");
                }
            }

            if (!string.IsNullOrWhiteSpace(dungeon.BossRoomId))
            {
                Ensure(roomIds.Contains(dungeon.BossRoomId),
                    $"Dungeon '{dungeon.Id}' references missing boss room '{dungeon.BossRoomId}'.");
            }
        }
    }

    private static void ValidateStoryBeats(InMemoryContentRepository repository)
    {
        foreach (var beat in repository.StoryBeats.Values)
        {
            Ensure(!string.IsNullOrWhiteSpace(beat.Id), "StoryBeat definition has empty id.");
            Ensure(!string.IsNullOrWhiteSpace(beat.SegmentId),
                $"StoryBeat '{beat.Id}' has empty segmentId.");
            EnsureReference(repository.StorySegments.ContainsKey(beat.SegmentId),
                $"StoryBeat '{beat.Id}' references missing story segment '{beat.SegmentId}'.");

            var prerequisiteIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var prerequisiteId in beat.PrerequisiteBeatIds)
            {
                Ensure(!string.IsNullOrWhiteSpace(prerequisiteId),
                    $"StoryBeat '{beat.Id}' has empty prerequisite beat id.");
                Ensure(!string.Equals(beat.Id, prerequisiteId, StringComparison.Ordinal),
                    $"StoryBeat '{beat.Id}' cannot depend on itself.");
                Ensure(prerequisiteIds.Add(prerequisiteId),
                    $"StoryBeat '{beat.Id}' has duplicated prerequisite beat '{prerequisiteId}'.");
                EnsureReference(repository.StoryBeats.ContainsKey(prerequisiteId),
                    $"StoryBeat '{beat.Id}' references missing prerequisite beat '{prerequisiteId}'.");
            }

            var flags = new HashSet<string>(StringComparer.Ordinal);
            foreach (var flag in beat.SetFlags)
            {
                Ensure(!string.IsNullOrWhiteSpace(flag),
                    $"StoryBeat '{beat.Id}' has empty set flag.");
                Ensure(flags.Add(flag),
                    $"StoryBeat '{beat.Id}' has duplicated set flag '{flag}'.");
            }

            if (beat.Quest is not { } quest)
            {
                continue;
            }

            Ensure(!string.IsNullOrWhiteSpace(quest.QuestId),
                $"StoryBeat '{beat.Id}' quest has empty questId.");
            EnsureReference(repository.Quests.TryGetValue(quest.QuestId, out var questDefinition),
                $"StoryBeat '{beat.Id}' references missing quest '{quest.QuestId}'.");
            foreach (var advance in quest.Advances)
            {
                Ensure(!string.IsNullOrWhiteSpace(advance.ObjectiveId),
                    $"StoryBeat '{beat.Id}' quest advance has empty objectiveId.");
                Ensure(advance.Amount > 0,
                    $"StoryBeat '{beat.Id}' quest advance '{advance.ObjectiveId}' amount must be positive.");
                Ensure(questDefinition!.Objectives.Any(objective =>
                        string.Equals(objective.Id, advance.ObjectiveId, StringComparison.Ordinal)),
                    $"StoryBeat '{beat.Id}' quest '{quest.QuestId}' references missing objective '{advance.ObjectiveId}'.");
            }
        }
    }

    private static void ValidateEndings(InMemoryContentRepository repository)
    {
        foreach (var ending in repository.Endings.Values)
        {
            Ensure(!string.IsNullOrWhiteSpace(ending.Id), "Ending definition has empty id.");
            if (!string.IsNullOrWhiteSpace(ending.SegmentId))
            {
                EnsureReference(repository.StorySegments.ContainsKey(ending.SegmentId),
                    $"Ending '{ending.Id}' references missing story segment '{ending.SegmentId}'.");
            }

            for (var index = 0; index < ending.Conditions.Count; index++)
            {
                ValidateEndingCondition(ending, ending.Conditions[index], index);
            }
        }
    }

    private static void ValidateEndingCondition(
        EndingDefinition ending,
        EndingConditionDefinition condition,
        int index)
    {
        Ensure(!string.IsNullOrWhiteSpace(condition.Type),
            $"Ending '{ending.Id}' condition[{index}] has empty type.");

        switch (condition.Type.Trim().ToLowerInvariant())
        {
            case EndingConditionTypes.Always:
            case EndingConditionTypes.RomanceConflictReady:
            case EndingConditionTypes.MoralityAtLeast:
            case EndingConditionTypes.MoralityLessThan:
                break;
            case EndingConditionTypes.StoryFlag:
            case EndingConditionTypes.QuestCompleted:
            case EndingConditionTypes.BeatCompleted:
                Ensure(!string.IsNullOrWhiteSpace(condition.Value),
                    $"Ending '{ending.Id}' condition[{index}] '{condition.Type}' requires value.");
                break;
            case EndingConditionTypes.RomanceAffectionAtLeast:
            case EndingConditionTypes.RomanceTrustAtLeast:
            case EndingConditionTypes.RomanceJealousyAtLeast:
            case EndingConditionTypes.RomanceLocked:
            case EndingConditionTypes.RomanceBroken:
                Ensure(!string.IsNullOrWhiteSpace(condition.TargetId),
                    $"Ending '{ending.Id}' condition[{index}] '{condition.Type}' requires targetId.");
                break;
            case EndingConditionTypes.RomanceStage:
            case EndingConditionTypes.RomanceStageAtLeast:
            case EndingConditionTypes.RomanceFlag:
                Ensure(!string.IsNullOrWhiteSpace(condition.TargetId),
                    $"Ending '{ending.Id}' condition[{index}] '{condition.Type}' requires targetId.");
                Ensure(!string.IsNullOrWhiteSpace(condition.Value),
                    $"Ending '{ending.Id}' condition[{index}] '{condition.Type}' requires value.");
                break;
            default:
                throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, 
                    $"Ending '{ending.Id}' condition[{index}] has unsupported type '{condition.Type}'.");
        }
    }

    private static void ValidateLegendSkills(InMemoryContentRepository repository)
    {
        var skillIds = repository.ExternalSkills.Keys
            .Concat(repository.ExternalSkills.Values.SelectMany(skill => skill.FormSkills.Select(form => form.Id)))
            .Concat(repository.InternalSkills.Keys)
            .Concat(repository.InternalSkills.Values.SelectMany(skill => skill.FormSkills.Select(form => form.Id)))
            .ToHashSet(StringComparer.Ordinal);
        var externalSkillIds = repository.ExternalSkills.Keys.ToHashSet(StringComparer.Ordinal);
        var internalSkillIds = repository.InternalSkills.Keys.ToHashSet(StringComparer.Ordinal);
        var specialSkillIds = repository.SpecialSkills.Keys.ToHashSet(StringComparer.Ordinal);
        var talentIds = repository.Talents.Keys.ToHashSet(StringComparer.Ordinal);

        foreach (var legend in repository.LegendSkills)
        {
            Ensure(skillIds.Contains(legend.StartSkill), $"LegendSkill '{legend.Id}' references missing start skill '{legend.StartSkill}'.");
            Ensure(legend.Probability >= 0d && legend.Probability <= 1d, $"LegendSkill '{legend.Id}' has invalid probability '{legend.Probability}'.");
            Ensure(legend.RequiredLevel >= 1, $"LegendSkill '{legend.Id}' has invalid minimum level '{legend.RequiredLevel}'.");

            foreach (var condition in legend.Conditions)
            {
                switch (condition)
                {
                    case RequiredExternalSkillLevelLegendConditionDefinition externalSkill:
                        Ensure(externalSkillIds.Contains(externalSkill.TargetId), $"LegendSkill '{legend.Id}' references missing external skill '{externalSkill.TargetId}'.");
                        Ensure(externalSkill.Level >= 0, $"LegendSkill '{legend.Id}' has invalid external skill requirement level '{externalSkill.Level}'.");
                        break;
                    case RequiredInternalSkillLevelLegendConditionDefinition internalSkill:
                        Ensure(internalSkillIds.Contains(internalSkill.TargetId), $"LegendSkill '{legend.Id}' references missing internal skill '{internalSkill.TargetId}'.");
                        Ensure(internalSkill.Level >= 0, $"LegendSkill '{legend.Id}' has invalid internal skill requirement level '{internalSkill.Level}'.");
                        break;
                    case RequiredSpecialSkillLegendConditionDefinition specialSkill:
                        Ensure(specialSkillIds.Contains(specialSkill.TargetId), $"LegendSkill '{legend.Id}' references missing special skill '{specialSkill.TargetId}'.");
                        break;
                    case RequiredTalentLegendConditionDefinition talent:
                        Ensure(talentIds.Contains(talent.TargetId), $"LegendSkill '{legend.Id}' references missing talent '{talent.TargetId}'.");
                        break;
                }
            }
        }
    }

    private static void ValidateStoryContent(InMemoryContentRepository repository)
    {
        ValidateStoryPrograms(repository);
        ValidateInteractionFlowReferences(repository);
    }

    private static void ValidateStoryPrograms(InMemoryContentRepository repository)
    {
        foreach (var entry in repository.StorySegments.Values)
        {
            ValidateStorySteps(entry.Segment.Steps, repository, $"Story segment '{entry.Id}'");
        }
    }

    private static void ValidateStorySteps(
        IReadOnlyList<StoryDsl.StoryStep> steps,
        InMemoryContentRepository repository,
        string ownerName)
    {
        foreach (var step in steps)
        {
            switch (step)
            {
                case StoryDsl.DialogueStep:
                case StoryDsl.CommandStep:
                    break;
                case StoryDsl.JumpStep jump:
                    EnsureReference(repository.StorySegments.ContainsKey(jump.Target),
                        $"{ownerName} jumps to missing story segment '{jump.Target}'.");
                    break;
                case StoryDsl.ChoiceStep choice:
                    Ensure(choice.Options.Count > 0, $"{ownerName} has choice without options.");
                    foreach (var option in choice.Options)
                    {
                        ValidateStorySteps(option.Steps, repository, $"{ownerName} choice option '{option.Text}'");
                    }

                    break;
                case StoryDsl.InteractionStep interaction when interaction.Kind == "battle":
                    var encounterId = interaction.Properties["encounterId"].Text!;
                    EnsureReference(repository.BattleEncounters.ContainsKey(encounterId),
                        $"{ownerName} references missing battle encounter '{encounterId}'.");
                    Ensure(interaction.Outcomes.Count > 0, $"{ownerName} battle encounter '{encounterId}' has no outcomes.");
                    foreach (var (outcome, outcomeSteps) in interaction.Outcomes)
                    {
                        ValidateStorySteps(outcomeSteps, repository, $"{ownerName} battle encounter '{encounterId}' outcome '{outcome}'");
                    }

                    break;
                case StoryDsl.BranchStep branch:
                    Ensure(branch.Cases.Count > 0, $"{ownerName} has branch without cases.");
                    foreach (var branchCase in branch.Cases)
                    {
                        ValidateStorySteps(branchCase.Steps, repository, ownerName);
                    }

                    if (branch.Fallback is not null)
                    {
                        ValidateStorySteps(branch.Fallback, repository, $"{ownerName} branch fallback");
                    }

                    break;
                default:
                    throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, $"Unsupported story step type '{step.GetType().Name}'.");
            }
        }
    }

    private static void ValidateInteractionFlowReferences(InMemoryContentRepository repository)
    {
        foreach (var trigger in repository.WorldTriggers)
        {
            ValidateInteractionFlowReference(
                repository,
                trigger.Type,
                trigger.TargetId,
                $"World trigger '{trigger.Id}'");
        }

        foreach (var map in repository.Maps.Values)
        {
            foreach (var location in map.Locations)
            {
                for (var index = 0; index < location.Events.Count; index++)
                {
                    var mapEvent = location.Events[index];
                    ValidateInteractionExecutionPolicy(
                        mapEvent.Execution,
                        $"Map '{map.Id}' location '{location.Id}' event {index} execution");
                    ValidateInteractionFlowReference(
                        repository,
                        mapEvent.Type,
                        mapEvent.TargetId,
                        $"Map '{map.Id}' location '{location.Id}' event {index} '{mapEvent.Type}'");
                }
            }
        }
    }

    private static void ValidateInteractionFlowReference(
        InMemoryContentRepository repository,
        InteractionFlowDefinition flow,
        string ownerName)
    {
        ArgumentNullException.ThrowIfNull(flow);
        ValidateInteractionFlowReference(repository, flow.Type, flow.TargetId, ownerName);
    }

    private static void ValidateInteractionFlowReference(
        InMemoryContentRepository repository,
        string type,
        string targetId,
        string ownerName)
    {
        var kind = InteractionFlowTypes.ResolveKind(type);
        Ensure(!string.IsNullOrWhiteSpace(type), $"{ownerName} has empty interaction type.");
        if (kind == InteractionFlowKind.Placeholder)
        {
            return;
        }

        if (InteractionFlowTypes.RequiresTarget(kind))
        {
            Ensure(!string.IsNullOrWhiteSpace(targetId),
                $"{ownerName} interaction '{type}' requires targetId.");
        }

        switch (kind)
        {
            case InteractionFlowKind.Map:
                EnsureReference(repository.Maps.ContainsKey(targetId),
                    $"{ownerName} references missing map '{targetId}'.");
                break;
            case InteractionFlowKind.Story:
                EnsureReference(repository.StorySegments.ContainsKey(targetId),
                    $"{ownerName} references missing story segment '{targetId}'.");
                break;
            case InteractionFlowKind.Shop:
                EnsureReference(repository.Shops.ContainsKey(targetId),
                    $"{ownerName} references missing shop '{targetId}'.");
                break;
            case InteractionFlowKind.Battle:
                EnsureReference(repository.BattleEncounters.ContainsKey(targetId),
                    $"{ownerName} references missing battle encounter or battle '{targetId}'.");
                break;
        }
    }
}
