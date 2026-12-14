using System.Diagnostics.CodeAnalysis;

namespace Game.Core.Cultivation;

/// <summary>
/// 修炼数据仓储接口。
/// 独立于 IContentRepository，避免膨胀主仓储接口。
/// </summary>
public interface ICultivationRepository
{
    /// <summary>获取所有修炼路线。</summary>
    IReadOnlyCollection<CultivationPathDefinition> GetPaths();

    /// <summary>根据 ID 获取修炼路线。</summary>
    CultivationPathDefinition GetPath(string id);

    /// <summary>尝试获取修炼路线。</summary>
    bool TryGetPath(string id, [NotNullWhen(true)] out CultivationPathDefinition? path);

    /// <summary>获取所有境界定义。</summary>
    IReadOnlyCollection<CultivationRealmDefinition> GetRealms();

    /// <summary>根据 ID 获取境界定义。</summary>
    CultivationRealmDefinition GetRealm(string id);

    /// <summary>尝试获取境界定义。</summary>
    bool TryGetRealm(string id, [NotNullWhen(true)] out CultivationRealmDefinition? realm);

    /// <summary>获取某条路线下的所有境界（未排序，调用者按 Order 排序）。</summary>
    IReadOnlyList<CultivationRealmDefinition> GetRealmsByPath(string pathId);
}
