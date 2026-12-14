namespace Game.Core.Story;

public sealed record DialogueContext(
    string Speaker,
    string Text);

public sealed record ChoiceContext(
    string PromptSpeaker,
    string PromptText,
    IReadOnlyList<ChoiceOptionView> Options);

public sealed record ChoiceOptionView(
    int Index,
    string Text);

public sealed record BattleContext(
    string EncounterId,
    IReadOnlyList<BattleOutcome> AvailableOutcomes,
    bool ApplyResultProjection = false);

public sealed record BattleResolution(
    BattleOutcome Outcome,
    string? RunId = null)
{
    public static BattleResolution FromOutcome(BattleOutcome outcome) => new(outcome);
}
