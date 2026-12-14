using Game.Core.Model;

namespace Game.Core.Battle;

public static class BattleCommandKinds
{
    public const string Move = "move";
    public const string RollbackMove = "rollback_move";
    public const string CastSkill = "cast_skill";
    public const string UseItem = "use_item";
    public const string Rest = "rest";
    public const string Wait = "wait";
    public const string Guard = "guard";
    public const string SelectReaction = "select_reaction";
    public const string Retreat = "retreat";
    public const string InteractBattleObject = "interact_battle_object";
    public const string EndAction = "end_action";
    public const string Surrender = "surrender";
}

public sealed record BattleCommandTraceEntry(
    long Index,
    long Tick,
    long ActionSerial,
    string Kind,
    string UnitId,
    GridPosition? SourcePosition,
    GridPosition? TargetPosition,
    string? TargetUnitId,
    string? SkillId,
    string? ResolvedSkillId,
    string? ItemId,
    IReadOnlyList<GridPosition> Path,
    int EventStartIndex,
    int EventCount,
    string? ReactionId = null,
    string? BattleObjectId = null);
