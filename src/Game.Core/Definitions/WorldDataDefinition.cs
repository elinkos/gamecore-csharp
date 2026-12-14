namespace Game.Core.Definitions;

public enum ZoneType
{
    City,
    Sect,
    Wild,
    Secret,
    Dungeon,
    Heaven,
    Hell,
    Sea,
}

public sealed record WorldZoneDefinition
{
    public required string Id { get; set; }

    public required string Name { get; set; }

    public ZoneType Type { get; set; } = ZoneType.Wild;

    public int Tier { get; set; }

    public IReadOnlyList<string> Connects { get; set; } = [];
}

public sealed record WorldNpcDefinition
{
    public required string Id { get; set; }

    public required string Name { get; set; }

    public required string ZoneId { get; set; }

    public string Description { get; set; } = "";

    public int Level { get; set; }
}
