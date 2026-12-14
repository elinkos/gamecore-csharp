using System.Text.Json;
using Game.Core.Definitions;
using Game.Core.Quest;
using Game.Core.Serialization;
using Game.Core.Story;
using StoryDsl;

namespace Game.Content.Loading;

public static class StoryContentDocumentLoader
{
    private static readonly StoryCompileOptions CompileOptions = new()
    {
        ValidateJumpTargets = false,
        AllowEmptyPresentationText = true,
        AllowedRootExtensions = new HashSet<string>(["beats", "quests", "mapEntries"], StringComparer.Ordinal),
        Schema = new StorySchema
        {
            RequireKnownCommands = false,
            RequireKnownPredicates = false,
        }.AddInteraction(new StoryInteractionSchema(
            "battle",
            new HashSet<string>(["encounterId"], StringComparer.Ordinal),
            new HashSet<string>(["applyResultProjection"], StringComparer.Ordinal),
            new HashSet<string>(["win", "lose", "timeout"], StringComparer.Ordinal))),
    };

    public static void AddToPackage(ContentPackage package, string scriptId, string json)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentException.ThrowIfNullOrWhiteSpace(scriptId);
        ArgumentException.ThrowIfNullOrWhiteSpace(json);

        var program = new StoryCompiler().Compile(scriptId, json, CompileOptions).RequireProgram();

        var metadata = JsonSerializer.Deserialize(json, GameContentInternalJsonContext.PortableDefault.StoryContentMetadata)
            ?? throw new ContentLoadException(ContentDiagnosticCodes.DeserializeFailed, $"Unable to deserialize story content document '{scriptId}'.");
        ValidateOwnedContent(scriptId, program, metadata);

        if (!package.StoryPrograms.TryAdd(scriptId, program))
        {
            throw new ContentLoadException(ContentDiagnosticCodes.DuplicateDefinitionId, $"Compiled story program '{scriptId}' is duplicated.");
        }

        package.StoryBeats.AddRange(metadata.Beats);
        package.Quests.AddRange(metadata.Quests);
        foreach (var entry in metadata.MapEntries)
        {
            AddMapEntry(package.Maps, scriptId, entry);
        }
    }

    private static void ValidateOwnedContent(
        string scriptId,
        StoryProgram program,
        StoryContentMetadata metadata)
    {
        var segments = program.Segments;
        var quests = metadata.Quests.ToDictionary(quest => quest.Id, StringComparer.Ordinal);
        foreach (var beat in metadata.Beats)
        {
            if (!segments.TryGetValue(beat.SegmentId, out var segment))
            {
                throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, 
                    $"Story content document '{scriptId}' beat '{beat.Id}' must reference a segment owned by the same document.");
            }

            if (!ContainsStringCommand(segment.Steps, "complete_beat", beat.Id))
            {
                throw new ContentLoadException(ContentDiagnosticCodes.MissingReference, 
                    $"Story content document '{scriptId}' segment '{beat.SegmentId}' does not complete its owned beat '{beat.Id}'.");
            }

            if (beat.Quest is not null && !quests.ContainsKey(beat.Quest.QuestId))
            {
                throw new ContentLoadException(ContentDiagnosticCodes.MissingReference, 
                    $"Story content document '{scriptId}' beat '{beat.Id}' references quest '{beat.Quest.QuestId}' " +
                    "that is not owned by the same document.");
            }
        }

        var ownedSegmentIds = metadata.Beats.Select(beat => beat.SegmentId).ToHashSet(StringComparer.Ordinal);
        foreach (var entry in metadata.MapEntries)
        {
            if (!ownedSegmentIds.Contains(entry.Event.TargetId))
            {
                throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, 
                    $"Story content document '{scriptId}' map entry target '{entry.Event.TargetId}' " +
                    "must reference a segment owned by a beat in the same document.");
            }
        }
    }

    private static bool ContainsStringCommand(
        IReadOnlyList<StoryDsl.StoryStep> steps,
        string commandName,
        string expectedArgument)
    {
        foreach (var step in steps)
        {
            switch (step)
            {
                case StoryDsl.CommandStep command when
                    command.Name == commandName &&
                    command.Arguments.Count > 0 &&
                    command.Arguments[0] is LiteralExpression { Value.Kind: StoryValueKind.String } literal &&
                    string.Equals(literal.Value.Text, expectedArgument, StringComparison.Ordinal):
                    return true;
                case StoryDsl.ChoiceStep choice when choice.Options.Any(option =>
                    ContainsStringCommand(option.Steps, commandName, expectedArgument)):
                    return true;
                case StoryDsl.BranchStep branch when
                    branch.Cases.Any(branchCase => ContainsStringCommand(branchCase.Steps, commandName, expectedArgument)) ||
                    branch.Fallback is not null && ContainsStringCommand(branch.Fallback, commandName, expectedArgument):
                    return true;
                case InteractionStep interaction when interaction.Outcomes.Values.Any(outcome =>
                    ContainsStringCommand(outcome, commandName, expectedArgument)):
                    return true;
            }
        }

        return false;
    }

    private static void AddMapEntry(
        List<MapDefinition> maps,
        string scriptId,
        StoryMapEntryDefinition entry)
    {
        var mapIndex = maps.FindIndex(map => string.Equals(map.Id, entry.MapId, StringComparison.Ordinal));
        if (mapIndex < 0)
        {
            throw new ContentLoadException(ContentDiagnosticCodes.MissingReference, 
                $"Story content document '{scriptId}' map entry references missing map '{entry.MapId}'.");
        }

        var map = maps[mapIndex];
        var locations = map.Locations.ToList();
        var locationIndex = locations.FindIndex(location =>
            string.Equals(location.Id, entry.LocationId, StringComparison.Ordinal));
        if (locationIndex < 0)
        {
            throw new ContentLoadException(ContentDiagnosticCodes.MissingReference, 
                $"Story content document '{scriptId}' map entry references missing location " +
                $"'{entry.MapId}/{entry.LocationId}'.");
        }

        var location = locations[locationIndex];
        var events = location.Events.ToList();
        if (string.IsNullOrWhiteSpace(entry.InsertAfterTargetId))
        {
            events.Add(entry.Event);
        }
        else
        {
            var anchorIndex = events.FindIndex(mapEvent =>
                string.Equals(mapEvent.TargetId, entry.InsertAfterTargetId, StringComparison.Ordinal));
            if (anchorIndex < 0)
            {
                throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, 
                    $"Story content document '{scriptId}' map entry cannot find insertion anchor " +
                    $"'{entry.InsertAfterTargetId}' in '{entry.MapId}/{entry.LocationId}'.");
            }

            events.Insert(anchorIndex + 1, entry.Event);
        }

        locations[locationIndex] = location with { Events = events };
        maps[mapIndex] = map with { Locations = locations };
    }

    internal sealed record StoryContentMetadata
    {
        public IReadOnlyList<StoryBeatDefinition> Beats { get; set; } = [];

        public IReadOnlyList<QuestDefinition> Quests { get; set; } = [];

        public IReadOnlyList<StoryMapEntryDefinition> MapEntries { get; set; } = [];
    }
}

public sealed record StoryMapEntryDefinition
{
    public required string MapId { get; set; }

    public required string LocationId { get; set; }

    public string InsertAfterTargetId { get; set; } = "";

    public required MapEventDefinition Event { get; set; }
}
