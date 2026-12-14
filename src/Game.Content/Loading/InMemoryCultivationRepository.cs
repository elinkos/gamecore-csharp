using System.Diagnostics.CodeAnalysis;
using Game.Core.Cultivation;

namespace Game.Content.Loading;

/// <summary>
/// 内存中的修炼数据仓储，同时实现 ICultivationRepository。
/// 作为 InMemoryContentRepository 的伴生类，由 Godot 端的 Game.ContentRepository 同时暴露。
/// </summary>
public sealed class InMemoryCultivationRepository : ICultivationRepository
{
    public required Dictionary<string, CultivationPathDefinition> Paths { get; init; }
    public required Dictionary<string, CultivationRealmDefinition> Realms { get; init; }

    public IReadOnlyCollection<CultivationPathDefinition> GetPaths() => Paths.Values;

    public CultivationPathDefinition GetPath(string id) => Paths[id];

    public bool TryGetPath(string id, [NotNullWhen(true)] out CultivationPathDefinition? path) =>
        Paths.TryGetValue(id, out path);

    public IReadOnlyCollection<CultivationRealmDefinition> GetRealms() => Realms.Values;

    public CultivationRealmDefinition GetRealm(string id) => Realms[id];

    public bool TryGetRealm(string id, [NotNullWhen(true)] out CultivationRealmDefinition? realm) =>
        Realms.TryGetValue(id, out realm);

    public IReadOnlyList<CultivationRealmDefinition> GetRealmsByPath(string pathId)
    {
        return Realms.Values
            .Where(r => r.PathId == pathId)
            .ToList();
    }
}
