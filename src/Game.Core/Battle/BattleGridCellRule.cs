using Game.Core.Model;

namespace Game.Core.Battle;

public sealed record BattleGridMovementRule(
    int DefaultMoveCost = 1,
    int EnemyZoneOfControlExtraCost = 1)
{
    public static BattleGridMovementRule Default { get; } = new();
}

public sealed record BattleGridCellRule
{
    public BattleGridCellRule(
        GridPosition position,
        bool walkable = true,
        int? moveCost = null,
        IEnumerable<string>? tags = null)
    {
        Position = position;
        Walkable = walkable;
        MoveCost = moveCost;
        Tags = tags is null
            ? new HashSet<string>(StringComparer.Ordinal)
            : new HashSet<string>(tags, StringComparer.Ordinal);
    }

    public GridPosition Position { get; }

    public bool Walkable { get; set; }

    public int? MoveCost { get; set; }

    public IReadOnlySet<string> Tags { get; set; }
}
