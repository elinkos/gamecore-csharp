namespace Game.Core.Battle;

public sealed class BasicEnemyBattleAgent : IBattleAgent
{
    private static readonly Game.Core.Definitions.BattleAiProfileDefinition DefaultProfile = new()
    {
        Id = Game.Core.Definitions.BattleAiProfileIds.Default,
        Name = "Default",
    };

    private readonly BattleAiController _controller;

    public BasicEnemyBattleAgent(BattleTurnCandidateGenerator candidateGenerator)
    {
        _controller = new BattleAiController(candidateGenerator);
    }

    public BattleTurnPlan Decide(BattleState state, string unitId)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentException.ThrowIfNullOrWhiteSpace(unitId);

        return _controller.Decide(state, unitId, DefaultProfile).Plan;
    }
}
