using Game.Core.Affix;

namespace Game.Core.Definitions;

public sealed record BuffDefinition: IAffixProvider
{
    public required string Id { get; set; }
    public required string Name  { get; set; }
    public string Description { get; set; } = "";
    public required bool IsDebuff { get; set; }
    public string StackPolicy { get; set; } = BuffStackPolicies.Refresh;
    public int MaxStacks { get; set; } = 1;
    public string DurationTiming { get; set; } = BuffDurationTimings.TimelineRound;
    public ProviderKind ProviderKind => ProviderKind.Buff;
    public IReadOnlyList<AffixDefinition> Affixes { get; set; } = [];
}

public static class BuffStackPolicies
{
    public const string Refresh = "refresh";
    public const string Replace = "replace";
    public const string Stack = "stack";

    public static bool IsKnown(string? value) => value is Refresh or Replace or Stack;
}

public static class BuffDurationTimings
{
    public const string TimelineRound = "timeline_round";
    public const string TargetActionEnd = "target_action_end";

    public static bool IsKnown(string? value) => value is TimelineRound or TargetActionEnd;
}
