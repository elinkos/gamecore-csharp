namespace Game.Core.Definitions;

public sealed record WorldNpcBattleDefinition
{
    public required string NpcId { get; set; }

    public required string BattleId { get; set; }

    public string Description { get; set; } = "";
}
