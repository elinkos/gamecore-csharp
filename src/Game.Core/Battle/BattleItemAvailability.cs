namespace Game.Core.Battle;

public sealed record BattleItemAvailability(
    bool CanUse,
    string Reason,
    string? SourceUnitId = null,
    string? TargetUnitId = null)
{
    public static BattleItemAvailability Available(string sourceUnitId, string targetUnitId) =>
        new(true, string.Empty, sourceUnitId, targetUnitId);

    public static BattleItemAvailability Unavailable(string reason) =>
        new(false, reason);
}
