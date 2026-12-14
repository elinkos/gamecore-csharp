using Game.Core.Model;

namespace Game.Core.Battle;

public enum BattleGridTopologyKind
{
    Square4,
    Square8,
    HexPointy,
    HexFlat,
}

public interface IBattleGridTopology
{
    BattleGridTopologyKind Kind { get; }

    int DirectionCount { get; }

    IEnumerable<GridPosition> GetNeighbors(GridPosition position);

    GridPosition GetNeighbor(GridPosition position, int directionIndex);

    int GetDistance(GridPosition a, GridPosition b);

    IEnumerable<GridPosition> EnumerateRange(GridPosition center, int radius);
}
