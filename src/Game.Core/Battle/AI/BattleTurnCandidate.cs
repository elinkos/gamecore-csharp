namespace Game.Core.Battle;

public sealed record BattleTurnCandidate(
    BattleTurnPlan Plan,
    double Score,
    int EnemyDamage,
    int AllyDamage,
    int EnemyKills,
    int AllyKills,
    int EnemyHitCount,
    int DistanceToNearestEnemy,
    int AllyHealing = 0,
    int ControlValue = 0,
    int SupportValue = 0,
    int DistanceToProtectedAlly = 0);
