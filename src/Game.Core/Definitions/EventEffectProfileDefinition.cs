namespace Game.Core.Definitions;

public sealed class EventEffectProfileDefinition
{
    public string Id { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public List<EventEffectRuleDefinition> Rules { get; set; } = [];
}

public sealed class EventEffectRuleDefinition
{
    public string Source { get; set; } = string.Empty;
    public List<EventEffectActionDefinition> Actions { get; set; } = [];
}

public sealed class EventEffectActionDefinition
{
    public string Type { get; set; } = string.Empty;
    public string? TargetId { get; set; }
    public double Scale { get; set; } = 1d;
    public string When { get; set; } = EventEffectActionWhen.Always;
    public bool ClampSpendToAvailable { get; set; }
}

public static class EventEffectActionTypes
{
    public const string LifeAttribute = "life_attribute";
    public const string Silver = "silver";
    public const string Gold = "gold";
    public const string Favorability = "favorability";
    public const string Morality = "morality";
    public const string DeathCount = "death_count";
    public const string StoryFlag = "story_flag";
    public const string HeroStat = "hero_stat";
}

public static class EventEffectActionWhen
{
    public const string Always = "always";
    public const string Positive = "positive";
    public const string Negative = "negative";
}
