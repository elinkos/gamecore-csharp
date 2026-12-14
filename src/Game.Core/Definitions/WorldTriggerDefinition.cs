namespace Game.Core.Definitions;

public sealed record WorldTriggerDefinition
{
    public required string Id { get; set; }

    public required string Type { get; set; }

    public string TargetId { get; set; } = "";

    public int Probability { get; set; } = 100;

    public RepeatMode RepeatMode { get; set; } = RepeatMode.Once;

    public string? Description { get; set; }

    public IReadOnlyList<MapEventConditionDefinition> Conditions { get; set; } = [];
}
