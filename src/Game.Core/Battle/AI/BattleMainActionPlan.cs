using Game.Core.Model;

namespace Game.Core.Battle;

public enum BattleMainActionKind
{
    CastSkill,
    Rest,
    Wait,
    Guard,
    SelectReaction,
    Retreat,
    InteractBattleObject,
}

public sealed record BattleMainActionPlan(
    BattleMainActionKind Kind,
    string? SkillId = null,
    string? ReactionId = null,
    string? BattleObjectId = null,
    GridPosition? TargetPosition = null)
{
    public static BattleMainActionPlan CastSkill(string skillId, GridPosition targetPosition)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(skillId);
        return new BattleMainActionPlan(
            BattleMainActionKind.CastSkill,
            SkillId: skillId,
            TargetPosition: targetPosition);
    }

    public static BattleMainActionPlan Rest() => new(BattleMainActionKind.Rest);

    public static BattleMainActionPlan Wait() => new(BattleMainActionKind.Wait);

    public static BattleMainActionPlan Guard() => new(BattleMainActionKind.Guard);

    public static BattleMainActionPlan SelectReaction(string reactionId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reactionId);
        return new BattleMainActionPlan(BattleMainActionKind.SelectReaction, ReactionId: reactionId);
    }

    public static BattleMainActionPlan Retreat() => new(BattleMainActionKind.Retreat);

    public static BattleMainActionPlan InteractBattleObject(string battleObjectId, GridPosition targetPosition)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(battleObjectId);
        return new BattleMainActionPlan(
            BattleMainActionKind.InteractBattleObject,
            BattleObjectId: battleObjectId,
            TargetPosition: targetPosition);
    }
}
