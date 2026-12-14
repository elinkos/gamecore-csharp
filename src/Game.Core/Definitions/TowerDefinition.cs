namespace Game.Core.Definitions;

public sealed record TowerDefinition
{
    public required string Id { get; set; }
    public required string Name { get; set; }
    public string Description { get; set; } = "";
    public IReadOnlyList<TowerStageDefinition> Stages { get; set; } =  [];
    public IReadOnlyList<TowerUnlockConditionDefinition> UnlockConditions { get; set; } = [];
}

public sealed record TowerStageDefinition
{
    public required string Id { get; set; }
    public string Name { get; set; } = "";
    public string BattleId { get; set; } = "";
    public int Index { get; set; }
    public IReadOnlyList<TowerRewardDefinition> Rewards { get; set; } = [];
    public IReadOnlyList<string> AchievementIds { get; set; } = [];
}

public sealed record TowerRewardDefinition
{
    public required string ContentId { get; set; }

    public double Probability { get; set; }

    public int? MaxClaims { get; set; }
}

public sealed record TowerUnlockConditionDefinition
{
    public required string Type { get; set; }

    public string Value { get; set; } = "";
}
