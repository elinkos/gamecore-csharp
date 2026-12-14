using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Model.Character;

namespace Game.Core.Items;

public static class ItemRequirementEvaluator
{
    public static string? GetFailure(ItemDefinition item, CharacterInstance target)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(target);

        foreach (var requirement in item.Requirements)
        {
            switch (requirement)
            {
                case StatItemRequirementDefinition stat when target.GetStat(stat.StatId) < stat.Value:
                    return $"需要{StatCatalog.GetDisplayNameCn(stat.StatId)}达到{stat.Value}";
                case TalentItemRequirementDefinition talent when !target.HasEffectiveTalent(talent.TalentId):
                    return $"需要天赋「{talent.TalentId}」";
            }
        }

        return null;
    }
}
