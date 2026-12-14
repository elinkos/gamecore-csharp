namespace Game.Core.Battle;

public sealed record BattleGridTopologyDescriptor(
    string Id,
    BattleGridTopologyKind Kind,
    string CoordinateSystem,
    bool IsImplemented,
    bool IsDefault,
    string Description);
