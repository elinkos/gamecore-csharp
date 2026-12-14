namespace Game.Core.Definitions;

public static class BattleAiProfileIds
{
    public const string Default = "default";
}

public sealed record BattleAiProfileDefinition
{
    public required string Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public BattleAiScoreWeightsDefinition ScoreWeights { get; set; } = new();
}

public sealed record BattleAiScoreWeightsDefinition
{
    public double EnemyDamage { get; set; } = 1d;

    public double AllyDamage { get; set; } = -1d;

    public double EnemyKill { get; set; } = 5000d;

    public double AllyKill { get; set; } = -8000d;

    public double ExtraEnemyHit { get; set; } = 400d;

    public double AllyHealing { get; set; } = 1d;

    public double Control { get; set; } = 100d;

    public double Support { get; set; } = 100d;

    public double RestRecovery { get; set; } = 1d;

    public double RestWhenLowHp { get; set; } = 1500d;

    public double RestWhenHealthy { get; set; } = -800d;

    public double Wait { get; set; } = -900d;

    public double Guard { get; set; } = -1000d;

    public double GuardWhenLowHp { get; set; } = 600d;

    public double Reaction { get; set; } = -1100d;

    public double BattleObjectInteract { get; set; } = -1200d;

    public double Retreat { get; set; } = -10000d;

    public double RetreatWhenLowHp { get; set; }

    public double ProtectDistance { get; set; }

    public double LowHpDistance { get; set; } = 120d;

    public double HealthyDistance { get; set; } = -40d;

    public double LowHpThreshold { get; set; } = 0.3d;
}
