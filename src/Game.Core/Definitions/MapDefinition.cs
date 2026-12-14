using System.Text.Json.Serialization;
using Game.Core.Model;

namespace Game.Core.Definitions;

public sealed record MapDefinition
{
    public required string Id { get; set; }

    public required string Name { get; set; }

    public MapKind Kind { get; set; } = MapKind.Small;

    public string? Description { get; set; }

    public string? Picture { get; set; }

    public IReadOnlyList<string> Musics { get; set; } = [];

    public IReadOnlyList<MapLocationDefinition> Locations { get; set; } = [];
}

public sealed record MapLocationDefinition
{
    public required string Id { get; set; }

    public string? Name { get; set; }

    public MapPosition? Position { get; set; }

    public string? Description { get; set; }

    public string? Picture { get; set; }

    public IReadOnlyList<MapEventDefinition> Events { get; set; } = [];
}

public sealed record MapEventDefinition
{
    public required string Type { get; set; }

    public string TargetId { get; set; } = "";

    public int Probability { get; set; }

    public RepeatMode RepeatMode { get; set; } = RepeatMode.Infinite;

    public string? Image { get; set; }

    public string? Description { get; set; }

    public InteractionExecutionPolicyDefinition Execution { get; set; } = new();

    public IReadOnlyList<MapEventConditionDefinition> Conditions { get; set; } = [];
}

public sealed record MapEventConditionDefinition
{
    public required string Type { get; set; }

    public string Value { get; set; } = "";
}

public enum RepeatMode
{
    [JsonStringEnumMemberName("once")]
    Once,
    [JsonStringEnumMemberName("infinite")]
    Infinite
}

public enum MapKind
{
    [JsonStringEnumMemberName("small")]
    Small,
    [JsonStringEnumMemberName("large")]
    Large,
}
