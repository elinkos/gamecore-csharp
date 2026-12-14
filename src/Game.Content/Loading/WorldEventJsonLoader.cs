using System.Text.Json;
using Game.Core.Event;
using Game.Core.Serialization;

namespace Game.Content.Loading;

public static class WorldEventJsonLoader
{
    public const string Format = "world_events.v1";

    public static IReadOnlyList<EventDefinition> LoadFromJson(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);

        var package = JsonSerializer.Deserialize(json, GameContentInternalJsonContext.PortableDefault.WorldEventPackageJson)
            ?? throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, "Structured world event package is empty.");
        ValidatePackage(package);

        var definitions = new List<EventDefinition>(package.Events.Count);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var ev in package.Events)
        {
            var id = RequireTrimmed(ev.Id, "Structured world event has empty id.");
            if (!ids.Add(id))
            {
                throw new ContentLoadException(ContentDiagnosticCodes.DuplicateDefinitionId, $"Structured world event '{id}' is duplicated.");
            }

            definitions.Add(new EventDefinition(
                Id: id,
                Name: RequireTrimmed(ev.Name, $"Structured world event '{id}' has empty name."),
                Description: RequireTrimmed(ev.Description, $"Structured world event '{id}' has empty description."),
                Trigger: ParseEventTrigger(ev.Trigger, id),
                Weight: ValidateWeight(ev.Weight, id),
                Once: ev.Once,
                Effects: BuildEffect(ev.Effects, id),
                Category: TrimToNull(ev.Category),
                SourceId: TrimToNull(ev.SourceId),
                PostDescription: TrimToNull(ev.PostDescription),
                IncludeCondition: BuildCondition(ev.Include, $"{id}.include", required: false),
                ExcludeCondition: BuildCondition(ev.Exclude, $"{id}.exclude", required: false),
                Branches: BuildBranches(ev.Branches, id)));
        }

        ValidateBranchTargets(definitions);
        return definitions;
    }

    private static void ValidatePackage(WorldEventPackageJson package)
    {
        if (!string.Equals(package.Format, Format, StringComparison.Ordinal))
        {
            throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, 
                $"Structured world event package format must be '{Format}'.");
        }

        if (package.Version != 1)
        {
            throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, 
                $"Structured world event package version '{package.Version}' is unsupported.");
        }

        if (package.Events is null || package.Events.Count == 0)
        {
            throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, "Structured world event package has no events.");
        }
    }

    private static EventTrigger ParseEventTrigger(string? rawTrigger, string eventId)
    {
        var trigger = RequireTrimmed(rawTrigger, $"Structured world event '{eventId}' has empty trigger.");
        var normalized = NormalizeToken(trigger);
        foreach (var value in Enum.GetValues<EventTrigger>())
        {
            if (NormalizeToken(value.ToString()) == normalized)
            {
                return value;
            }
        }

        throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, 
            $"Structured world event '{eventId}' has unsupported trigger '{trigger}'.");
    }

    private static int ValidateWeight(int weight, string eventId)
    {
        if (weight < 0)
        {
            throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, 
                $"Structured world event '{eventId}' weight must be non-negative.");
        }

        return weight;
    }

    private static EventEffect? BuildEffect(WorldEventEffectJson? effects, string eventId)
    {
        if (effects is null)
        {
            return null;
        }

        var statChanges = BuildDeltaMap(effects.Stats, $"{eventId}.effects.stats");
        var resourceChanges = BuildDeltaMap(effects.Resources, $"{eventId}.effects.resources");
        var inventoryChanges = BuildDeltaMap(effects.Inventory, $"{eventId}.effects.inventory");
        var lifeAttributeChanges = BuildDeltaMap(effects.LifeAttributes, $"{eventId}.effects.lifeAttributes");
        var setFlag = TrimToNull(effects.SetFlag);
        if (effects.SetFlagValue is not null && setFlag is null)
        {
            throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, 
                $"Structured world event '{eventId}' effects.setFlagValue requires effects.setFlag.");
        }

        if (statChanges is null &&
            resourceChanges is null &&
            inventoryChanges is null &&
            lifeAttributeChanges is null &&
            setFlag is null)
        {
            return null;
        }

        return new EventEffect(
            StatChanges: statChanges,
            ResourceChanges: resourceChanges,
            InventoryChanges: inventoryChanges,
            SetFlag: setFlag,
            SetFlagValue: effects.SetFlagValue,
            LifeAttributeChanges: lifeAttributeChanges);
    }

    private static Dictionary<string, int>? BuildDeltaMap(
        Dictionary<string, int>? raw,
        string ownerName)
    {
        if (raw is null || raw.Count == 0)
        {
            return null;
        }

        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (rawKey, value) in raw)
        {
            var key = RequireTrimmed(rawKey, $"{ownerName} has empty key.");
            if (value == 0)
            {
                throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, $"{ownerName}.{key} has zero delta.");
            }

            if (!result.TryAdd(key, value))
            {
                throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, $"{ownerName} has duplicated key '{key}'.");
            }
        }

        return result;
    }

    private static IReadOnlyList<EventBranchDefinition>? BuildBranches(
        IReadOnlyList<WorldEventBranchJson>? branches,
        string eventId)
    {
        if (branches is null || branches.Count == 0)
        {
            return null;
        }

        var definitions = new List<EventBranchDefinition>(branches.Count);
        for (var i = 0; i < branches.Count; i++)
        {
            var branch = branches[i];
            var ownerName = $"{eventId}.branches[{i}]";
            var targetEventId = RequireTrimmed(
                branch.TargetEventId,
                $"Structured world event '{eventId}' branch {i} has empty targetEventId.");
            var condition = BuildCondition(branch.When, $"{ownerName}.when", required: true)!;
            definitions.Add(new EventBranchDefinition(condition, targetEventId));
        }

        return definitions;
    }

    private static EventConditionExpression? BuildCondition(
        WorldEventConditionJson? condition,
        string ownerName,
        bool required)
    {
        if (condition is null)
        {
            if (required)
            {
                throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, $"Structured world event condition '{ownerName}' is required.");
            }

            return null;
        }

        var rawType = RequireTrimmed(condition.Type, $"Structured world event condition '{ownerName}' has empty type.");
        return NormalizeToken(rawType) switch
        {
            "always" => new EventConditionAlways(),
            "never" => new EventConditionNever(),
            "all" => new EventConditionAll(BuildConditionList(condition.Conditions, ownerName)),
            "any" => new EventConditionAny(BuildConditionList(condition.Conditions, ownerName)),
            "not" => new EventConditionNot(BuildCondition(condition.Condition, $"{ownerName}.condition", required: true)!),
            "lifeattribute" => new EventLifeAttributeCondition(
                RequireTrimmed(condition.AttributeId, $"Structured world event condition '{ownerName}' has empty attributeId."),
                ParseComparisonOperator(condition.Op, ownerName),
                condition.Value ?? throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, 
                    $"Structured world event condition '{ownerName}' requires value.")),
            "eventseenany" => new EventSeenAnyCondition(BuildStringList(condition.EventIds, $"{ownerName}.eventIds")),
            "traitany" => new EventTraitAnyCondition(BuildStringList(condition.TraitIds, $"{ownerName}.traitIds")),
            _ => throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, 
                $"Structured world event condition '{ownerName}' has unsupported type '{rawType}'."),
        };
    }

    private static IReadOnlyList<EventConditionExpression> BuildConditionList(
        IReadOnlyList<WorldEventConditionJson>? conditions,
        string ownerName)
    {
        if (conditions is null || conditions.Count == 0)
        {
            throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, 
                $"Structured world event condition '{ownerName}' must declare at least one nested condition.");
        }

        var result = new List<EventConditionExpression>(conditions.Count);
        for (var i = 0; i < conditions.Count; i++)
        {
            result.Add(BuildCondition(conditions[i], $"{ownerName}.conditions[{i}]", required: true)!);
        }

        return result;
    }

    private static IReadOnlyList<string> BuildStringList(IReadOnlyList<string>? rawValues, string ownerName)
    {
        if (rawValues is null || rawValues.Count == 0)
        {
            throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, $"{ownerName} must declare at least one value.");
        }

        var values = new List<string>(rawValues.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < rawValues.Count; i++)
        {
            var value = RequireTrimmed(rawValues[i], $"{ownerName}[{i}] is empty.");
            if (!seen.Add(value))
            {
                throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, $"{ownerName} contains duplicated value '{value}'.");
            }

            values.Add(value);
        }

        return values;
    }

    private static EventComparisonOperator ParseComparisonOperator(string? rawOperator, string ownerName)
    {
        var op = RequireTrimmed(rawOperator, $"Structured world event condition '{ownerName}' has empty op.");
        return op.Trim().ToLowerInvariant() switch
        {
            "<" or "lt" => EventComparisonOperator.LessThan,
            "<=" or "lte" or "le" => EventComparisonOperator.LessThanOrEqual,
            ">" or "gt" => EventComparisonOperator.GreaterThan,
            ">=" or "gte" or "ge" => EventComparisonOperator.GreaterThanOrEqual,
            "==" or "=" or "eq" => EventComparisonOperator.Equal,
            "!=" or "<>" or "ne" or "neq" => EventComparisonOperator.NotEqual,
            _ => throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, 
                $"Structured world event condition '{ownerName}' has unsupported op '{op}'."),
        };
    }

    private static void ValidateBranchTargets(IReadOnlyList<EventDefinition> definitions)
    {
        var ids = definitions.Select(static definition => definition.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var definition in definitions)
        {
            if (definition.Branches is not { Count: > 0 })
            {
                continue;
            }

            foreach (var branch in definition.Branches)
            {
                if (!ids.Contains(branch.TargetEventId))
                {
                    throw new ContentLoadException(ContentDiagnosticCodes.MissingReference, 
                        $"Structured world event '{definition.Id}' branch references missing event '{branch.TargetEventId}'.");
                }
            }
        }
    }

    private static string RequireTrimmed(string? value, string message)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, message);
        }

        return value.Trim();
    }

    private static string? TrimToNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string NormalizeToken(string value) =>
        value.Trim().Replace("_", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal)
            .ToLowerInvariant();

    internal sealed class WorldEventPackageJson
    {
        public string Format { get; set; } = string.Empty;
        public int Version { get; set; }
        public string? Source { get; set; }
        public List<WorldEventJson> Events { get; set; } = [];
    }

    internal sealed class WorldEventJson
    {
        public string? Id { get; set; }
        public string? SourceId { get; set; }
        public string? Name { get; set; }
        public string? Description { get; set; }
        public string? PostDescription { get; set; }
        public string? Trigger { get; set; }
        public int Weight { get; set; } = 100;
        public bool Once { get; set; }
        public string? Category { get; set; }
        public WorldEventConditionJson? Include { get; set; }
        public WorldEventConditionJson? Exclude { get; set; }
        public List<WorldEventBranchJson>? Branches { get; set; }
        public WorldEventEffectJson? Effects { get; set; }
    }

    internal sealed class WorldEventBranchJson
    {
        public WorldEventConditionJson? When { get; set; }
        public string? TargetEventId { get; set; }
    }

    internal sealed class WorldEventConditionJson
    {
        public string? Type { get; set; }
        public List<WorldEventConditionJson>? Conditions { get; set; }
        public WorldEventConditionJson? Condition { get; set; }
        public string? AttributeId { get; set; }
        public string? Op { get; set; }
        public int? Value { get; set; }
        public List<string>? EventIds { get; set; }
        public List<string>? TraitIds { get; set; }
    }

    internal sealed class WorldEventEffectJson
    {
        public Dictionary<string, int>? Stats { get; set; }
        public Dictionary<string, int>? Resources { get; set; }
        public Dictionary<string, int>? Inventory { get; set; }
        public Dictionary<string, int>? LifeAttributes { get; set; }
        public string? SetFlag { get; set; }
        public bool? SetFlagValue { get; set; }
    }
}
