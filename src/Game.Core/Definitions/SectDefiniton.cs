namespace Game.Core.Definitions;

public sealed record SectDefinition
{
    public required string Id { get; set; }

    public required string Name { get; set; }

    public string StoryId { get; set; } = "";

    public string PrimaryFocus { get; set; } = "";

    public string Description { get; set; } = "";

    public string? Portrait { get; set; }

    public IReadOnlyList<string> SignatureSkillNames { get; set; } = [];

    public IReadOnlyList<string> MasterNames { get; set; } = [];

    public string? Background { get; set; }

    public IReadOnlyList<string> TraitTags { get; set; } = [];
}
