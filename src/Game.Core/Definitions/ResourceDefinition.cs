namespace Game.Core.Definitions;

public sealed record ResourceDefinition
{
    public required string Id { get; set; }

    public string? Group { get; set; }

    public string Value { get; set; } = "";
}

public sealed record GameTipDefinition
{
    public required string Id { get; set; }

    public required string Text { get; set; }
}
