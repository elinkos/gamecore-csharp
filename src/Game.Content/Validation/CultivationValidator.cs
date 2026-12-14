using Game.Content.Loading;
using Game.Core.Cultivation;
using Game.Core.Model;

namespace Game.Content.Validation;

/// <summary>
/// 修炼数据验证器。在 ContentPackage 构建为仓储后调用。
/// 验证境界数据的数值合理性、引用完整性和业务规则。
/// </summary>
public static class CultivationValidator
{
    /// <summary>最小突破概率。</summary>
    private const double MinBreakthroughChance = 0.01;

    /// <summary>最大突破概率。</summary>
    private const double MaxBreakthroughChance = 1.0;

    /// <summary>最小境界倍率。</summary>
    private const double MinMultiplier = 0.1;

    /// <summary>最大境界倍率。</summary>
    private const double MaxMultiplier = 200.0;

    /// <summary>有效 StatType 集合（排除非基础属性）。</summary>
    private static readonly HashSet<StatType> ValidStatTypes = new(
    [
        StatType.Bili,
        StatType.Dingli,
        StatType.Fuyuan,
        StatType.Gengu,
        StatType.Jianfa,
        StatType.Daofa,
        StatType.Quanzhang,
        StatType.Qimen,
        StatType.Shenfa,
        StatType.Wuxing,
        StatType.MaxHp,
        StatType.MaxMp,
        StatType.Attack,
        StatType.Defence,
        StatType.Evasion,
        StatType.Accuracy,
        StatType.CritChance,
        StatType.CritMult,
        StatType.AntiCritChance,
        StatType.Lifesteal,
        StatType.AntiDebuff,
        StatType.Speed,
        StatType.Movement,
    ]);

    public static void Validate(ICultivationRepository repository)
    {
        var paths = repository.GetPaths();
        var realms = repository.GetRealms();

        // 至少有一条路线
        JsonContentLoader.Ensure(paths.Count > 0, "At least one cultivation path must be defined.");

        foreach (var path in paths)
        {
            ValidatePath(path, repository);
        }

        foreach (var realm in realms)
        {
            ValidateRealm(realm, repository);
        }

        // 七道特有验证
        ValidatePathRelations(repository);
    }

    /// <summary>
    /// 验证路线之间的关系（冲突/克制引用完整性）。
    /// </summary>
    private static void ValidatePathRelations(ICultivationRepository repository)
    {
        var pathIds = new HashSet<string>(repository.GetPaths().Select(p => p.Id), StringComparer.Ordinal);

        foreach (var path in repository.GetPaths())
        {
            // conflictPathIds 必须引用存在的路线
            foreach (var conflictId in path.ConflictPathIds)
            {
                JsonContentLoader.Ensure(
                    pathIds.Contains(conflictId),
                    $"CultivationPath '{path.Id}' conflictPathIds references unknown path '{conflictId}'.");
            }

            // countersPathId 必须存在（如果设置了）
            if (path.CountersPathId is not null)
            {
                JsonContentLoader.Ensure(
                    pathIds.Contains(path.CountersPathId),
                    $"CultivationPath '{path.Id}' countersPathId references unknown path '{path.CountersPathId}'.");

                // 克制关系应该双向一致：如果 A 克制 B，B 的 counteredByPathId 应该是 A
                var countered = repository.GetPath(path.CountersPathId);
                if (countered.CounteredByPathId is not null)
                {
                    JsonContentLoader.Ensure(
                        string.Equals(countered.CounteredByPathId, path.Id, StringComparison.Ordinal),
                        $"CultivationPath '{path.Id}' counters '{path.CountersPathId}', but '{path.CountersPathId}'.counteredByPathId is '{countered.CounteredByPathId}', not '{path.Id}'.");
                }
            }

            // counteredByPathId 必须存在（如果设置了）
            if (path.CounteredByPathId is not null)
            {
                JsonContentLoader.Ensure(
                    pathIds.Contains(path.CounteredByPathId),
                    $"CultivationPath '{path.Id}' counteredByPathId references unknown path '{path.CounteredByPathId}'.");
            }
        }
    }

    private static void ValidatePath(CultivationPathDefinition path, ICultivationRepository repository)
    {
        // 路径必须有境界
        JsonContentLoader.Ensure(
            path.Realms.Count > 0,
            $"CultivationPath '{path.Id}' has no realms defined.");

        // 境界序号必须连续
        var orders = path.Realms.Select(r => r.Order).OrderBy(o => o).ToList();
        for (int i = 0; i < orders.Count; i++)
        {
            JsonContentLoader.Ensure(
                orders[i] == i + 1,
                $"CultivationPath '{path.Id}' realm order must be 1..{orders.Count}, but found gap at position {i + 1} (got order {orders[i]}).");
        }
    }

    private static void ValidateRealm(CultivationRealmDefinition realm, ICultivationRepository repository)
    {
        // 突破概率范围
        JsonContentLoader.Ensure(
            realm.BreakthroughBaseChance >= MinBreakthroughChance &&
            realm.BreakthroughBaseChance <= MaxBreakthroughChance,
            $"CultivationRealm '{realm.Id}' breakthroughBaseChance {realm.BreakthroughBaseChance} is out of range [{MinBreakthroughChance}, {MaxBreakthroughChance}].");

        // 倍率范围
        JsonContentLoader.Ensure(
            realm.BaseMultiplier >= MinMultiplier &&
            realm.BaseMultiplier <= MaxMultiplier,
            $"CultivationRealm '{realm.Id}' baseMultiplier {realm.BaseMultiplier} is out of range [{MinMultiplier}, {MaxMultiplier}].");

        // 每重增幅合理（不能产生递减）
        JsonContentLoader.Ensure(
            realm.PerRankIncrement >= 0,
            $"CultivationRealm '{realm.Id}' perRankIncrement must be non-negative.");

        // 最后一重的倍率不超过上限
        var maxRankMultiplier = realm.GetMultiplierForRank(9);
        JsonContentLoader.Ensure(
            maxRankMultiplier <= MaxMultiplier,
            $"CultivationRealm '{realm.Id}' max rank multiplier {maxRankMultiplier} exceeds max {MaxMultiplier}.");

        // requiredBaseStats 的 key 必须是有效 StatType
        foreach (var (statType, value) in realm.RequiredBaseStats)
        {
            JsonContentLoader.Ensure(
                ValidStatTypes.Contains(statType),
                $"CultivationRealm '{realm.Id}' requiredBaseStats has invalid stat '{statType}'.");
            JsonContentLoader.Ensure(
                value > 0,
                $"CultivationRealm '{realm.Id}' requiredBaseStats '{statType}' must be positive.");
        }

        // statBonuses 的 key 必须是有效 StatType
        foreach (var (statType, value) in realm.StatBonuses)
        {
            JsonContentLoader.Ensure(
                ValidStatTypes.Contains(statType),
                $"CultivationRealm '{realm.Id}' statBonuses has invalid stat '{statType}'.");
            JsonContentLoader.Ensure(
                value != 0,
                $"CultivationRealm '{realm.Id}' statBonuses '{statType}' should be non-zero or omitted.");
        }

        // requiredSkillLevels 引用必须存在（在内容加载后验证，此处只检查格式）
        foreach (var (skillId, level) in realm.RequiredSkillLevels)
        {
            JsonContentLoader.Ensure(
                !string.IsNullOrWhiteSpace(skillId),
                $"CultivationRealm '{realm.Id}' requiredSkillLevels has empty skill id.");
            JsonContentLoader.Ensure(
                level > 0,
                $"CultivationRealm '{realm.Id}' requiredSkillLevels '{skillId}' level must be positive.");
        }
    }
}

/// <summary>
/// 标记为 internal 以复用 JsonContentLoader 的 Ensure 方法。
/// </summary>
file static class JsonContentLoader
{
    internal static void Ensure(bool condition, string message)
    {
        if (!condition)
        {
            throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, message);
        }
    }
}
