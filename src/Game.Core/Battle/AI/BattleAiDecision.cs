using Game.Core.Definitions;

namespace Game.Core.Battle;

public sealed record BattleAiDecision(
    BattleTurnPlan Plan,
    BattleAiProfileDefinition Profile,
    IReadOnlyList<BattleTurnCandidate> Candidates,
    BattleTurnCandidate? SelectedCandidate)
{
    public bool UsedFallback => SelectedCandidate is null;
}
