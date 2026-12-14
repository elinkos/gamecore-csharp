namespace Game.Core.Crafting;

public readonly record struct CraftingResult(
    bool Success,
    string ItemId,
    string Quality,
    double QualityMultiplier,
    string FailureDescription,
    bool FurnaceDamaged,
    bool CrafterHurt,
    int ExpGained);

public static class QualityDefinitions
{
    public static readonly IReadOnlyList<QualityTier> Tiers =
    [
        new("凡品", 0, 50, 0.5d),
        new("上品", 51, 80, 1.0d),
        new("佳品", 81, 95, 1.5d),
        new("精品", 96, 110, 2.0d),
        new("珍品", 111, 130, 3.0d),
        new("极品", 131, int.MaxValue, 5.0d),
    ];

    public static QualityTier GetTier(int qualityScore)
    {
        foreach (var tier in Tiers)
        {
            if (qualityScore >= tier.MinScore && qualityScore <= tier.MaxScore)
            {
                return tier;
            }
        }

        return Tiers[0];
    }
}

public readonly record struct QualityTier(
    string Name,
    int MinScore,
    int MaxScore,
    double Multiplier);

public static class CraftingCalculator
{
    public static double CalculateAlchemySuccessRate(
        int alchemyLevel,
        int wit,
        int mind,
        int recipeLevel,
        double furnaceMultiplier,
        double materialBonus)
    {
        var baseRate = alchemyLevel + wit + mind / 2.0d - recipeLevel * 10;
        var finalRate = (baseRate + materialBonus * 100) * furnaceMultiplier;
        return Math.Clamp(finalRate / 100.0d, 0d, 0.95d);
    }

    public static int CalculateQualityScore(
        int alchemyLevel,
        int wit,
        double furnaceBonus,
        double materialBonus,
        double randomRoll)
    {
        var roll = (int)(randomRoll * 100) + 1;
        return roll + alchemyLevel + wit + (int)furnaceBonus + (int)materialBonus;
    }

    public static double CalculateSmithingSuccessRate(
        int smithingLevel,
        int wit,
        int strength,
        int equipmentLevel,
        double anvilMultiplier,
        double materialBonus,
        double fireBonus)
    {
        var baseRate = smithingLevel + wit + strength / 2.0d - equipmentLevel * 10;
        var finalRate = (baseRate + materialBonus * 100 + fireBonus * 100) * anvilMultiplier;
        return Math.Clamp(finalRate / 100.0d, 0d, 0.95d);
    }

    public static (string Description, bool FurnaceDamaged, bool CrafterHurt)
        GetAlchemyFailureResult(double randomRoll)
    {
        var roll = randomRoll * 100;
        return roll switch
        {
            <= 40 => ("轻微失败：丹药未成，损失部分材料。", false, false),
            <= 70 => ("中度失败：丹药未成，丹炉受损。", true, false),
            <= 90 => ("严重失败：炉鼎震裂，炼丹师受伤。", true, true),
            <= 99 => ("灾难失败：丹毒外泄，炼丹师中毒。", false, true),
            _ => ("丹劫降临：引动天机，需要高人镇压。", true, true),
        };
    }
}
