using System.Text.Json.Serialization;

namespace Game.Core.Bond;

/// <summary>
/// 羁绊等级。
/// </summary>
public enum BondLevel
{
    Stranger = 0,     // 陌生人
    Acquainted = 1,   // 相识
    Friend = 2,       // 朋友
    CloseFriend = 3,  // 挚友
    Confidant = 4,    // 知己
    SoulMate = 5,     // 生死之交
}

/// <summary>
/// 角色间羁绊状态。
/// </summary>
public sealed record BondRecord(int Favorability, BondLevel Level);

/// <summary>
/// 角色间羁绊状态。
/// </summary>
public sealed class BondState
{
    /// <summary>目标角色 ID → (好感度 0-1000, 等级)</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public Dictionary<string, BondRecord> Bonds { get; } = new();

    /// <summary>
    /// 增加好感度。
    /// </summary>
    public void AddFavorability(string targetId, int amount)
    {
        var current = Bonds.TryGetValue(targetId, out var bond) ? bond.Favorability : 0;
        var newFav = Math.Clamp(current + amount, 0, 1000);
        var newLevel = CalculateLevel(newFav);
        Bonds[targetId] = new BondRecord(newFav, newLevel);
    }

    /// <summary>
    /// 获取与目标的好感度等级。
    /// </summary>
    public BondLevel GetLevel(string targetId)
    {
        return Bonds.TryGetValue(targetId, out var bond) ? bond.Level : BondLevel.Stranger;
    }

    private static BondLevel CalculateLevel(int favorability) => favorability switch
    {
        >= 900 => BondLevel.SoulMate,
        >= 700 => BondLevel.Confidant,
        >= 500 => BondLevel.CloseFriend,
        >= 300 => BondLevel.Friend,
        >= 100 => BondLevel.Acquainted,
        _ => BondLevel.Stranger,
    };
}
