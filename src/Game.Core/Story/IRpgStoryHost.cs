namespace Game.Core.Story;

public interface IRpgStoryHost
{
    ValueTask DialogueAsync(DialogueContext dialogue, CancellationToken cancellationToken);

    ValueTask<ExprValue> GetVariableAsync(string name, CancellationToken cancellationToken);

    ValueTask<bool> EvaluatePredicateAsync(string name, IReadOnlyList<ExprValue> args, CancellationToken cancellationToken);

    ValueTask<StoryCommandResult> ExecuteCommandAsync(string name, IReadOnlyList<ExprValue> args, CancellationToken cancellationToken);

    ValueTask<int> ChooseOptionAsync(ChoiceContext choice, CancellationToken cancellationToken);

    ValueTask<BattleResolution> ResolveBattleAsync(BattleContext battle, CancellationToken cancellationToken);
}
