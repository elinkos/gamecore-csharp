namespace Game.Core.Ending;

public enum EndingType
{
    Main = 0,
    SoloRomance = 1,
    MultiRomance = 2,
    Conflict = 3,
    Bad = 4,
    Open = 5,
}

public sealed record EndingDefinition
{
    public required string Id { get; set; }

    public string Name { get; set; } = "";

    public EndingType Type { get; set; } = EndingType.Main;

    public int Priority { get; set; }

    public string SegmentId { get; set; } = "";

    public IReadOnlyList<EndingConditionDefinition> Conditions { get; set; } = [];
}

public sealed record EndingConditionDefinition
{
    public required string Type { get; set; }

    public string TargetId { get; set; } = "";

    public string Value { get; set; } = "";

    public int Threshold { get; set; }

    public bool Invert { get; set; }
}

public static class EndingConditionTypes
{
    public const string Always = "always";
    public const string StoryFlag = "story_flag";
    public const string QuestCompleted = "quest_completed";
    public const string BeatCompleted = "beat_completed";
    public const string RomanceAffectionAtLeast = "romance_affection_at_least";
    public const string RomanceTrustAtLeast = "romance_trust_at_least";
    public const string RomanceJealousyAtLeast = "romance_jealousy_at_least";
    public const string RomanceStage = "romance_stage";
    public const string RomanceStageAtLeast = "romance_stage_at_least";
    public const string RomanceFlag = "romance_flag";
    public const string RomanceLocked = "romance_locked";
    public const string RomanceBroken = "romance_broken";
    public const string RomanceConflictReady = "romance_conflict_ready";
    public const string MoralityAtLeast = "morality_at_least";
    public const string MoralityLessThan = "morality_less_than";
}
