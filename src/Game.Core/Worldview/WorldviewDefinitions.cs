using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Game.Core.Worldview;

public sealed class WorldviewCatalogDefinition
{
    [JsonPropertyName("activeWorldview")]
    public string ActiveWorldviewId { get; init; } = string.Empty;

    public Dictionary<string, WorldviewDefinition> Worldviews { get; set; } = new(StringComparer.Ordinal);
}

public sealed class WorldviewDefinition
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Genre { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string NewbieVillage { get; set; } = string.Empty;
    public string GuideNpc { get; set; } = string.Empty;
    public string GuideNpcTitle { get; set; } = string.Empty;
    public string PowerTerm { get; set; } = string.Empty;
    public string CultivationTerm { get; set; } = string.Empty;
    public string RealmTerm { get; set; } = string.Empty;
    public List<string> Features { get; set; } = [];
    public WorldviewWorldDataDefinition WorldData { get; set; } = new();
    public Dictionary<string, string> Terms { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Settings { get; set; } = new(StringComparer.Ordinal);
    public JsonElement? Prologue { get; set; }
}

public sealed class WorldviewWorldDataDefinition
{
    public string? Directory { get; set; }
    public string? Zones { get; set; }
    public string? Npcs { get; set; }
    public string? Events { get; set; }
}

public interface IWorldviewRepository
{
    string ActiveWorldviewId { get; }
    WorldviewDefinition GetWorldview(string id);
    bool TryGetWorldview(string id, [NotNullWhen(true)] out WorldviewDefinition? worldview);
    IReadOnlyCollection<WorldviewDefinition> GetWorldviews();
}

public interface IHasWorldviewRepository
{
    IWorldviewRepository? WorldviewRepository { get; }
}

public static class WorldviewFeatureIds
{
    public const string JyxCore = "jyx_core";
    public const string LegacyStory = "legacy_story";
    public const string XianwuCultivation = "xianwu_cultivation";
    public const string LifeOrigin = "life_origin";
    public const string WorldEvents = "world_events";
    public const string SpecialBattle = "special_battle";
}
