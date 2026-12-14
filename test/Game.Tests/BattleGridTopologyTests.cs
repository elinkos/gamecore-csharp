using Game.Core.Battle;
using Game.Core.Model;

namespace Game.Tests;

public sealed class BattleGridTopologyTests
{
    [Fact]
    public void BattleGrid_DefaultsToHexPointyTopology()
    {
        var grid = new BattleGrid(4, 4);

        Assert.Equal(BattleGridTopologyKind.HexPointy, grid.Topology.Kind);
        Assert.Same(HexPointyBattleGridTopology.Instance, grid.Topology);
    }

    [Fact]
    public void Square4Topology_EnumeratesManhattanRange()
    {
        var center = new GridPosition(2, 2);

        var positions = Square4BattleGridTopology.Instance
            .EnumerateRange(center, radius: 2)
            .ToHashSet();

        var expected = new HashSet<GridPosition>
        {
            new(2, 0),
            new(1, 1),
            new(2, 1),
            new(3, 1),
            new(0, 2),
            new(1, 2),
            new(2, 2),
            new(3, 2),
            new(4, 2),
            new(1, 3),
            new(2, 3),
            new(3, 3),
            new(2, 4),
        };

        Assert.Equal(expected.Count, positions.Count);
        foreach (var position in expected)
        {
            Assert.Contains(position, positions);
        }
    }

    [Fact]
    public void SkillTargeting_UsesGridTopologyForCastTargets()
    {
        var grid = new BattleGrid(4, 4);

        var targets = BattleSkillTargeting.EnumerateCastTargets(
            new GridPosition(0, 0),
            castSize: 2,
            grid);

        var expected = new HashSet<GridPosition>
        {
            new(0, 0),
            new(1, 0),
            new(2, 0),
            new(0, 1),
            new(1, 1),
            new(0, 2),
            new(1, 2),
        };

        Assert.Equal(expected.Count, targets.Count);
        foreach (var position in expected)
        {
            Assert.Contains(position, targets);
        }
    }

    [Fact]
    public void BattleGrid_UsesCellRulesForWalkabilityMoveCostAndTags()
    {
        var grid = new BattleGrid(
            4,
            4,
            movementRule: new BattleGridMovementRule(DefaultMoveCost: 1),
            cellRules:
            [
                new BattleGridCellRule(
                    new GridPosition(1, 0),
                    moveCost: 2,
                    tags: ["forest"]),
                new BattleGridCellRule(
                    new GridPosition(2, 0),
                    walkable: false,
                    tags: ["wall"]),
            ]);

        Assert.True(grid.IsWalkable(new GridPosition(1, 0)));
        Assert.Equal(2, grid.GetMovementCost(new GridPosition(1, 0)));
        Assert.Contains("forest", grid.GetTags(new GridPosition(1, 0)));
        Assert.False(grid.IsWalkable(new GridPosition(2, 0)));
        Assert.True(grid.IsBlocked(new GridPosition(2, 0)));
        Assert.Equal(1, grid.GetMovementCost(new GridPosition(0, 0)));
    }

    [Fact]
    public void TopologyCatalog_ResolvesStableTopologyIds()
    {
        Assert.Same(Square4BattleGridTopology.Instance, BattleGridTopologyCatalog.Resolve("square4"));
        Assert.Same(HexPointyBattleGridTopology.Instance, BattleGridTopologyCatalog.Resolve("hex_pointy"));
        Assert.Same(HexFlatBattleGridTopology.Instance, BattleGridTopologyCatalog.Resolve("hex_flat"));
        Assert.Same(HexPointyBattleGridTopology.Instance, BattleGridTopologyCatalog.Resolve(""));
        Assert.True(BattleGridTopologyCatalog.TryResolve("square8", out var square8));
        Assert.Same(Square8BattleGridTopology.Instance, square8);
    }

    [Fact]
    public void TopologyCatalog_ExposesStableTopologyMetadata()
    {
        var descriptors = BattleGridTopologyCatalog.All;

        Assert.Collection(
            descriptors,
            descriptor =>
            {
                Assert.Equal(BattleGridTopologyIds.Square4, descriptor.Id);
                Assert.Equal(BattleGridTopologyKind.Square4, descriptor.Kind);
                Assert.Equal("orthogonal-square", descriptor.CoordinateSystem);
                Assert.True(descriptor.IsImplemented);
                Assert.False(descriptor.IsDefault);
            },
            descriptor =>
            {
                Assert.Equal(BattleGridTopologyIds.Square8, descriptor.Id);
                Assert.Equal(BattleGridTopologyKind.Square8, descriptor.Kind);
                Assert.Equal("diagonal-square", descriptor.CoordinateSystem);
                Assert.True(descriptor.IsImplemented);
                Assert.False(descriptor.IsDefault);
            },
            descriptor =>
            {
                Assert.Equal(BattleGridTopologyIds.HexPointy, descriptor.Id);
                Assert.Equal(BattleGridTopologyKind.HexPointy, descriptor.Kind);
                Assert.Equal("odd-r-offset", descriptor.CoordinateSystem);
                Assert.True(descriptor.IsImplemented);
                Assert.True(descriptor.IsDefault);
            },
            descriptor =>
            {
                Assert.Equal(BattleGridTopologyIds.HexFlat, descriptor.Id);
                Assert.Equal(BattleGridTopologyKind.HexFlat, descriptor.Kind);
                Assert.Equal("odd-q-offset", descriptor.CoordinateSystem);
                Assert.True(descriptor.IsImplemented);
                Assert.False(descriptor.IsDefault);
            });

        Assert.Equal(
            [BattleGridTopologyIds.Square4, BattleGridTopologyIds.Square8, BattleGridTopologyIds.HexPointy, BattleGridTopologyIds.HexFlat],
            BattleGridTopologyCatalog.Implemented.Select(static descriptor => descriptor.Id).ToArray());
        Assert.Equal(BattleGridTopologyIds.HexFlat, BattleGridTopologyCatalog.GetStableId(BattleGridTopologyKind.HexFlat));
    }

    [Fact]
    public void HexPointyTopology_UsesOddRowOffsetNeighbors()
    {
        var evenRowNeighbors = HexPointyBattleGridTopology.Instance
            .GetNeighbors(new GridPosition(2, 2))
            .ToHashSet();
        var oddRowNeighbors = HexPointyBattleGridTopology.Instance
            .GetNeighbors(new GridPosition(2, 3))
            .ToHashSet();

        AssertContainsExactly(
            evenRowNeighbors,
            [
                new(3, 2),
                new(2, 1),
                new(1, 1),
                new(1, 2),
                new(1, 3),
                new(2, 3),
            ]);
        AssertContainsExactly(
            oddRowNeighbors,
            [
                new(3, 3),
                new(3, 2),
                new(2, 2),
                new(1, 3),
                new(2, 4),
                new(3, 4),
            ]);
    }

    [Fact]
    public void HexFlatTopology_UsesOddColumnOffsetNeighbors()
    {
        var evenColumnNeighbors = HexFlatBattleGridTopology.Instance
            .GetNeighbors(new GridPosition(2, 2))
            .ToHashSet();
        var oddColumnNeighbors = HexFlatBattleGridTopology.Instance
            .GetNeighbors(new GridPosition(3, 2))
            .ToHashSet();

        AssertContainsExactly(
            evenColumnNeighbors,
            [
                new(3, 2),
                new(3, 1),
                new(2, 1),
                new(1, 1),
                new(1, 2),
                new(2, 3),
            ]);
        AssertContainsExactly(
            oddColumnNeighbors,
            [
                new(4, 3),
                new(4, 2),
                new(3, 1),
                new(2, 2),
                new(2, 3),
                new(3, 3),
            ]);
    }

    [Fact]
    public void HexTopologies_EnumerateSevenCellsAtRadiusOne()
    {
        var center = new GridPosition(2, 2);

        var pointyRange = HexPointyBattleGridTopology.Instance
            .EnumerateRange(center, radius: 1)
            .ToHashSet();
        var flatRange = HexFlatBattleGridTopology.Instance
            .EnumerateRange(center, radius: 1)
            .ToHashSet();

        Assert.Equal(7, pointyRange.Count);
        Assert.Contains(center, pointyRange);
        foreach (var neighbor in HexPointyBattleGridTopology.Instance.GetNeighbors(center))
        {
            Assert.Contains(neighbor, pointyRange);
        }

        Assert.Equal(7, flatRange.Count);
        Assert.Contains(center, flatRange);
        foreach (var neighbor in HexFlatBattleGridTopology.Instance.GetNeighbors(center))
        {
            Assert.Contains(neighbor, flatRange);
        }
    }

    [Fact]
    public void HexPointyTopology_DistanceUsesHexRings()
    {
        var topology = HexPointyBattleGridTopology.Instance;
        var center = new GridPosition(2, 2);

        Assert.Equal(0, topology.GetDistance(center, center));
        Assert.Equal(1, topology.GetDistance(center, new GridPosition(1, 1)));
        Assert.Equal(1, topology.GetDistance(center, new GridPosition(2, 3)));
        Assert.Equal(2, topology.GetDistance(center, new GridPosition(4, 2)));
        Assert.Equal(2, topology.GetDistance(center, new GridPosition(0, 1)));
    }

    [Fact]
    public void Square8Topology_EnumeratesEightNeighborsIncludingDiagonals()
    {
        var center = new GridPosition(2, 2);

        var positions = Square8BattleGridTopology.Instance.GetNeighbors(center).ToHashSet();

        AssertContainsExactly(positions,
        [
            new(3, 2),
            new(3, 3),
            new(2, 3),
            new(1, 3),
            new(1, 2),
            new(1, 1),
            new(2, 1),
            new(3, 1),
        ]);
        Assert.Equal(8, Square8BattleGridTopology.Instance.DirectionCount);
    }

    [Fact]
    public void Square8Topology_DistanceIsChebyshev()
    {
        var topology = Square8BattleGridTopology.Instance;
        var center = new GridPosition(2, 2);

        Assert.Equal(0, topology.GetDistance(center, center));
        Assert.Equal(1, topology.GetDistance(center, new GridPosition(3, 3)));
        Assert.Equal(1, topology.GetDistance(center, new GridPosition(1, 2)));
        Assert.Equal(3, topology.GetDistance(new GridPosition(0, 0), new GridPosition(3, 3)));
        Assert.Equal(5, topology.GetDistance(new GridPosition(0, 0), new GridPosition(5, 2)));
    }

    [Fact]
    public void Square8Topology_EnumeratesSquareRange()
    {
        var topology = Square8BattleGridTopology.Instance;
        var center = new GridPosition(4, 4);

        var radius1 = topology.EnumerateRange(center, 1).ToHashSet();
        var radius2 = topology.EnumerateRange(center, 2).ToHashSet();

        Assert.Equal(9, radius1.Count);
        Assert.Contains(new GridPosition(3, 3), radius1);
        Assert.Contains(new GridPosition(5, 5), radius1);
        Assert.DoesNotContain(new GridPosition(6, 4), radius1);

        Assert.Equal(25, radius2.Count);
        Assert.Contains(new GridPosition(2, 2), radius2);
        Assert.Contains(new GridPosition(6, 6), radius2);
        Assert.DoesNotContain(new GridPosition(7, 4), radius2);
    }

    [Fact]
    public void Square8Topology_ResolvesThroughCatalog()
    {
        var descriptor = BattleGridTopologyCatalog.GetDescriptor(BattleGridTopologyIds.Square8);

        Assert.True(descriptor.IsImplemented);
        Assert.False(descriptor.IsDefault);
        Assert.Same(
            Square8BattleGridTopology.Instance,
            BattleGridTopologyCatalog.Resolve(BattleGridTopologyKind.Square8));
        Assert.True(BattleGridTopologyCatalog.TryResolve(BattleGridTopologyIds.Square8, out var topology));
        Assert.Same(Square8BattleGridTopology.Instance, topology);
        Assert.Contains(
            BattleGridTopologyCatalog.Implemented,
            static item => item.Kind == BattleGridTopologyKind.Square8);
    }

    private static void AssertContainsExactly(
        IReadOnlySet<GridPosition> actual,
        IReadOnlyList<GridPosition> expected)
    {
        Assert.Equal(expected.Count, actual.Count);
        foreach (var position in expected)
        {
            Assert.Contains(position, actual);
        }
    }
}
