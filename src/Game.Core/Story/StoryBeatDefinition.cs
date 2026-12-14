namespace Game.Core.Story;

public sealed record StoryBeatDefinition
{
    public required string Id { get; set; }

    public required string SegmentId { get; set; }

    public string Name { get; set; } = "";

    public IReadOnlyList<string> PrerequisiteBeatIds { get; set; } = [];

    public StoryBeatQuestDefinition? Quest { get; set; }

    public IReadOnlyList<string> SetFlags { get; set; } = [];

    public string Log { get; set; } = "";

    public string Suggest { get; set; } = "";
}

public sealed record StoryBeatQuestDefinition
{
    public required string QuestId { get; set; }

    public string GiverNpcId { get; set; } = "";

    public bool Accept { get; set; } = true;

    public IReadOnlyList<StoryBeatQuestAdvanceDefinition> Advances { get; set; } = [];

    public bool Complete { get; set; } = true;
}

public sealed record StoryBeatQuestAdvanceDefinition
{
    public required string ObjectiveId { get; set; }

    public int Amount { get; set; } = 1;
}

public static class StoryBeatStateKeys
{
    private const string CompletedFlagPrefix = "story_beat:";

    public static string CompletedFlag(string beatId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(beatId);
        return CompletedFlagPrefix + beatId.Trim();
    }
}
