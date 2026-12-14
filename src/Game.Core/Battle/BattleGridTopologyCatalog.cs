namespace Game.Core.Battle;

public static class BattleGridTopologyCatalog
{
    private static readonly BattleGridTopologyDescriptor[] Descriptors =
    [
        new(
            BattleGridTopologyIds.Square4,
            BattleGridTopologyKind.Square4,
            "orthogonal-square",
            IsImplemented: true,
            IsDefault: false,
            "Four-direction square grid. Kept for legacy and targeted content that explicitly opts into square movement."),
        new(
            BattleGridTopologyIds.Square8,
            BattleGridTopologyKind.Square8,
            "diagonal-square",
            IsImplemented: true,
            IsDefault: false,
            "Eight-direction square grid with diagonal adjacency and Chebyshev distance. Content must opt in explicitly because diagonal movement changes pathing and zone-of-control rules."),
        new(
            BattleGridTopologyIds.HexPointy,
            BattleGridTopologyKind.HexPointy,
            "odd-r-offset",
            IsImplemented: true,
            IsDefault: true,
            "Pointy-top hex grid using odd-row offset coordinates. This is the default topology for battle content."),
        new(
            BattleGridTopologyIds.HexFlat,
            BattleGridTopologyKind.HexFlat,
            "odd-q-offset",
            IsImplemented: true,
            IsDefault: false,
            "Flat-top hex grid using odd-column offset coordinates."),
    ];

    private static readonly IReadOnlyDictionary<string, BattleGridTopologyDescriptor> DescriptorsById =
        Descriptors.ToDictionary(static descriptor => descriptor.Id, StringComparer.Ordinal);

    public static IReadOnlyList<BattleGridTopologyDescriptor> All => Descriptors;

    public static IReadOnlyList<BattleGridTopologyDescriptor> Implemented { get; } =
        Descriptors.Where(static descriptor => descriptor.IsImplemented).ToArray();

    public static IBattleGridTopology Default => HexPointyBattleGridTopology.Instance;

    public static IBattleGridTopology Resolve(BattleGridTopologyKind kind) =>
        kind switch
        {
            BattleGridTopologyKind.Square4 => Square4BattleGridTopology.Instance,
            BattleGridTopologyKind.Square8 => Square8BattleGridTopology.Instance,
            BattleGridTopologyKind.HexPointy => HexPointyBattleGridTopology.Instance,
            BattleGridTopologyKind.HexFlat => HexFlatBattleGridTopology.Instance,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };

    public static IBattleGridTopology ResolveOrDefault(BattleGridTopologyKind? kind) =>
        kind is null ? Default : Resolve(kind.Value);

    public static string GetStableId(BattleGridTopologyKind kind) =>
        Descriptors.FirstOrDefault(descriptor => descriptor.Kind == kind)?.Id ?? kind.ToString();

    public static bool TryGetDescriptor(string? id, out BattleGridTopologyDescriptor descriptor)
    {
        var normalized = BattleGridTopologyIds.Normalize(id);
        if (normalized.Length == 0)
        {
            normalized = BattleGridTopologyIds.HexPointy;
        }

        return DescriptorsById.TryGetValue(normalized, out descriptor!);
    }

    public static BattleGridTopologyDescriptor GetDescriptor(string? id)
    {
        if (TryGetDescriptor(id, out var descriptor))
        {
            return descriptor;
        }

        throw new InvalidOperationException($"Unsupported battle grid topology '{id}'.");
    }

    public static bool TryResolve(string? id, out IBattleGridTopology topology)
    {
        if (!TryGetDescriptor(id, out var descriptor) || !descriptor.IsImplemented)
        {
            topology = Default;
            return false;
        }

        topology = Resolve(descriptor.Kind);
        return true;
    }

    public static IBattleGridTopology Resolve(string? id)
    {
        var descriptor = GetDescriptor(id);
        if (!descriptor.IsImplemented)
        {
            throw new NotSupportedException($"Battle grid topology '{descriptor.Id}' is not implemented yet.");
        }

        return Resolve(descriptor.Kind);
    }
}
