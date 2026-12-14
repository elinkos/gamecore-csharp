using Game.Core.Story;

namespace Game.Application;

internal sealed class NullRpgStoryHost : IRpgStoryHost
{
    public static NullRpgStoryHost Instance { get; } = new();

    private NullRpgStoryHost()
    {
    }

    public ValueTask DialogueAsync(DialogueContext dialogue, CancellationToken cancellationToken) =>
        ValueTask.FromException(new InvalidOperationException("Story runtime host is not configured."));

    public ValueTask<ExprValue> GetVariableAsync(string name, CancellationToken cancellationToken) =>
        ValueTask.FromException<ExprValue>(new InvalidOperationException("Story runtime host is not configured."));

    public ValueTask<bool> EvaluatePredicateAsync(string name, IReadOnlyList<ExprValue> args, CancellationToken cancellationToken) =>
        ValueTask.FromException<bool>(new InvalidOperationException("Story runtime host is not configured."));

    public ValueTask<StoryCommandResult> ExecuteCommandAsync(string name, IReadOnlyList<ExprValue> args, CancellationToken cancellationToken) =>
        ValueTask.FromException<StoryCommandResult>(new InvalidOperationException("Story runtime host is not configured."));

    public ValueTask<int> ChooseOptionAsync(ChoiceContext choice, CancellationToken cancellationToken) =>
        ValueTask.FromException<int>(new InvalidOperationException("Story runtime host is not configured."));

    public ValueTask<BattleResolution> ResolveBattleAsync(BattleContext battle, CancellationToken cancellationToken) =>
        ValueTask.FromException<BattleResolution>(new InvalidOperationException("Story runtime host is not configured."));
}
