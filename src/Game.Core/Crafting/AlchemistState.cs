namespace Game.Core.Crafting;

/// <summary>
/// 炼丹/炼器师状态。属于单个存档槽。
/// </summary>
public sealed class AlchemistState
{
    /// <summary>当前炼丹师等级（1-100）。</summary>
    public int AlchemyLevel { get; set; } = 1;

    /// <summary>当前炼丹经验。</summary>
    public int AlchemyExp { get; set; }

    /// <summary>已解锁的炼丹配方 ID 列表。</summary>
    public HashSet<string> UnlockedAlchemyRecipes { get; init; } = new();

    /// <summary>当前炼器师等级（1-7）。</summary>
    public int SmithingLevel { get; set; } = 1;

    /// <summary>当前炼器经验。</summary>
    public int SmithingExp { get; set; }

    /// <summary>已解锁的炼器配方 ID 列表。</summary>
    public HashSet<string> UnlockedSmithingRecipes { get; init; } = new();

    /// <summary>当前装备的丹炉 ID（EquipmentInstance ID）。</summary>
    public string? EquippedFurnaceId { get; set; }

    /// <summary>当前装备的炼器炉 ID。</summary>
    public string? EquippedSmithingAnvilId { get; set; }

    // ── 升级门槛 ──

    /// <summary>每级所需经验 = Level * BaseExpPerLevel。</summary>
    public const int BaseExpPerLevel = 100;

    /// <summary>炼丹成功经验值基数。</summary>
    public const int AlchemySuccessExp = 50;

    /// <summary>炼丹失败经验值基数。</summary>
    public const int AlchemyFailureExp = 10;

    /// <summary>炼器成功经验值基数。</summary>
    public const int SmithingSuccessExp = 50;

    /// <summary>炼器失败经验值基数。</summary>
    public const int SmithingFailureExp = 10;

    /// <summary>
    /// 添加经验并检查升级。
    /// </summary>
    /// <returns>是否升了一级。</returns>
    public bool AddAlchemyExp(int amount)
    {
        AlchemyExp += amount;
        var required = AlchemyLevel * BaseExpPerLevel;
        if (AlchemyExp >= required && AlchemyLevel < 100)
        {
            AlchemyExp -= required;
            AlchemyLevel++;
            return true;
        }
        return false;
    }

    public bool AddSmithingExp(int amount)
    {
        SmithingExp += amount;
        var required = SmithingLevel * BaseExpPerLevel;
        if (SmithingExp >= required && SmithingLevel < 100)
        {
            SmithingExp -= required;
            SmithingLevel++;
            return true;
        }
        return false;
    }
}
