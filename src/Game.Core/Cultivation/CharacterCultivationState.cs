namespace Game.Core.Cultivation;

/// <summary>
/// 角色在某条修炼路线上的修炼状态。
/// 每个角色可同时修炼多条路线（但效率会降低），存储在 CharacterRecord 中。
/// </summary>
/// <param name="PathId">路线 ID，如 "tong"。</param>
/// <param name="RealmId">当前境界 ID，如 "duanti"。</param>
/// <param name="Rank">当前重位（1-9）。</param>
/// <param name="Progress">当前重位内的修炼进度（0.0 ~ 1.0），到达 1.0 且 Rank=9 时可尝试突破。</param>
public sealed record CharacterCultivationState(
    string PathId,
    string RealmId,
    int Rank,
    double Progress)
{
    /// <summary>最大重位。</summary>
    public const int MaxRank = 9;

    /// <summary>最小重位。</summary>
    public const int MinRank = 1;

    /// <summary>进度上限。</summary>
    public const double MaxProgress = 1.0;

    public CharacterCultivationState(string pathId, string realmId)
        : this(pathId, realmId, MinRank, 0.0)
    {
    }

    /// <summary>是否可在当前重位突破（九重满进度 → 可突破至下一境）。</summary>
    public bool CanAttemptBreakthrough => Rank >= MaxRank && Progress >= MaxProgress;

    /// <summary>是否可在当前重位升重（进度满但未到九重 → 自动升重）。</summary>
    public bool CanRankUp => Rank < MaxRank && Progress >= MaxProgress;

    /// <summary>
    /// 增加修炼进度（上限为 1.0）。
    /// </summary>
    /// <returns>是否已达到进度上限。</returns>
    public CharacterCultivationState AddProgress(double amount)
    {
        var newProgress = Math.Min(MaxProgress, Progress + amount);
        return this with { Progress = newProgress };
    }

    /// <summary>
    /// 升重（当前重位+1，进度归零）。
    /// </summary>
    public CharacterCultivationState RankUp()
    {
        if (Rank >= MaxRank) return this;
        return this with { Rank = Rank + 1, Progress = 0.0 };
    }

    /// <summary>
    /// 突破到下一境界（重位置1，进度归零）。
    /// </summary>
    public CharacterCultivationState BreakthroughTo(string nextRealmId)
    {
        return this with
        {
            RealmId = nextRealmId,
            Rank = MinRank,
            Progress = 0.0
        };
    }
}
