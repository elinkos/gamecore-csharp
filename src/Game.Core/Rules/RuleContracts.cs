namespace Game.Core.Rules;

public sealed record RuleEvaluation
{
    public bool IsAvailable { get; init; } = true;
    public string? FailureCode { get; init; }
    public string? BlockedReason { get; init; }
    public int ConsumedTimeSlots { get; init; }
    public IReadOnlyList<string> PreviewLines { get; init; } = [];

    public static RuleEvaluation Available(
        int consumedTimeSlots = 0,
        IReadOnlyList<string>? previewLines = null) =>
        new()
        {
            ConsumedTimeSlots = consumedTimeSlots,
            PreviewLines = previewLines ?? [],
        };

    public static RuleEvaluation Blocked(
        string failureCode,
        string reason,
        int consumedTimeSlots = 0,
        IReadOnlyList<string>? previewLines = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(failureCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new RuleEvaluation
        {
            IsAvailable = false,
            FailureCode = failureCode.Trim(),
            BlockedReason = reason.Trim(),
            ConsumedTimeSlots = consumedTimeSlots,
            PreviewLines = previewLines ?? [],
        };
    }
}

public sealed record RuleExecutionResult
{
    public required bool Success { get; init; }
    public string? FailureCode { get; init; }
    public string? BlockedReason { get; init; }
    public int ConsumedTimeSlots { get; init; }
    public IReadOnlyList<string> Lines { get; init; } = [];
}

public static class RuleFailureCodes
{
    public const string ConditionNotMet = "condition_not_met";
    public const string EffectCostUnavailable = "effect_cost_unavailable";
    public const string UnsupportedRule = "unsupported_rule";
}
