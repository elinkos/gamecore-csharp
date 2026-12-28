using Game.Foundation.Abstractions;
using Game.Core.Crafting;
using Game.Core.Definitions;
using Game.Foundation.Engine;
using Game.Core.Model;
using Game.Core.Quest;

namespace Game.Application;

public sealed class AlchemyService
{
    private readonly GameSession _session;
    private readonly IRandomService _random;

    public AlchemyService(GameSession session, IRandomService? random = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
        _random = random ?? SystemRandomService.Instance;
    }

    public AlchemistState State => _session.State.Alchemist;

    public IReadOnlyCollection<AlchemyRecipeDefinition> GetAlchemyRecipes() =>
        _session.ContentRepository.GetAlchemyRecipes()
            .OrderBy(recipe => recipe.RequiredAlchemyLevel)
            .ThenBy(recipe => recipe.RecipeLevel)
            .ThenBy(recipe => recipe.Id, StringComparer.Ordinal)
            .ToArray();

    public CraftingResult AttemptAlchemy(string recipeId, string? furnaceItemId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recipeId);

        var recipe = GetAlchemyRecipe(recipeId);
        if (recipe is null)
        {
            return new CraftingResult(false, "", "", 0, "未知配方。", false, false, 0);
        }

        if (State.AlchemyLevel < recipe.RequiredAlchemyLevel)
        {
            return new CraftingResult(
                false,
                "",
                "",
                0,
                $"炼丹师等级不足，需要 {recipe.RequiredAlchemyLevel} 级，当前 {State.AlchemyLevel} 级。",
                false,
                false,
                0);
        }

        if (!HasMaterials(recipe.Materials))
        {
            return new CraftingResult(false, "", "", 0, "材料不足。", false, false, 0);
        }

        var (wit, mind) = GetCrafterStats();
        var furnaceMultiplier = GetFurnaceMultiplier(furnaceItemId);
        var materialBonus = 0.15d;
        var calculatedSuccessRate = CraftingCalculator.CalculateAlchemySuccessRate(
            State.AlchemyLevel,
            wit,
            mind,
            recipe.RecipeLevel,
            furnaceMultiplier,
            materialBonus);
        var successRate = Math.Clamp(Math.Max(recipe.BaseSuccessRate, calculatedSuccessRate), 0d, 0.95d);

        ConsumeMaterials(recipe.Materials);

        if (_random.NextDouble() >= successRate)
        {
            var (description, furnaceDamaged, hurt) =
                CraftingCalculator.GetAlchemyFailureResult(_random.NextDouble());
            State.AddAlchemyExp(AlchemistState.AlchemyFailureExp);

            return new CraftingResult(
                false,
                "",
                "",
                0,
                description,
                furnaceDamaged,
                hurt,
                AlchemistState.AlchemyFailureExp);
        }

        var qualityScore = CraftingCalculator.CalculateQualityScore(
            State.AlchemyLevel,
            wit,
            20,
            10,
            _random.NextDouble());
        var quality = QualityDefinitions.GetTier(qualityScore);
        var expGained = AlchemistState.AlchemySuccessExp * recipe.RecipeLevel;
        var leveledUp = State.AddAlchemyExp(expGained);

        _session.InventoryService.AddItem(recipe.ResultItemId, 1);
        _session.QuestService.RecordCrafted(recipe.ResultItemId);
        _session.OnlineQuestService.RecordFact(nameof(ObjectiveType.Craft), recipe.ResultItemId);

        if (leveledUp)
        {
            _session.Events.Publish(new ToastRequestedEvent($"炼丹师升级，当前等级：{State.AlchemyLevel}"));
        }

        return new CraftingResult(
            true,
            recipe.ResultItemId,
            quality.Name,
            quality.Multiplier,
            $"成功炼制{quality.Name}丹药。",
            false,
            false,
            expGained);
    }

    private AlchemyRecipeDefinition? GetAlchemyRecipe(string recipeId) =>
        _session.ContentRepository.TryGetAlchemyRecipe(recipeId, out var recipe)
            ? recipe
            : null;

    private bool HasMaterials(IReadOnlyList<CraftingMaterial> required)
    {
        var inventory = _session.State.Inventory;
        foreach (var material in required)
        {
            if (!_session.ContentRepository.TryGetItem(material.ItemId, out var definition))
            {
                return false;
            }

            if (!inventory.ContainsStack(definition, material.Quantity))
            {
                return false;
            }
        }

        return true;
    }

    private void ConsumeMaterials(IReadOnlyList<CraftingMaterial> materials)
    {
        foreach (var material in materials)
        {
            _session.InventoryService.RemoveItem(material.ItemId, material.Quantity);
        }
    }

    private (int Wit, int Mind) GetCrafterStats()
    {
        var leader = _session.State.Party.GetActiveMembers().FirstOrDefault();
        if (leader is null)
        {
            return (50, 50);
        }

        leader.BaseStats.TryGetValue(StatType.Wuxing, out var wit);
        leader.BaseStats.TryGetValue(StatType.Dingli, out var mind);
        return (wit, mind);
    }

    private static double GetFurnaceMultiplier(string? furnaceItemId)
    {
        if (string.IsNullOrWhiteSpace(furnaceItemId))
        {
            return 1.0d;
        }

        return furnaceItemId switch
        {
            "furnace_common" => 1.0d,
            "furnace_good" => 1.5d,
            "furnace_spirit" => 2.0d,
            "furnace_mystic" => 3.0d,
            "furnace_heavenly" => 5.0d,
            _ => 1.0d,
        };
    }
}
