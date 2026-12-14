using Game.Core.Model;

namespace Game.Core.Battle;

public sealed class HexPointyBattleGridTopology : IBattleGridTopology
{
    public static HexPointyBattleGridTopology Instance { get; } = new();

    private static readonly GridPosition[] OddRowNeighbors =
    [
        new(+1, 0),
        new(+1, -1),
        new(0, -1),
        new(-1, 0),
        new(0, +1),
        new(+1, +1),
    ];

    private static readonly GridPosition[] EvenRowNeighbors =
    [
        new(+1, 0),
        new(0, -1),
        new(-1, -1),
        new(-1, 0),
        new(-1, +1),
        new(0, +1),
    ];

    private HexPointyBattleGridTopology()
    {
    }

    public BattleGridTopologyKind Kind => BattleGridTopologyKind.HexPointy;

    public int DirectionCount => OddRowNeighbors.Length;

    public IEnumerable<GridPosition> GetNeighbors(GridPosition position)
    {
        for (var directionIndex = 0; directionIndex < DirectionCount; directionIndex++)
        {
            yield return GetNeighbor(position, directionIndex);
        }
    }

    public GridPosition GetNeighbor(GridPosition position, int directionIndex)
    {
        var offsets = IsOdd(position.Y) ? OddRowNeighbors : EvenRowNeighbors;
        var offset = offsets[NormalizeDirectionIndex(directionIndex)];
        return new GridPosition(position.X + offset.X, position.Y + offset.Y);
    }

    public int GetDistance(GridPosition a, GridPosition b)
    {
        var ac = OddRowOffsetToCube(a);
        var bc = OddRowOffsetToCube(b);
        return CubeDistance(ac, bc);
    }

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

    private static CubeCoordinate OddRowOffsetToCube(GridPosition position)
    {
        var q = position.X - (position.Y - (position.Y & 1)) / 2;
        var r = position.Y;
        return CubeCoordinate.FromAxial(q, r);
    }

    private static int CubeDistance(CubeCoordinate a, CubeCoordinate b) =>
        (Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) + Math.Abs(a.Z - b.Z)) / 2;

    private static bool IsOdd(int value) => (value & 1) != 0;

    private static int NormalizeDirectionIndex(int directionIndex) =>
        ((directionIndex % OddRowNeighbors.Length) + OddRowNeighbors.Length) % OddRowNeighbors.Length;
}
