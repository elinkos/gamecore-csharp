using Game.Core.Definitions;

namespace Game.Core.Battle;

public sealed class BattleAiController
{
    private readonly BattleTurnCandidateGenerator _candidateGenerator;

    public BattleAiController(BattleTurnCandidateGenerator candidateGenerator)
    {
        _candidateGenerator = candidateGenerator ?? throw new ArgumentNullException(nameof(candidateGenerator));
    }

    public BattleAiDecision Decide(BattleState state, string unitId, BattleAiProfileDefinition profile)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentException.ThrowIfNullOrWhiteSpace(unitId);
        ArgumentNullException.ThrowIfNull(profile);

        var unit = state.GetUnit(unitId);
        var isLowHp = unit.MaxHp > 0 && (double)unit.Hp / unit.MaxHp < profile.ScoreWeights.LowHpThreshold;
        var restRecovery = ResolveRestRecovery(unit);
        var candidates = _candidateGenerator.Generate(state, unitId)
            .Select(candidate => candidate with
            {
                Score = ScoreCandidate(candidate, profile.ScoreWeights, isLowHp, restRecovery),
            })
            .OrderByDescending(candidate => candidate.Score)
            .ThenByDescending(candidate => candidate.EnemyKills)
            .ThenByDescending(candidate => candidate.EnemyDamage)
            .ThenBy(candidate => candidate.AllyDamage)
            .ThenBy(candidate => isLowHp ? -candidate.DistanceToNearestEnemy : candidate.DistanceToNearestEnemy)
            .ThenBy(candidate => candidate.Plan.MoveDestination.Y)
            .ThenBy(candidate => candidate.Plan.MoveDestination.X)
            .ThenBy(candidate => candidate.Plan.MainAction.TargetPosition?.Y ?? int.MinValue)
            .ThenBy(candidate => candidate.Plan.MainAction.TargetPosition?.X ?? int.MinValue)
            .ThenBy(candidate => candidate.Plan.MainAction.SkillId ?? string.Empty, StringComparer.Ordinal)
            .ToArray();

        if (candidates.Length == 0)
        {
            return new BattleAiDecision(
                new BattleTurnPlan(unitId, unit.Position, BattleMainActionPlan.Rest()),
                profile,
                candidates,
                SelectedCandidate: null);
        }

        return new BattleAiDecision(candidates[0].Plan, profile, candidates, candidates[0]);
    }

    private static double ScoreCandidate(
        BattleTurnCandidate candidate,
        BattleAiScoreWeightsDefinition weights,
        bool isLowHp,
        int restRecovery)
    {
        var score = 0d;
        score += candidate.EnemyDamage * weights.EnemyDamage;
        score += candidate.AllyDamage * weights.AllyDamage;
        score += candidate.EnemyKills * weights.EnemyKill;
        score += candidate.AllyKills * weights.AllyKill;
        score += candidate.AllyHealing * weights.AllyHealing;
        score += candidate.ControlValue * weights.Control;
        score += candidate.SupportValue * weights.Support;
        if (candidate.EnemyHitCount > 1)
        {
            score += (candidate.EnemyHitCount - 1) * weights.ExtraEnemyHit;
        }

        if (candidate.Plan.MainAction.Kind == BattleMainActionKind.Rest)
        {
            score += restRecovery * weights.RestRecovery;
            score += isLowHp ? weights.RestWhenLowHp : weights.RestWhenHealthy;
        }

        if (candidate.Plan.MainAction.Kind == BattleMainActionKind.Wait)
        {
            score += weights.Wait;
        }

        if (candidate.Plan.MainAction.Kind == BattleMainActionKind.Guard)
        {
            score += weights.Guard;
            if (isLowHp)
            {
                score += weights.GuardWhenLowHp;
            }
        }

        if (candidate.Plan.MainAction.Kind == BattleMainActionKind.SelectReaction)
        {
            score += weights.Reaction;
        }

        if (candidate.Plan.MainAction.Kind == BattleMainActionKind.InteractBattleObject)
        {
            score += weights.BattleObjectInteract;
        }

        if (candidate.Plan.MainAction.Kind == BattleMainActionKind.Retreat)
        {
            score += weights.Retreat;
            if (isLowHp)
            {
                score += weights.RetreatWhenLowHp;
            }
        }

        score += candidate.DistanceToNearestEnemy * (isLowHp ? weights.LowHpDistance : weights.HealthyDistance);
        score += candidate.DistanceToProtectedAlly * weights.ProtectDistance;
        return score;
    }

    private static int ResolveRestRecovery(BattleUnit unit)
    {
        var recovery = BattleRestCalculator.EstimateAverage(unit);
        return recovery.Hp + recovery.Mp;
    }
}
