using Game.Core.Model;

namespace Game.Core.Battle;

/// <summary>
/// 八方向正方形棋盘：四正交 + 四对角邻接。
/// 距离为切比雪夫距离，范围是以中心为边长 2r+1 的正方形。
/// 注意：对角邻接会同时改变寻路、控制区与范围语义，正式内容须显式选择 <c>square8</c>。
/// </summary>
public sealed class Square8BattleGridTopology : IBattleGridTopology
{
    public static Square8BattleGridTopology Instance { get; } = new();

    // 顺时针：东、东南、南、西南、西、西北、北、东北。
    private static readonly GridPosition[] NeighborOffsets =
    [
        new(+1, 0),
        new(+1, +1),
        new(0, +1),
        new(-1, +1),
        new(-1, 0),
        new(-1, -1),
        new(0, -1),
        new(+1, -1),
    ];

    private Square8BattleGridTopology()
    {
    }

    public BattleGridTopologyKind Kind => BattleGridTopologyKind.Square8;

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
        Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    public IEnumerable<GridPosition> EnumerateRange(GridPosition center, int radius)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(radius);

        for (var y = center.Y - radius; y <= center.Y + radius; y++)
        {
            for (var x = center.X - radius; x <= center.X + radius; x++)
            {
                yield return new GridPosition(x, y);
            }
        }
    }

    private static int NormalizeDirectionIndex(int directionIndex) =>
        ((directionIndex % NeighborOffsets.Length) + NeighborOffsets.Length) % NeighborOffsets.Length;
}
