namespace Game.Core.Cultivation;

/// <summary>
/// 道之冲突解析器。
/// 管理多道同修的效率惩罚：基础惩罚（每多一道分摊） + 冲突惩罚（哲学对立）。
/// 依据仙武世界观·七道体系最终版。
/// </summary>
public static class PathConflictResolver
{
    /// <summary>
    /// 道之冲突的类型。
    /// </summary>
    public enum ConflictLevel
    {
        /// <summary>无冲突，可和谐同修。</summary>
        None,
        /// <summary>轻微冲突，少量额外减速。</summary>
        Mild,
        /// <summary>严重冲突，大量额外减速。</summary>
        Severe,
    }

    /// <summary>严重冲突时的额外效率惩罚系数（额外减少 50% 效率）。</summary>
    public const double SevereConflictPenalty = 0.5;

    /// <summary>轻微冲突时的额外效率惩罚系数（额外减少 20% 效率）。</summary>
    public const double MildConflictPenalty = 0.2;

    /// <summary>
    /// 计算在指定活跃路线列表下的整体修炼效率系数。
    /// 结果 < 1.0 表示减速，= 1.0 表示标准速度。
    /// </summary>
    /// <param name="activePathIds">角色当前正在修炼的路线 ID 列表。</param>
    /// <param name="repository">修炼仓储（用于查询路径定义）。</param>
    /// <param name="targetPathId">正在计算效率的目标路线（可选，仅作用于特定路线）。</param>
    /// <returns>效率系数，如 0.5 表示修炼速度为正常的 50%。</returns>
    public static double CalculateEfficiency(
        IReadOnlyList<string> activePathIds,
        ICultivationRepository repository,
        string? targetPathId = null)
    {
        if (activePathIds.Count == 0)
            return 0.0;

        if (activePathIds.Count == 1)
            return 1.0;

        // 基础分摊：N 条路线，每条分到 1/N 的时间
        var efficiency = 1.0 / activePathIds.Count;

        // 计算冲突惩罚
        var totalConflictPenalty = 0.0;

        // 遍历所有路线对，检查冲突
        for (var i = 0; i < activePathIds.Count; i++)
        {
            for (var j = i + 1; j < activePathIds.Count; j++)
            {
                var pathA = activePathIds[i];
                var pathB = activePathIds[j];
                var conflictLevel = GetConflictLevel(pathA, pathB, repository);

                var penalty = conflictLevel switch
                {
                    ConflictLevel.Severe => SevereConflictPenalty,
                    ConflictLevel.Mild => MildConflictPenalty,
                    _ => 0.0,
                };

                totalConflictPenalty += penalty;

                // 如果指定了目标路线，且该路线参与了冲突，惩罚翻倍
                if (targetPathId is not null &&
                    (string.Equals(pathA, targetPathId, StringComparison.Ordinal) ||
                     string.Equals(pathB, targetPathId, StringComparison.Ordinal)))
                {
                    totalConflictPenalty += penalty;
                }
            }
        }

        // 总效率 = 基础分摊 - 冲突惩罚
        efficiency = Math.Max(0.01, efficiency - totalConflictPenalty);

        return efficiency;
    }

    /// <summary>
    /// 检测两条路线之间的冲突等级。
    /// </summary>
    public static ConflictLevel GetConflictLevel(
        string pathIdA,
        string pathIdB,
        ICultivationRepository repository)
    {
        // 同路线不冲突
        if (string.Equals(pathIdA, pathIdB, StringComparison.Ordinal))
            return ConflictLevel.None;

        // 武道之路（tong）与任何路线都不冲突
        if (pathIdA == "tong" || pathIdB == "tong")
            return ConflictLevel.None;

        var pathA = repository.TryGetPath(pathIdA, out var pA) ? pA : null;
        var pathB = repository.TryGetPath(pathIdB, out var pB) ? pB : null;

        if (pathA is null || pathB is null)
            return ConflictLevel.None;

        // 双向检查冲突
        var aConflictsWithB = pathA.ConflictsWith(pathIdB);
        var bConflictsWithA = pathB.ConflictsWith(pathIdA);

        if (aConflictsWithB && bConflictsWithA)
            return ConflictLevel.Severe;

        if (aConflictsWithB || bConflictsWithA)
            return ConflictLevel.Mild;

        return ConflictLevel.None;
    }
}
