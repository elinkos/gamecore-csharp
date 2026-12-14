namespace Game.Core.Battle;

public static class BattleGridTopologyIds
{
    public const string Square4 = "square4";
    public const string Square8 = "square8";
    public const string HexPointy = "hex_pointy";
    public const string HexFlat = "hex_flat";

    public static string Normalize(string? id) =>
        string.IsNullOrWhiteSpace(id)
            ? string.Empty
            : id.Trim().ToLowerInvariant();
}
