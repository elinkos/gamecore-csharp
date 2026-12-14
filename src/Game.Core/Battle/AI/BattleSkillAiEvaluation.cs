namespace Game.Core.Battle;

public sealed record BattleSkillAiEvaluation(
    int EnemyDamage,
    int AllyDamage,
    int EnemyKills,
    int AllyKills,
    int EnemyHitCount,
    int AllyHealing = 0,
    int ControlValue = 0,
    int SupportValue = 0)
{
    public bool HasValue => EnemyDamage > 0 || AllyHealing > 0 || ControlValue > 0 || SupportValue > 0;
}
