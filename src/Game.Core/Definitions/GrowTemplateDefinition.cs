using Game.Core.Model;

namespace Game.Core.Definitions;

public sealed record GrowTemplateDefinition
{
    public required string Id { get; set; }

    public required string Name { get; set; }

    public IReadOnlyDictionary<StatType, int> StatGrowth { get; set; } = new Dictionary<StatType, int>();
}
