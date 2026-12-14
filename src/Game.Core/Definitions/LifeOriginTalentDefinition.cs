namespace Game.Core.Definitions;

public sealed record LifeOriginTalentDefinition
{
    public required string Id { get; set; }
    public required string Name { get; set; }
    public string Description { get; set; } = string.Empty;
    public int Grade { get; set; }
    public int Weight { get; set; } = 1;
    public IReadOnlyList<string> ExclusiveTalentIds { get; set; } = [];
    public IReadOnlyDictionary<string, int> AttributeChanges { get; set; } =
        new Dictionary<string, int>(StringComparer.Ordinal);
    public int BonusStatPoints { get; set; }
    public IReadOnlyList<string> StoryFlags { get; set; } = [];
    public IReadOnlyList<string> Tags { get; set; } = [];
}
