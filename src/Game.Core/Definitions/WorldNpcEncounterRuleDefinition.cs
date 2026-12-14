using Game.Core.Model;

namespace Game.Core.Definitions;

public sealed record WorldNpcEncounterRuleDefinition
{
    public required string Id { get; set; }

    public int Priority { get; set; }

    public int MinNpcLevel { get; set; }

    public int? MaxNpcLevel { get; set; }

    public string NameFormat { get; set; } = "{npcName}";

    public required string MapId { get; set; }

    public string? Music { get; set; }

    public IReadOnlyList<BattleParticipantDefinition> PlayerParticipants { get; set; } = [];

    public IReadOnlyList<WorldNpcEncounterEnemyDefinition> Enemies { get; set; } = [];
}

public sealed record WorldNpcEncounterEnemyDefinition
{
    public required GridPosition Position { get; set; }

    public int Team { get; set; } = 2;

    public int Facing { get; set; }

    public int Tier { get; set; }

    public bool Boss { get; set; }

    public string NameFormat { get; set; } = "{npcName}";

    public string? Model { get; set; }
}
