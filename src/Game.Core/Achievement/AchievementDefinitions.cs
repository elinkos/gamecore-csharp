using System.Text.Json.Serialization;

namespace Game.Core.Achievement;

/// <summary>
/// 成就类别。
/// </summary>
public enum AchievementCategory
{
    Combat,     // 战斗
    Kill,       // 击杀
    Cultivation,// 修炼
    Exploration,// 探索
    Social,     // 社交
    Sect,       // 门派
    Crafting,   // 制作
    Collection, // 收集
    Wealth,     // 财富
    Hidden,     // 隐藏
}

/// <summary>
/// 成就定义。
/// 对应设计文档 02_角色成长/成就称号系统.md。
/// </summary>
public sealed record AchievementDefinition(
    string Id,
    string Name,
    string Description,
    AchievementCategory Category,
    int Points,
    string? TitleUnlockedId = null);   // 达成后解锁的称号ID

/// <summary>
/// 称号品质。
/// </summary>
public enum TitleQuality { Common, Uncommon, Rare, Epic, Legendary, Mythic }

/// <summary>
/// 称号定义。
/// </summary>
public sealed record TitleDefinition(
    string Id,
    string Name,
    string Description,
    TitleQuality Quality,
    IReadOnlyDictionary<string, int>? StatBonuses = null); // StatType → 加成

/// <summary>
/// 称号/成就状态（持久化）。
/// </summary>
public sealed class TitleState
{
    /// <summary>已解锁的称号ID。</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public HashSet<string> UnlockedTitleIds { get; } = new();

    /// <summary>当前装备的称号。</summary>
    public string? EquippedTitleId { get; set; }

    /// <summary>成就总分。</summary>
    public int TotalAchievementPoints { get; set; }

    public void UnlockTitle(string titleId) => UnlockedTitleIds.Add(titleId);

    public bool EquipTitle(string titleId)
    {
        if (!UnlockedTitleIds.Contains(titleId)) return false;
        EquippedTitleId = titleId;
        return true;
    }

    public void UnequipTitle() => EquippedTitleId = null;
}
