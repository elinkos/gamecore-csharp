using System.Text.Json;
using System.Text.Json.Serialization;
using Game.Core.Definitions;
using Game.Core.Serialization;

namespace Game.Content.Loading;

public static class WorldDataJsonLoader
{
    public static List<WorldZoneDefinition> LoadZonesFromJson(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        var zones = JsonSerializer.Deserialize(json, GameContentInternalJsonContext.PortableDefault.ListWorldZoneJson)
            ?? throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, "World zones file is empty.");
        return zones
            .Select(static zone => new WorldZoneDefinition
            {
                Id = zone.Id,
                Name = zone.Name,
                Type = zone.Type,
                Tier = zone.Tier,
                Connects = zone.Connects ?? [],
            })
            .ToList();
    }

    public static List<WorldNpcDefinition> LoadNpcsFromJson(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        var npcs = JsonSerializer.Deserialize(json, GameContentInternalJsonContext.PortableDefault.ListWorldNpcJson)
            ?? throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, "World NPCs file is empty.");
        return npcs
            .Select(static npc => new WorldNpcDefinition
            {
                Id = npc.Id,
                Name = npc.Name,
                ZoneId = npc.Zone,
                Description = npc.Description,
                Level = npc.Level,
            })
            .ToList();
    }

    internal sealed record WorldZoneJson
    {
        public string Id { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public ZoneType Type { get; set; } = ZoneType.Wild;

        public int Tier { get; set; }

        public List<string>? Connects { get; set; }
    }

    internal sealed record WorldNpcJson
    {
        public string Id { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public string Zone { get; set; } = string.Empty;

        [JsonPropertyName("desc")]
        public string Description { get; set; } = string.Empty;

        public int Level { get; set; }
    }
}
