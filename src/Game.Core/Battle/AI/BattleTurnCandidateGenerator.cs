using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Model.Skills;

namespace Game.Core.Battle;

public sealed class BattleTurnCandidateGenerator
{
    private readonly BattleEngine _engine;
    private readonly IReadOnlyList<IBattleSkillAiScorer> _skillScorers;

    public BattleTurnCandidateGenerator(
        BattleEngine engine,
        IReadOnlyList<IBattleSkillAiScorer>? skillScorers = null)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _skillScorers = skillScorers ?? [new DamageSkillAiScorer(), new SupportSkillAiScorer()];
    }

    public IReadOnlyList<BattleTurnCandidate> Generate(BattleState state, string unitId)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentException.ThrowIfNullOrWhiteSpace(unitId);

        var unit = state.GetUnit(unitId);
        var reachablePositions = _engine.GetReachablePositions(state, unitId).Keys
            .Append(unit.Position)
            .Distinct()
            .ToArray();
        var candidates = new List<BattleTurnCandidate>();

        foreach (var destination in reachablePositions)
        {
            foreach (var skill in BattleSkillCatalog.CollectSelectableSkills(unit))
            {
                var availability = _engine.EvaluateSkillAvailability(state, unit.Id, skill);
                if (!availability.IsAvailable)
                {
                    continue;
                }

                var scorer = _skillScorers.FirstOrDefault(candidateScorer => candidateScorer.CanScore(skill));
                if (scorer is null)
                {
                    continue;
                }

                foreach (var target in BattleSkillTargeting.EnumerateCastTargets(destination, skill.CastSize, state.Grid))
                {
                    var impactedPositions = BattleEngine.GetImpactPositions(state.Grid.Topology, destination, target, skill.ImpactType, skill.ImpactSize)
                        .Where(state.Grid.Contains)
                        .ToHashSet();
                    var targets = ResolveTargetsAtPosition(state, unit, skill, impactedPositions);
                    var evaluation = scorer.Score(new BattleSkillAiContext(
                        state,
                        unit,
                        skill,
                        destination,
                        target,
                        targets));
                    if (!evaluation.HasValue)
                    {
                        continue;
                    }
                    candidates.Add(new BattleTurnCandidate(
                        new BattleTurnPlan(unit.Id, destination, BattleMainActionPlan.CastSkill(skill.Id, target)),
                        Score: 0d,
                        evaluation.EnemyDamage,
                        evaluation.AllyDamage,
                        evaluation.EnemyKills,
                        evaluation.AllyKills,
                        evaluation.EnemyHitCount,
                        DistanceToNearestEnemy: GetDistanceToNearestEnemy(state, unit, destination),
                        evaluation.AllyHealing,
                        evaluation.ControlValue,
                        evaluation.SupportValue,
                        DistanceToProtectedAlly: GetDistanceToProtectedAlly(state, unit, destination)));
                }
            }

            candidates.Add(new BattleTurnCandidate(
                new BattleTurnPlan(unit.Id, destination, BattleMainActionPlan.Rest()),
                Score: 0d,
                EnemyDamage: 0,
                AllyDamage: 0,
                EnemyKills: 0,
                AllyKills: 0,
                EnemyHitCount: 0,
                DistanceToNearestEnemy: GetDistanceToNearestEnemy(state, unit, destination),
                DistanceToProtectedAlly: GetDistanceToProtectedAlly(state, unit, destination)));

            candidates.Add(new BattleTurnCandidate(
                new BattleTurnPlan(unit.Id, destination, BattleMainActionPlan.Wait()),
                Score: 0d,
                EnemyDamage: 0,
                AllyDamage: 0,
                EnemyKills: 0,
                AllyKills: 0,
                EnemyHitCount: 0,
                DistanceToNearestEnemy: GetDistanceToNearestEnemy(state, unit, destination),
                DistanceToProtectedAlly: GetDistanceToProtectedAlly(state, unit, destination)));

            candidates.Add(new BattleTurnCandidate(
                new BattleTurnPlan(unit.Id, destination, BattleMainActionPlan.Guard()),
                Score: 0d,
                EnemyDamage: 0,
                AllyDamage: 0,
                EnemyKills: 0,
                AllyKills: 0,
                EnemyHitCount: 0,
                DistanceToNearestEnemy: GetDistanceToNearestEnemy(state, unit, destination),
                DistanceToProtectedAlly: GetDistanceToProtectedAlly(state, unit, destination)));

            candidates.Add(new BattleTurnCandidate(
                new BattleTurnPlan(unit.Id, destination, BattleMainActionPlan.Retreat()),
                Score: 0d,
                EnemyDamage: 0,
                AllyDamage: 0,
                EnemyKills: 0,
                AllyKills: 0,
                EnemyHitCount: 0,
                DistanceToNearestEnemy: GetDistanceToNearestEnemy(state, unit, destination),
                DistanceToProtectedAlly: GetDistanceToProtectedAlly(state, unit, destination)));

            foreach (var reaction in _engine.GetSelectableReactions(state, unit.Id))
            {
                candidates.Add(new BattleTurnCandidate(
                    new BattleTurnPlan(unit.Id, destination, BattleMainActionPlan.SelectReaction(reaction.Id)),
                    Score: 0d,
                    EnemyDamage: 0,
                    AllyDamage: 0,
                    EnemyKills: 0,
                    AllyKills: 0,
                    EnemyHitCount: 0,
                    DistanceToNearestEnemy: GetDistanceToNearestEnemy(state, unit, destination),
                    DistanceToProtectedAlly: GetDistanceToProtectedAlly(state, unit, destination)));
            }

            foreach (var battleObject in GetInteractableObjectsAtDestination(state, unit, destination))
            {
                candidates.Add(new BattleTurnCandidate(
                    new BattleTurnPlan(
                        unit.Id,
                        destination,
                        BattleMainActionPlan.InteractBattleObject(battleObject.Id, battleObject.Position)),
                    Score: 0d,
                    EnemyDamage: 0,
                    AllyDamage: 0,
                    EnemyKills: 0,
                    AllyKills: 0,
                    EnemyHitCount: 0,
                    DistanceToNearestEnemy: GetDistanceToNearestEnemy(state, unit, destination),
                    DistanceToProtectedAlly: GetDistanceToProtectedAlly(state, unit, destination)));
            }
        }

        return candidates;
    }

    private static IReadOnlyList<BattleUnit> ResolveTargetsAtPosition(
        BattleState state,
        BattleUnit source,
        SkillInstance skill,
        IReadOnlySet<GridPosition> impactedPositions)
    {
        if (impactedPositions.Count == 0)
        {
            return [];
        }

        return BattleSkillTargeting.ResolveEffectiveTargets(state, source, skill, impactedPositions);
    }

    private static IReadOnlyList<BattleObject> GetInteractableObjectsAtDestination(
        BattleState state,
        BattleUnit unit,
        GridPosition destination) =>
        state.Objects
            .Where(static battleObject => battleObject.CanInteract)
            .Where(battleObject => state.Grid.Topology.GetDistance(destination, battleObject.Position) <= battleObject.InteractionRange)
            .OrderBy(battleObject => state.Grid.Topology.GetDistance(destination, battleObject.Position))
            .ThenBy(static battleObject => battleObject.Id, StringComparer.Ordinal)
            .ToArray();

    private static int GetDistanceToNearestEnemy(BattleState state, BattleUnit unit, GridPosition destination)
    {
        var nearestEnemyDistance = state.GetLivingUnits()
            .Where(other => state.AreEnemies(unit, other))
            .Select(other => state.Grid.Topology.GetDistance(destination, other.Position))
            .DefaultIfEmpty(0)
            .Min();
        return nearestEnemyDistance;
    }

    private static int GetDistanceToProtectedAlly(BattleState state, BattleUnit unit, GridPosition destination)
    {
        if (state.Completion is null)
        {
            return 0;
        }

        var protectedUnits = state.Completion.LoseConditions
            .SelectMany(condition => state.GetLivingUnits().Where(candidate =>
                candidate.Team == unit.Team &&
                (condition.Kind == BattleCompletionConditionKinds.UnitDefeated && candidate.Id == condition.UnitId ||
                 condition.Kind == BattleCompletionConditionKinds.CharacterDefeated && candidate.Character.Id == condition.CharacterId)))
            .DistinctBy(static candidate => candidate.Id)
            .ToArray();
        return protectedUnits.Length == 0
            ? 0
            : protectedUnits.Min(candidate => state.Grid.Topology.GetDistance(destination, candidate.Position));
    }
}
