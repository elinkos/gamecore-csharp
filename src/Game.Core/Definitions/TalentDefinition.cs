using System.Text.Json.Serialization;
using Game.Core.Affix;

namespace Game.Core.Definitions;

public sealed record TalentDefinition: IAffixProvider
{
    public required string Id { get; set; }
    public required string Name { get; set; }
    public int Point { get; set; } = 0;
    public string Description { get; set; } = "";
    public IReadOnlyList<string> ReplaceTalentIds { get; set; } = [];
    [JsonIgnore]
    public ProviderKind ProviderKind { get; } = ProviderKind.Talent;
    public IReadOnlyList<AffixDefinition> Affixes { get; set; } = [];
}
