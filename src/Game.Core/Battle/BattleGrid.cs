using Game.Core.Model;

namespace Game.Core.Battle;

public sealed class BattleGrid
{
    private readonly HashSet<GridPosition> _blocked;
    private readonly Dictionary<GridPosition, BattleGridCellRule> _cellRules;

    public BattleGrid(
        int width,
        int height,
        IEnumerable<GridPosition>? blocked = null,
        IBattleGridTopology? topology = null,
        BattleGridMovementRule? movementRule = null,
        IEnumerable<BattleGridCellRule>? cellRules = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);

        Width = width;
        Height = height;
        Topology = topology ?? BattleGridTopologyCatalog.Default;
        MovementRule = movementRule ?? BattleGridMovementRule.Default;
        _cellRules = new Dictionary<GridPosition, BattleGridCellRule>();

        foreach (var rule in cellRules ?? [])
        {
            _cellRules[rule.Position] = rule;
        }

        _blocked = blocked?.ToHashSet() ?? [];
        foreach (var position in _blocked)
        {
            if (_cellRules.TryGetValue(position, out var existing))
            {
                _cellRules[position] = existing with { Walkable = false };
            }
            else
            {
                _cellRules[position] = new BattleGridCellRule(position, walkable: false);
            }
        }
    }

    public int Width { get; }

    public int Height { get; }

    public IReadOnlySet<GridPosition> Blocked => _blocked;

    public IBattleGridTopology Topology { get; }

    public BattleGridMovementRule MovementRule { get; }

    public IReadOnlyDictionary<GridPosition, BattleGridCellRule> CellRules => _cellRules;

    public bool Contains(GridPosition position) =>
        position.X >= 0 &&
        position.Y >= 0 &&
        position.X < Width &&
        position.Y < Height;

    public bool IsBlocked(GridPosition position) => !ResolveCellRule(position).Walkable;

    public bool IsWalkable(GridPosition position) => Contains(position) && !IsBlocked(position);

    public int GetMovementCost(GridPosition position)
    {
        if (!Contains(position))
        {
            throw new ArgumentOutOfRangeException(nameof(position), position, "Position is outside the battle grid.");
        }

        if (!IsWalkable(position))
        {
            throw new InvalidOperationException($"Position '{position}' is not walkable.");
        }

        var rule = ResolveCellRule(position);
        return Math.Max(rule.MoveCost ?? MovementRule.DefaultMoveCost, 1);
    }

    public IReadOnlySet<string> GetTags(GridPosition position) =>
        ResolveCellRule(position).Tags;

    private BattleGridCellRule ResolveCellRule(GridPosition position) =>
        _cellRules.TryGetValue(position, out var rule)
            ? rule
            : new BattleGridCellRule(
                position,
                moveCost: MovementRule.DefaultMoveCost);
}
