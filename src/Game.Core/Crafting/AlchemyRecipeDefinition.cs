using Game.Core.Definitions;

namespace Game.Core.Crafting;

/// <summary>
/// 炼丹配方定义。
/// 对应设计文档 08_生活技能/炼丹炼器系统详解.md 的每级丹药配方。
/// </summary>
public sealed record AlchemyRecipeDefinition(
    string Id,                          // 配方唯标识，如 "huiqi_dan"
    string Name,                        // 配方名称，如 "回气丹配方"
    string ResultItemId,                // 产出物品 ID
    int RecipeLevel,                    // 丹药等级（1-9）
    int RequiredAlchemyLevel,           // 所需炼丹师等级
    IReadOnlyList<CraftingMaterial> Materials, // 所需材料
    double BaseSuccessRate,             // 基础成功率（0.0~1.0）
    string Description = "");           // 配方描述

/// <summary>
/// 炼丹/炼器所需材料及数量。
/// </summary>
public sealed record CraftingMaterial(
    string ItemId,   // 材料物品 ID
    int Quantity);   // 所需数量

/// <summary>
/// 炼器配方定义（武器装备锻造）。
/// </summary>
public sealed record SmithingRecipeDefinition(
    string Id,
    string Name,
    string ResultEquipmentId,           // 产出装备 ID（EquipmentDefinition）
    int RequiredSmithingLevel,          // 所需炼器师等级
    int EquipmentLevel,                 // 装备等级
    IReadOnlyList<CraftingMaterial> Materials,
    double BaseSuccessRate,
    string Description = "");
