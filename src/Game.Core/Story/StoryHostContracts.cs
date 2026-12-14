namespace Game.Core.Story;

public readonly record struct StoryCommandResult(string? JumpTarget)
{
    public static StoryCommandResult None { get; } = new(null);

    public static StoryCommandResult Jump(string target)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target);
        return new StoryCommandResult(target);
    }
}

public enum BattleOutcome
{
    Win,
    Lose,
    Timeout,
}
