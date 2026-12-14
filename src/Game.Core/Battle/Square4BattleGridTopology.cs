using Game.Core.Model;

namespace Game.Core.Battle;

public sealed class Square4BattleGridTopology : IBattleGridTopology
{
    public static Square4BattleGridTopology Instance { get; } = new();

    private static readonly GridPosition[] NeighborOffsets =
    [
        new(+1, 0),
        new(-1, 0),
        new(0, +1),
        new(0, -1),
    ];

    private Square4BattleGridTopology()
    {
    }

    public BattleGridTopologyKind Kind => BattleGridTopologyKind.Square4;

    public int DirectionCount => NeighborOffsets.Length;

    public IEnumerable<GridPosition> GetNeighbors(GridPosition position)
    {
        for (var directionIndex = 0; directionIndex < DirectionCount; directionIndex++)
        {
            yield return GetNeighbor(position, directionIndex);
        }
    }

    public GridPosition GetNeighbor(GridPosition position, int directionIndex)
    {
        var offset = NeighborOffsets[NormalizeDirectionIndex(directionIndex)];
        return new GridPosition(position.X + offset.X, position.Y + offset.Y);
    }

    public int GetDistance(GridPosition a, GridPosition b) =>
        Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);

    public IEnumerable<GridPosition> EnumerateRange(GridPosition center, int radius)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(radius);

        for (var y = center.Y - radius; y <= center.Y + radius; y++)
        {
            for (var x = center.X - radius; x <= center.X + radius; x++)
            {
                var position = new GridPosition(x, y);
                if (GetDistance(center, position) <= radius)
                {
                    yield return position;
                }
            }
        }
    }

    private static int NormalizeDirectionIndex(int directionIndex) =>
        ((directionIndex % NeighborOffsets.Length) + NeighborOffsets.Length) % NeighborOffsets.Length;
}
