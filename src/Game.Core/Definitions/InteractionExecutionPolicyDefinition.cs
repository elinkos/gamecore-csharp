namespace Game.Core.Definitions;

public sealed record InteractionExecutionPolicyDefinition
{
    public int MaxExecutions { get; set; }

    public int CooldownTimeSlots { get; set; }

    public int CooldownDays { get; set; }

    public string ExhaustedBehavior { get; set; } = InteractionExecutionBehaviors.Disable;

    public string CooldownBehavior { get; set; } = InteractionExecutionBehaviors.Disable;

    public string? ExhaustedMessage { get; set; }

    public string? CooldownMessage { get; set; }
}

public static class InteractionExecutionBehaviors
{
    public const string Disable = "disable";
    public const string Hide = "hide";
}
