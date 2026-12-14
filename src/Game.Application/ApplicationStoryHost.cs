using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Story;
using Game.Application.Composition;
using StoryDsl;

namespace Game.Application;

internal sealed class ApplicationStoryHost : IStoryHost
{
    private const string BattleInteractionKind = "battle";
    private const string EncounterIdProperty = "encounterId";
    private const string ApplyResultProjectionProperty = "applyResultProjection";
    private const string RunIdMetadata = "runId";

    private readonly StoryBattleContract _battle;
    private readonly IRpgStoryHost _externalHost;
    private readonly StoryConditionEvaluator _conditionEvaluator;
    private readonly StoryCommandDispatcher _commandDispatcher;
    private readonly StoryTextInterpolator _textInterpolator;

    public ApplicationStoryHost(
        StoryBattleContract battle,
        IRpgStoryHost externalHost,
        StoryConditionEvaluator conditionEvaluator,
        StoryCommandDispatcher commandDispatcher,
        StoryTextInterpolator textInterpolator)
    {
        ArgumentNullException.ThrowIfNull(battle);
        ArgumentNullException.ThrowIfNull(externalHost);
        ArgumentNullException.ThrowIfNull(conditionEvaluator);
        ArgumentNullException.ThrowIfNull(commandDispatcher);
        ArgumentNullException.ThrowIfNull(textInterpolator);
        _battle = battle;
        _externalHost = externalHost;
        _conditionEvaluator = conditionEvaluator;
        _commandDispatcher = commandDispatcher;
        _textInterpolator = textInterpolator;
    }

    public ValueTask PresentDialogueAsync(StoryDialogue dialogue, CancellationToken cancellationToken) =>
        _externalHost.DialogueAsync(
            new DialogueContext(
                _textInterpolator.Interpolate(dialogue.Speaker),
                _textInterpolator.Interpolate(dialogue.Text)),
            cancellationToken);

    public async ValueTask<int> SelectOptionAsync(StoryChoice choice, CancellationToken cancellationToken)
    {
        var context = new ChoiceContext(
            _textInterpolator.Interpolate(choice.Speaker),
            _textInterpolator.Interpolate(choice.Text),
            choice.Options.Select((text, index) =>
                new ChoiceOptionView(index, _textInterpolator.Interpolate(text))).ToArray());
        return await _externalHost.ChooseOptionAsync(context, cancellationToken);
    }

    public async ValueTask<StoryValue> GetVariableAsync(string name, CancellationToken cancellationToken) =>
        ToStoryValue(await _conditionEvaluator.GetVariableAsync(name, cancellationToken));

    public async ValueTask<bool> EvaluatePredicateAsync(
        string name,
        IReadOnlyList<StoryValue> arguments,
        CancellationToken cancellationToken) =>
        await _conditionEvaluator.EvaluatePredicateAsync(name, arguments.Select(ToExprValue).ToArray(), cancellationToken);

    public async ValueTask<StoryDsl.StoryCommandResult> ExecuteCommandAsync(
        StoryDsl.StoryCommand command,
        CancellationToken cancellationToken)
    {
        var result = await _commandDispatcher.ExecuteCommandAsync(
            command.Name,
            command.Arguments.Select(ToExprValue).ToArray(),
            cancellationToken);
        return result.JumpTarget is null
            ? StoryDsl.StoryCommandResult.Continue
            : StoryDsl.StoryCommandResult.Jump(result.JumpTarget);
    }

    public async ValueTask<StoryInteractionResult> ExecuteInteractionAsync(
        StoryInteraction interaction,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(interaction.Kind, BattleInteractionKind, StringComparison.Ordinal))
        {
            throw new StoryExecutionException(
                $"RPG story host does not support interaction '{interaction.Kind}' at " +
                $"{interaction.Location.SourceId}{interaction.Location.JsonPointer}.");
        }

        var encounterId = RequireString(interaction, EncounterIdProperty);
        var applyResultProjection = GetBoolean(interaction, ApplyResultProjectionProperty, defaultValue: false);
        var availableOutcomes = interaction.AvailableOutcomes.Select(ParseBattleOutcome).ToArray();
        var resolution = await _externalHost.ResolveBattleAsync(
            new BattleContext(encounterId, availableOutcomes, applyResultProjection),
            cancellationToken);

        if (applyResultProjection)
        {
            await ApplyBattleProjectionAsync(encounterId, resolution, cancellationToken);
        }

        var metadata = resolution.RunId is null
            ? null
            : new Dictionary<string, StoryValue>(StringComparer.Ordinal)
            {
                [RunIdMetadata] = StoryValue.FromString(resolution.RunId),
            };
        return new StoryInteractionResult(ToOutcomeId(resolution.Outcome), metadata);
    }

    private async ValueTask ApplyBattleProjectionAsync(
        string encounterId,
        BattleResolution resolution,
        CancellationToken cancellationToken)
    {
        var request = _battle.Encounters.Resolve(encounterId);
        var projection = _battle.Projections.ApplyWriteback(
            request,
            ToProjectionOutcome(resolution.Outcome),
            source: BattleHistorySources.Story,
            runId: resolution.RunId);
        if (projection.ActionResult is null)
        {
            return;
        }

        if (_externalHost is IStoryActionResultHost actionResultHost)
        {
            await actionResultHost.HandleActionResultAsync(projection.ActionResult, cancellationToken);
            return;
        }

        throw new InvalidOperationException(
            $"Story battle '{encounterId}' result projection requested flow " +
            $"'{projection.ActionResult.FlowRequest?.Type ?? projection.ActionResult.Outcome.ToString()}', " +
            "but the runtime host cannot handle action results.");
    }

    private static string RequireString(StoryInteraction interaction, string name)
    {
        if (interaction.Properties.TryGetValue(name, out var value) &&
            value.Kind == StoryValueKind.String &&
            !string.IsNullOrWhiteSpace(value.Text))
        {
            return value.Text;
        }
        throw new StoryExecutionException($"Interaction '{interaction.Kind}' requires string property '{name}'.");
    }

    private static bool GetBoolean(StoryInteraction interaction, string name, bool defaultValue) =>
        !interaction.Properties.TryGetValue(name, out var value)
            ? defaultValue
            : value.Kind == StoryValueKind.Boolean
                ? value.Boolean
                : throw new StoryExecutionException($"Interaction '{interaction.Kind}' property '{name}' must be boolean.");

    private static BattleOutcome ParseBattleOutcome(string value) => value switch
    {
        "win" => BattleOutcome.Win,
        "lose" => BattleOutcome.Lose,
        "timeout" => BattleOutcome.Timeout,
        _ => throw new StoryExecutionException($"Unsupported RPG battle outcome '{value}'."),
    };

    private static string ToOutcomeId(BattleOutcome value) => value switch
    {
        BattleOutcome.Win => "win",
        BattleOutcome.Lose => "lose",
        BattleOutcome.Timeout => "timeout",
        _ => throw new StoryExecutionException($"Unsupported RPG battle outcome '{value}'."),
    };

    private static string ToProjectionOutcome(BattleOutcome outcome) => outcome switch
    {
        BattleOutcome.Win => BattleResultProjectionOutcomes.Win,
        BattleOutcome.Lose => BattleResultProjectionOutcomes.Lose,
        BattleOutcome.Timeout => BattleResultProjectionOutcomes.Timeout,
        _ => throw new InvalidOperationException($"Unsupported battle outcome '{outcome}'."),
    };

    private static StoryValue ToStoryValue(ExprValue value) => value.Kind switch
    {
        ExprValueKind.Boolean => StoryValue.FromBoolean(value.Boolean),
        ExprValueKind.Number => StoryValue.FromNumber(value.Number),
        ExprValueKind.String => StoryValue.FromString(value.Text ?? ""),
        _ => throw new InvalidOperationException($"Unsupported RPG expression value '{value.Kind}'."),
    };

    private static ExprValue ToExprValue(StoryValue value) => value.Kind switch
    {
        StoryValueKind.Boolean => ExprValue.FromBoolean(value.Boolean),
        StoryValueKind.Number => ExprValue.FromNumber(value.Number),
        StoryValueKind.String => ExprValue.FromString(value.Text ?? ""),
        _ => throw new InvalidOperationException($"Unsupported story value '{value.Kind}'."),
    };
}
